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

// Phase 2A (Schema 5): Random Events 2.0 (weighted outcomes + conditions) & Enhanced Relics 2.0
{
    var v5 = new ContentPackage
    {
        SchemaVersion = 5,
        PackageId = "phase2_smoke",
        Name = "Phase 2A 随机事件与遗物测试",
        Relics = new()
        {
            RelicExample.CreatePreset("tempo_watch", "every_3_turns_energy"),
            RelicExample.CreatePreset("cracked_marble", "combat_start_vuln_all"),
            RelicExample.CreatePreset("ember_hourglass", "turn_start_damage_all"),
            RelicExample.CreatePreset("last_stand_charm", "low_hp_shield")
        },
        Events = new() { EventExample.CreateRandom("mist_shrine") }
    };
    // Add an option gated by a same-package relic
    v5.Events[0].Pages[0].Options.Add(new EventOptionDefinition
    {
        OptionId = "relic_echo",
        Title = "共鸣怀表",
        Description = "持有节拍怀表时可触发，获得 30 金币。",
        RequiredRelicId = "tempo_watch",
        EndEvent = true,
        Effects = new() { new() { Kind = "gold", Amount = 30 } }
    });
    v5.Validate();

    // Verify PickOutcome weighted distribution boundaries
    var prayOutcomes = v5.Events[0].Pages[0].Options[0].Outcomes;
    Check(ContentPackage.PickOutcome(prayOutcomes, 0).OutcomeId == "blessing", "weighted roll 0 picks blessing (70%)");
    Check(ContentPackage.PickOutcome(prayOutcomes, 69).OutcomeId == "blessing", "weighted roll 69 picks blessing");
    Check(ContentPackage.PickOutcome(prayOutcomes, 70).OutcomeId == "backfire", "weighted roll 70 picks backfire (30%)");
    Check(ContentPackage.PickOutcome(prayOutcomes, 99).OutcomeId == "backfire", "weighted roll 99 picks backfire");

    // Verify flow summary formatting
    string flow = EventExample.SummarizeFlow(v5.Events[0]);
    Check(flow.Contains("70%") && flow.Contains("30%") && flow.Contains("遗物:tempo_watch"), "event flow summary lists weights and relic condition");

    // Verify export roundtrip preserves Schema 5 fields
    using var v5Dll = AssemblyDefinition.ReadAssembly(new MemoryStream(PackageExporter.BuildAssembly(v5, template)));
    var v5Json = (EmbeddedResource)v5Dll.MainModule.Resources.Single(r => r.Name == "content.json");
    var restored5 = System.Text.Json.JsonSerializer.Deserialize<ContentPackage>(v5Json.GetResourceData())!;
    Check(restored5.SchemaVersion == 5 &&
        restored5.Events[0].Pages[0].Options[0].Outcomes.Count == 2 &&
        restored5.Events[0].Pages[0].Options[1].MaxHpPercent == 50 &&
        restored5.Relics[0].Rules[0].TriggerEveryNTurns == 3 &&
        restored5.Relics[1].Rules[0].Effects[0].Kind == "vulnerable_all" &&
        restored5.Relics[2].Rules[0].Effects[0].Kind == "damage_all",
        "schema 5 random event & enhanced relic roundtrip");

    // Verify Schema 4 rejects Schema 5 features
    foreach (var badMutation in new Action<ContentPackage>[]
    {
        p => { p.SchemaVersion = 4; p.Relics.Add(RelicExample.CreatePreset("r_bad", "every_3_turns_energy")); },
        p => { p.SchemaVersion = 4; p.Relics.Add(RelicExample.CreatePreset("r_bad2", "combat_start_vuln_all")); },
        p => { p.SchemaVersion = 4; p.Events.Add(EventExample.CreateRandom("e_bad")); },
        p => { p.SchemaVersion = 5; var ev = EventExample.CreateRandom("e_cycle"); ev.Pages[1].IsEnd = false; ev.Pages[1].Options.Add(new EventOptionDefinition { OptionId = "loop", Title = "回环", EndEvent = false, NextPageId = "start" }); p.Events.Add(ev); },
        p => { p.SchemaVersion = 5; var ev = EventExample.CreateRandom("e_bad_relic"); ev.Pages[0].Options[0].RequiredRelicId = "missing_relic"; p.Events.Add(ev); },
        p => { p.SchemaVersion = 5; var r = RelicExample.CreatePreset("r_bad_range", "low_hp_shield"); r.Rules[0].HealthPercentAtLeast = 80; r.Rules[0].HealthPercentAtMost = 50; p.Relics.Add(r); }
    })
    {
        var bad = Make("bad_v5");
        badMutation(bad);
        bool fails = false;
        try { bad.Validate(); } catch (ArgumentException) { fails = true; }
        Check(fails, "invalid schema 5 event/relic constraint rejected");
    }
}

// Phase 2B (Schema 6): Custom Potions, gain_max_hp/lose_max_hp, and event/relic grant_potion
{
    var v6 = new ContentPackage
    {
        SchemaVersion = 6,
        PackageId = "phase2b_potions",
        Name = "Phase 2B 药水与最大生命测试",
        Potions = new()
        {
            PotionExample.CreatePreset("strength_brew", "strength_brew"),
            PotionExample.CreatePreset("fire_flask", "fire_flask"),
            PotionExample.CreatePreset("venom_mist", "venom_mist"),
            PotionExample.CreatePreset("vitality_elixir", "vitality_elixir")
        },
        Events = new() { EventExample.CreateRandom("shrine_potion") }
    };
    v6.Events[0].Pages[0].Options.Add(new EventOptionDefinition
    {
        OptionId = "take_elixir",
        Title = "收取圣水（失去 2 最大生命）",
        Description = "减少 2 点最大生命，获得复苏圣水。",
        EndEvent = true,
        Effects = new()
        {
            new() { Kind = "lose_max_hp", Amount = 2 },
            new() { Kind = "grant_potion", Amount = 1, Content = new ContentReference { PackageId = "phase2b_potions", Kind = "potion", ContentId = "vitality_elixir" } }
        }
    });
    v6.Validate();

    using var v6Dll = AssemblyDefinition.ReadAssembly(new MemoryStream(PackageExporter.BuildAssembly(v6, template)));
    Check(v6Dll.MainModule.Types.Count(t => t.Namespace.EndsWith(".Potions")) == 4, "exported DLL contains 4 concrete DefinedPotion types");
    var v6Json = (EmbeddedResource)v6Dll.MainModule.Resources.Single(r => r.Name == "content.json");
    var restored6 = System.Text.Json.JsonSerializer.Deserialize<ContentPackage>(v6Json.GetResourceData())!;
    Check(restored6.SchemaVersion == 6 && restored6.Potions.Count == 4 &&
        restored6.Potions[3].Usage == "AnyTime" && restored6.Potions[3].Effects[1].Kind == "gain_max_hp",
        "schema 6 custom potions roundtrip");

    // Reject Schema 5 potions, AnyTime non-Self potion, and missing grant_potion reference
    foreach (var badMut in new Action<ContentPackage>[]
    {
        p => { p.SchemaVersion = 5; p.Potions.Add(PotionExample.CreatePreset("p1", "strength_brew")); },
        p => { p.SchemaVersion = 6; var po = PotionExample.CreatePreset("p2", "fire_flask"); po.Usage = "AnyTime"; p.Potions.Add(po); },
        p => { p.SchemaVersion = 6; var ev = EventExample.Create("e1"); ev.Pages[0].Options[1].Effects.Add(new ContentAction { Kind = "grant_potion", Amount = 1, Content = new ContentReference { PackageId = p.PackageId, Kind = "potion", ContentId = "missing_pot" } }); p.Events.Add(ev); }
    })
    {
        var bad = Make("bad_v6");
        badMut(bad);
        bool fails = false;
        try { bad.Validate(); } catch (ArgumentException) { fails = true; }
        Check(fails, "invalid schema 6 potion constraint rejected");
    }
}

Console.WriteLine("Structural checks only; no game or Godot loaded.");
