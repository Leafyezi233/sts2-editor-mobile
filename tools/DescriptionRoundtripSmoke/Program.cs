using System.Text.Json;
using STS2EditorMobile.Content;

int passed = 0;

void Check(bool ok, string name)
{
    if (!ok) throw new Exception("FAILED: " + name);
    Console.WriteLine("PASS " + name);
    passed++;
}

void Reject(Action action, string name)
{
    try { action(); }
    catch (ArgumentException) { Check(true, name); return; }
    throw new Exception("ACCEPTED INVALID: " + name);
}

ContentPackage MakeV4(CardDefinition card) => new()
{
    SchemaVersion = 4,
    PackageId = "desc_smoke",
    Name = "动态描述冒烟包",
    Cards = new() { card }
};

// 1. Default template generation across all 7 effect kinds, targets, and 5 conditions.
var allEffects = new List<EffectDefinition>
{
    new() { Kind = "damage", Amount = 6, UpgradedAmount = 9, Target = "single_enemy" },
    new() { Kind = "damage", Amount = 5, UpgradedAmount = 8, Target = "all_enemies", Condition = new() { Kind = "hp_percent_at_most", Value = 50 } },
    new() { Kind = "block", Amount = 7, UpgradedAmount = 10, Target = "self", Condition = new() { Kind = "has_block", Value = 5 } },
    new() { Kind = "draw", Amount = 1, UpgradedAmount = 2, Target = "self", Condition = new() { Kind = "hand_count_at_least", Value = 4 } },
    new() { Kind = "energy", Amount = 1, UpgradedAmount = 2, Target = "self", Condition = new() { Kind = "is_upgraded", Value = 0 } },
    new() { Kind = "strength", Amount = 2, UpgradedAmount = 3, Target = "self" },
    new() { Kind = "weak", Amount = 1, UpgradedAmount = 2, Target = "all_enemies" },
    new() { Kind = "vulnerable", Amount = 2, UpgradedAmount = 3, Target = "auto" }
};
var fullCard = new CardDefinition { CardId = "combo_strike", Title = "连击", Effects = allEffects };
var fullPkg = MakeV4(fullCard);
fullPkg.Validate();

string autoTemplate = CardDescriptionHelper.BuildDefaultTemplate(fullCard);
CardDescriptionHelper.ValidateTemplate(fullCard, autoTemplate);
Check(autoTemplate.Contains("{eff_0:diff()}") && autoTemplate.Contains("{eff_7:diff()}"), "auto template emits indexed diff placeholders");
Check(autoTemplate.Contains("对所有敌人造成{eff_1:diff()}点伤害") && autoTemplate.Contains("生命≤50%时"), "auto template encodes AOE target and condition prefix");

// 2. JSON roundtrip + base/upgraded/buffed preview rendering with zero leftover braces.
string json = JsonSerializer.Serialize(fullPkg);
var restored = JsonSerializer.Deserialize<ContentPackage>(json)!;
restored.Validate();
var rc = restored.Cards[0];
string basePreview = CardDescriptionHelper.RenderStaticPreview(rc, upgraded: false);
string upgradedPreview = CardDescriptionHelper.RenderStaticPreview(rc, upgraded: true);
string buffedPreview = CardDescriptionHelper.RenderStaticPreview(rc, upgraded: false, strengthBonus: 3, dexterityBonus: 2);

Check(!basePreview.Contains('{') && !basePreview.Contains('}'), "base preview has zero unresolved braces");
Check(!upgradedPreview.Contains('{') && !upgradedPreview.Contains('}'), "upgraded preview has zero unresolved braces");
Check(basePreview.Contains("造成6点伤害") && basePreview.Contains("获得7点格挡"), "base preview renders base values");
Check(upgradedPreview.Contains("造成9点伤害") && upgradedPreview.Contains("获得10点格挡"), "upgraded preview renders upgraded values");
Check(buffedPreview.Contains("造成9点伤害") && buffedPreview.Contains("对所有敌人造成8点伤害") && buffedPreview.Contains("获得9点格挡"),
    "buffed preview reflects strength and dexterity modifiers");

// 3. Custom valid description template roundtrip.
var customCard = new CardDefinition
{
    CardId = "custom_desc",
    Title = "自定义文案",
    Effects = new()
    {
        new() { Kind = "damage", Amount = 8, UpgradedAmount = 12, Target = "all_enemies" },
        new() { Kind = "block", Amount = 4, UpgradedAmount = 6, Target = "self" }
    },
    DescriptionTemplate = "全体打击：造成{eff_0:diff()}点伤害，并获得{eff_1}点格挡。"
};
var customPkg = MakeV4(customCard);
customPkg.Validate();
var customRestored = JsonSerializer.Deserialize<ContentPackage>(JsonSerializer.Serialize(customPkg))!;
customRestored.Validate();
Check(CardDescriptionHelper.RenderStaticPreview(customRestored.Cards[0], true) == "全体打击：造成12点伤害，并获得6点格挡。",
    "custom description template survives roundtrip and renders cleanly");

// 4. Reject malformed templates, out-of-range indices, unknown keys, nested braces, and oversized templates.
Reject(() => MakeV4(new() { CardId = "bad_open", Title = "坏", Effects = new() { new() }, DescriptionTemplate = "造成{eff_0点伤害" }).Validate(), "reject unclosed brace");
Reject(() => MakeV4(new() { CardId = "bad_close", Title = "坏", Effects = new() { new() }, DescriptionTemplate = "造成eff_0}点伤害" }).Validate(), "reject unmatched closing brace");
Reject(() => MakeV4(new() { CardId = "bad_nest", Title = "坏", Effects = new() { new() }, DescriptionTemplate = "造成{{eff_0}}点伤害" }).Validate(), "reject nested braces");
Reject(() => MakeV4(new() { CardId = "bad_idx", Title = "坏", Effects = new() { new() }, DescriptionTemplate = "造成{eff_9:diff()}点伤害" }).Validate(), "reject out-of-range effect index");
Reject(() => MakeV4(new() { CardId = "bad_key", Title = "坏", Effects = new() { new() }, DescriptionTemplate = "造成{Damage:diff()}点伤害" }).Validate(), "reject unknown placeholder key");
Reject(() => MakeV4(new() { CardId = "bad_fmt", Title = "坏", Effects = new() { new() }, DescriptionTemplate = "造成{eff_0:exec()}点伤害" }).Validate(), "reject unsupported SmartFormat modifier");
Reject(() => MakeV4(new() { CardId = "bad_len", Title = "坏", Effects = new() { new() }, DescriptionTemplate = new string('a', 513) }).Validate(), "reject template exceeding 512 chars");

// 5. Reject schema < 4 using v4 features.
Reject(() => new ContentPackage
{
    SchemaVersion = 3,
    PackageId = "legacy_bad",
    Name = "旧版",
    Cards = new() { new() { CardId = "c1", Title = "卡", Effects = new() { new() { Target = "all_enemies" } } } }
}.Validate(), "reject explicit target on schema 3");

Reject(() => new ContentPackage
{
    SchemaVersion = 3,
    PackageId = "legacy_bad2",
    Name = "旧版",
    Cards = new() { new() { CardId = "c1", Title = "卡", Effects = new() { new() { Condition = new() { Kind = "is_upgraded" } } } } }
}.Validate(), "reject effect condition on schema 3");

Console.WriteLine($"RESULT {passed} PASS; description roundtrip checks completed without game runtime.");
