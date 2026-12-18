// Usage : dotnet run -- <dossierPaks> <cleAES> <mappings.usmap> <cheminAsset> <dossierSortie>
// Exemple de cheminAsset : FortniteGame/Content/.../MI_MonBiome   (copié depuis FModel, sans extension)
using CUE4Parse.Encryption.Aes;
using CUE4Parse.FileProvider;
using CUE4Parse.MappingsProvider;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Objects.Core.Misc;
using CUE4Parse.UE4.Versions;
using Newtonsoft.Json;
using SkiaSharp;
using System.Text.RegularExpressions;

// Usage : FNExporter <dossierPaks> <cheminAsset> <dossierSortie> [cleAES] [mappings.usmap]
// La clé AES et le fichier usmap sont récupérés automatiquement s'ils ne sont pas fournis.
if (args.Length < 3)
{
    Console.WriteLine("Usage: FNExporter <paks> <asset> <out> [aes] [usmap]");
    return;
}
string paks = args[0], asset = args[1], outDir = args[2];
Directory.CreateDirectory(outDir);
Directory.CreateDirectory(Path.Combine(outDir, "textures"));
using var http = new HttpClient();
http.DefaultRequestHeaders.UserAgent.ParseAdd("FNExporter/0.2");

// --- Clé AES : API publique fortnite-api.com (mainKey + clés dynamiques) ---
var keys = new List<(string guid, string key)>();
if (args.Length > 3) keys.Add((Guid.Empty.ToString(), args[3]));
else
{
    var aesJson = System.Text.Json.Nodes.JsonNode.Parse(await http.GetStringAsync("https://fortnite-api.com/v2/aes"))!["data"]!;
    keys.Add((Guid.Empty.ToString(), aesJson["mainKey"]!.ToString()));
    foreach (var k in aesJson["dynamicKeys"]!.AsArray())
        keys.Add((k!["pakGuid"]!.ToString(), k["key"]!.ToString()));
    Console.WriteLine($"Clé AES récupérée (build {aesJson["build"]})");
}

// --- Mappings usmap : téléchargés dans un cache local (endpoint non vérifié, voir README) ---
string usmap = args.Length > 4 ? args[4] : Path.Combine(AppContext.BaseDirectory, "mappings.usmap");
if (args.Length <= 4 && !File.Exists(usmap))
{
    try
    {
        var list = System.Text.Json.Nodes.JsonNode.Parse(await http.GetStringAsync("https://fortnitecentral.genxgames.gg/api/v1/mappings"))!.AsArray();
        var url = list[0]!["url"]!.ToString();
        File.WriteAllBytes(usmap, await http.GetByteArrayAsync(url));
        Console.WriteLine("Mappings téléchargés");
    }
    catch (Exception e)
    {
        Console.WriteLine("Impossible de télécharger les mappings : " + e.Message);
        Console.WriteLine("Mets un fichier mappings.usmap à côté de l'exe (ou passe-le en 5e argument).");
        return;
    }
}

var provider = new DefaultFileProvider(paks, SearchOption.TopDirectoryOnly, true,
    new VersionContainer(EGame.GAME_UE5_LATEST));
provider.MappingsContainer = new FileUsmapTypeMappingsProvider(usmap);
provider.Initialize();
foreach (var (guid, key) in keys)
    await provider.SubmitKeyAsync(new FGuid(guid == Guid.Empty.ToString() ? "00000000000000000000000000000000" : guid.Replace("-", "")), new FAesKey(key));
provider.LoadVirtualPaths();

// 1) On sérialise tout l'export en JSON (c'est ce que fait FModel) : robuste face aux changements d'API.
var pkg = provider.LoadPackage(asset);
var json = JsonConvert.SerializeObject(pkg.GetExports(), Formatting.Indented);
File.WriteAllText(Path.Combine(outDir, "material.json"), json);
Console.WriteLine("material.json écrit");

// 2) On repère les textures référencées (ObjectPath du type "FortniteGame/Content/.../T_Truc.12")
var paths = new HashSet<string>();
foreach (Match m in Regex.Matches(json, "\"ObjectPath\":\\s*\"([^\"]+)\""))
{
    var p = Regex.Replace(m.Groups[1].Value, @"\.\d+$", "");
    var name = p.Split('/').Last();
    if (name.StartsWith("T_", StringComparison.OrdinalIgnoreCase) || p.Contains("Texture", StringComparison.OrdinalIgnoreCase))
        paths.Add(p);
}

// 3) Export PNG
foreach (var p in paths)
{
    try
    {
        if (!provider.TryLoadPackageObject<UTexture2D>(p, out var tex)) continue;
        // Selon la version de CUE4Parse-Conversion : tex.Decode() -> SKBitmap, ou tex.Decode(ETexturePlatform.DesktopMobile)?.ToSkBitmap()
        using var bmp = tex.Decode();
        if (bmp == null) continue;
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        var file = Path.Combine(outDir, "textures", p.Split('/').Last() + ".png");
        File.WriteAllBytes(file, data.ToArray());
        Console.WriteLine("OK  " + file);
    }
    catch (Exception e) { Console.WriteLine($"ERR {p}: {e.Message}"); }
}
