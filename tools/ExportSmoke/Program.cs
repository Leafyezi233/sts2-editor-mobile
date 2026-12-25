using Mono.Cecil;
using Sts2ContentExport;
using STS2EditorMobile.Content;

var template = File.ReadAllBytes(args[0]);
ContentPackage Make(string id) => new() { PackageId = id, Name = id, Cards = new() {
    new() { CardId = "strike", Title = "新卡", Effects = new() { new() } } } };
var a = Make("alpha"); var b = Make("beta");
using var asmA = AssemblyDefinition.ReadAssembly(new MemoryStream(PackageExporter.BuildAssembly(a, template)));
using var asmB = AssemblyDefinition.ReadAssembly(new MemoryStream(PackageExporter.BuildAssembly(b, template)));
void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS " + message); }
Check(asmA.Name.Name != asmB.Name.Name, "two packages have distinct assembly identities");
Check(PackageExporter.TypeName(a, a.Cards[0]) != PackageExporter.TypeName(b, b.Cards[0]), "same local card ID has distinct global type names");
var stable = PackageExporter.TypeName(a, a.Cards[0]);
a.Cards.Insert(0, new() { CardId = "other", Title = "其他卡", Effects = new() { new() } });
Check(PackageExporter.TypeName(a, a.Cards[1]) == stable, "adding/reordering cards preserves identity");
Check(asmA.MainModule.Types.Any(t => t.Name == stable && t.Methods.Any(m => m.IsConstructor)), "generated concrete card has constructor");
Check(asmA.MainModule.Resources.Any(r => r.Name == "content.json"), "content embedded in output");
Check(!asmA.MainModule.AssemblyReferences.Any(r => r.Name.Contains("Editor") || r.Name == "Mono.Cecil"), "output has no editor or exporter dependency");
using (var zip = new System.IO.Compression.ZipArchive(new MemoryStream(PackageExporter.BuildModZip(b, template))))
{
    Check(zip.Entries.Any(e => e.FullName == "Sts2Content_beta/Sts2Content_beta.json") &&
          zip.Entries.Any(e => e.FullName == "Sts2Content_beta/Sts2Content_beta.dll"), "mod ZIP contains matching manifest and DLL");
}
Check(asmA.MainModule.Types.Any(t => t.CustomAttributes.Any(a => a.AttributeType.Name == "ModInitializerAttribute")), "output retains game mod initializer");
a.Cards.Add(a.Cards[0]);
bool rejected = false;
try { a.Validate(); } catch (ArgumentException) { rejected = true; }
Check(rejected, "duplicate IDs rejected");
foreach (var invalid in new[] { "alpha\n", "../alpha", "Alpha", "", new string('a', 49) })
{
    bool invalidRejected = false;
    try { ContentPackage.RequireId(invalid); } catch (ArgumentException) { invalidRejected = true; }
    Check(invalidRejected, "invalid ID rejected: " + System.Text.Json.JsonSerializer.Serialize(invalid));
}
if (args.Length > 1)
{
    using var editor = AssemblyDefinition.ReadAssembly(args[1]);
    var embedded = (EmbeddedResource)editor.MainModule.Resources.Single(r => r.Name == "content-template.dll");
    Check(embedded.GetResourceData().SequenceEqual(template), "editor embeds current runtime template bytes");
    using var exported = AssemblyDefinition.ReadAssembly(new MemoryStream(PackageExporter.BuildAssembly(b, embedded.GetResourceData())));
    Check(exported.Name.Name == "Sts2Content_beta", "export succeeds from editor embedded template");
}
var extended = Make("extended");
var card = extended.Cards[0];
card.Type = "Skill"; card.Rarity = "Rare"; card.Pool = "SilentCardPool"; card.UpgradedCost = 0;
card.Keywords.AddRange(new[] { "Exhaust", "Ethereal", "Innate", "Retain" });
card.Effects = new[] { "strength", "weak", "vulnerable" }.Select(k => new EffectDefinition { Kind=k }).ToList();
extended.Validate();
using (var generated = AssemblyDefinition.ReadAssembly(new MemoryStream(PackageExporter.BuildAssembly(extended,template))))
{
    var resource = (EmbeddedResource)generated.MainModule.Resources.Single(r=>r.Name=="content.json");
    var restored = System.Text.Json.JsonSerializer.Deserialize<ContentPackage>(resource.GetResourceData())!;
    restored.Validate(); var c=restored.Cards[0];
    Check(c.Type=="Skill" && c.Rarity=="Rare" && c.Pool=="SilentCardPool" && c.UpgradedCost==0 && c.Keywords.SequenceEqual(card.Keywords) && c.Effects.Select(e=>e.Kind).SequenceEqual(card.Effects.Select(e=>e.Kind)), "extended attributes and powers survive export roundtrip");
}
using (var zip = new System.IO.Compression.ZipArchive(new MemoryStream(PackageExporter.BuildModZip(extended,template))))
using (var manifest = System.Text.Json.JsonDocument.Parse(zip.GetEntry("Sts2Content_extended/Sts2Content_extended.json")!.Open()))
    Check(manifest.RootElement.GetProperty("min_game_version").GetString()=="0.114.0" && !manifest.RootElement.TryGetProperty("minGameVersion",out _), "manifest uses observed workshop version field");
var legacy = System.Text.Json.JsonSerializer.Deserialize<CardDefinition>("{}")!;
Check(legacy.Type=="Auto" && legacy.Pool=="IroncladCardPool" && legacy.Rarity=="Common" && legacy.UpgradedCost==null && legacy.Keywords.Count==0, "legacy omitted attributes retain defaults");
foreach (var mutate in new Action<CardDefinition>[] { c=>c.Pool="bad", c=>c.Type="bad",c=>c.Rarity="bad",c=>c.UpgradedCost=10,c=>c.Keywords.Add("bad"),c=>c.Effects[0].Kind="bad" })
{
    var invalid=Make("invalid");mutate(invalid.Cards[0]);bool fails=false;
    try { invalid.Validate(); } catch(ArgumentException) { fails=true; }
    Check(fails,"invalid extended attribute rejected");
}
// Schema 4 roundtrip: explicit AOE target, condition, and custom description template.
var v4 = Make("schema4_pack");
v4.SchemaVersion = 4;
var v4Card = v4.Cards[0];
v4Card.Effects = new()
{
    new() { Kind = "damage", Amount = 7, UpgradedAmount = 10, Target = "all_enemies" },
    new() { Kind = "block", Amount = 5, UpgradedAmount = 8, Target = "self", Condition = new() { Kind = "has_block", Value = 4 } }
};
v4Card.DescriptionTemplate = "对所有敌人造成{eff_0:diff()}点伤害。格挡≥4时，获得{eff_1:diff()}点格挡。";
v4.Validate();
using (var generatedV4 = AssemblyDefinition.ReadAssembly(new MemoryStream(PackageExporter.BuildAssembly(v4, template))))
{
    var resource = (EmbeddedResource)generatedV4.MainModule.Resources.Single(r => r.Name == "content.json");
    var restored = System.Text.Json.JsonSerializer.Deserialize<ContentPackage>(resource.GetResourceData())!;
    restored.Validate();
    var c = restored.Cards[0];
    Check(restored.SchemaVersion == 4 && c.Effects[0].Target == "all_enemies" &&
          c.Effects[1].Condition?.Kind == "has_block" && c.Effects[1].Condition?.Value == 4 &&
          c.DescriptionTemplate == v4Card.DescriptionTemplate,
          "schema 4 target, condition and description template survive export roundtrip");
}
foreach (var badV4 in new Action<CardDefinition>[]
{
    c => c.Effects[0].Target = "invalid_target",
    c => c.Effects[0].Condition = new() { Kind = "hp_percent_at_most", Value = 0 },
    c => c.DescriptionTemplate = "坏模板{eff_9:diff()}"
})
{
    var invalidV4 = Make("invalid_v4");
    invalidV4.SchemaVersion = 4;
    badV4(invalidV4.Cards[0]);
    bool fails = false;
    try { invalidV4.Validate(); } catch (ArgumentException) { fails = true; }
    Check(fails, "invalid schema 4 card field rejected");
}

// PR-3: Embedded PNG assets roundtrip, SHA256 verification, and security guards.
byte[] validPng = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4, 0x89, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x44, 0x41, 0x54, 0x78, 0x9C, 0x63, 0xF8, 0xCF, 0xC0, 0xF0, 0x1F, 0x00, 0x05, 0x00, 0x01, 0xFF, 0x89, 0x99, 0x3D, 0x1D, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82 };
string validPngSha = PngAssetGuard.ComputeSha256Hex(validPng);
var v4Assets = Make("schema4_assets");
v4Assets.SchemaVersion = 4;
v4Assets.Assets.Add(new AssetEntryDefinition { AssetId = "card_hero_art", FileName = "hero_art.png", Usage = "card", Sha256 = validPngSha });
v4Assets.Cards[0].CustomArtAssetId = "card_hero_art";
v4Assets.Validate();
var assetMap = new Dictionary<string, byte[]> { ["hero_art.png"] = validPng };
using (var generatedAssetDll = AssemblyDefinition.ReadAssembly(new MemoryStream(PackageExporter.BuildAssembly(v4Assets, template, assetMap))))
{
    var pngRes = (EmbeddedResource)generatedAssetDll.MainModule.Resources.Single(r => r.Name == "assets/hero_art.png");
    Check(pngRes.GetResourceData().SequenceEqual(validPng), "embedded PNG asset bytes survive export intact");
}
// Reject invalid PNG magic header
{
    var badMap = new Dictionary<string, byte[]> { ["hero_art.png"] = new byte[48] };
    bool fails = false;
    try { PackageExporter.BuildAssembly(v4Assets, template, badMap); } catch (Exception) { fails = true; }
    Check(fails, "non-PNG magic header rejected on export");
}
// Reject oversized PNG dimensions (>1024x1024)
{
    byte[] widePng = (byte[])validPng.Clone();
    widePng[16] = 0x00; widePng[17] = 0x00; widePng[18] = 0x08; widePng[19] = 0x00; // width = 2048
    bool fails = false;
    try { PngAssetGuard.ValidatePngBytes(widePng, out _, out _); } catch (ArgumentException) { fails = true; }
    Check(fails, "oversized PNG dimensions (>1024) rejected");
}
// Reject SHA256 mismatch on export
{
    var mismatchPkg = Make("schema4_sha_mismatch");
    mismatchPkg.SchemaVersion = 4;
    mismatchPkg.Assets.Add(new AssetEntryDefinition { AssetId = "card_hero_art", FileName = "hero_art.png", Usage = "card", Sha256 = new string('0', 64) });
    mismatchPkg.Cards[0].CustomArtAssetId = "card_hero_art";
    bool fails = false;
    try { PackageExporter.BuildAssembly(mismatchPkg, template, assetMap); } catch (InvalidDataException) { fails = true; }
    Check(fails, "SHA256 mismatch rejected on export");
}
// Reject path traversal, uppercase filename, usage mismatch, and schema 3 assets
foreach (var mutatePkg in new Action<ContentPackage>[]
{
    p => p.Assets.Add(new AssetEntryDefinition { AssetId = "card_bad", FileName = "../evil.png", Usage = "card", Sha256 = validPngSha }),
    p => p.Assets.Add(new AssetEntryDefinition { AssetId = "card_bad", FileName = "Hero.PNG", Usage = "card", Sha256 = validPngSha }),
    p => { p.Assets.Add(new AssetEntryDefinition { AssetId = "relic_art", FileName = "relic_art.png", Usage = "relic", Sha256 = validPngSha }); p.Cards[0].CustomArtAssetId = "relic_art"; },
    p => { p.SchemaVersion = 3; p.Assets.Add(new AssetEntryDefinition { AssetId = "card_art", FileName = "card_art.png", Usage = "card", Sha256 = validPngSha }); }
})
{
    var badPkg = Make("bad_asset_pkg");
    badPkg.SchemaVersion = 4;
    mutatePkg(badPkg);
    bool fails = false;
    try { badPkg.Validate(); } catch (ArgumentException) { fails = true; }
    Check(fails, "invalid asset metadata or schema constraint rejected");
}

Console.WriteLine("Structural checks only; no game or Godot loaded.");
