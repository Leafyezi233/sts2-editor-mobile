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
    Check(manifest.RootElement.GetProperty("min_game_version").GetString()=="0.111.0" && !manifest.RootElement.TryGetProperty("minGameVersion",out _), "manifest uses observed workshop version field");
var legacy = System.Text.Json.JsonSerializer.Deserialize<CardDefinition>("{}")!;
Check(legacy.Type=="Auto" && legacy.Pool=="IroncladCardPool" && legacy.Rarity=="Common" && legacy.UpgradedCost==null && legacy.Keywords.Count==0, "legacy omitted attributes retain defaults");
foreach (var mutate in new Action<CardDefinition>[] { c=>c.Pool="bad", c=>c.Type="bad",c=>c.Rarity="bad",c=>c.UpgradedCost=10,c=>c.Keywords.Add("bad"),c=>c.Effects[0].Kind="bad" })
{
    var invalid=Make("invalid");mutate(invalid.Cards[0]);bool fails=false;
    try { invalid.Validate(); } catch(ArgumentException) { fails=true; }
    Check(fails,"invalid extended attribute rejected");
}
Console.WriteLine("Structural checks only; no game or Godot loaded.");
