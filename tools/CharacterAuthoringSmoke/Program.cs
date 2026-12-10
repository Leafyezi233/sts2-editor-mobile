using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;
using STS2EditorMobile.Content;
using Sts2ContentExport;

static void Check(bool ok, string caption)
{
    if (!ok) throw new Exception(caption);
    Console.WriteLine("PASS " + caption);
}

static ContentPackage Example(string packageId) => new()
{
    SchemaVersion = 3,
    PackageId = packageId,
    Name = "旅人测试包",
    Characters = new() { new() { CharacterId = "traveler", Title = "旅人" } },
    Cards = new()
    {
        new() { CardId = "step", Title = "脚步", CharacterId = "traveler", Effects = new() { new() } },
        new() { CardId = "brace", Title = "站稳", Pool = "ColorlessCardPool", Effects = new() { new() { Kind = "block" } } }
    },
    Relics = new()
    {
        new() { RelicId = "badge", Title = "徽章", Rules = new() { new() { Effects = new() { new() { Kind = "block" } } } } }
    }
};

static void Reject(string caption, Action<ContentPackage> change, params string[] expected)
{
    var package = Example("alpha");
    change(package);
    try { package.Validate(); }
    catch (ArgumentException error)
    {
        Check(expected.All(part => error.Message.Contains(part, StringComparison.Ordinal)), caption + " (" + error.Message + ")");
        return;
    }
    throw new Exception("Invalid input accepted: " + caption);
}

static byte[] Template()
{
    // A synthetic structural fixture only: neither a game assembly nor a runnable mod.
    using var asm = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition("Fixture", new Version(1, 0)), "Fixture", ModuleKind.Dll);
    var mod = asm.MainModule;
    foreach (var name in new[] { "DefinedCharacter", "DefinedCharacterPool", "DefinedCard", "DefinedRelic" })
    {
        var parent = new TypeDefinition("Sts2ContentRuntime", name, TypeAttributes.Public, mod.TypeSystem.Object);
        mod.Types.Add(parent);
        var ctor = new MethodDefinition(".ctor", MethodAttributes.Family | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, mod.TypeSystem.Void);
        parent.Methods.Add(ctor);
        ctor.Parameters.Add(new ParameterDefinition("id", ParameterAttributes.None, mod.TypeSystem.String));
        var il = ctor.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, mod.ImportReference(typeof(object).GetConstructor(Type.EmptyTypes)!));
        il.Emit(OpCodes.Ret);
    }
    using var data = new MemoryStream();
    asm.Write(data);
    return data.ToArray();
}

static AssemblyDefinition Export(ContentPackage package, byte[] template) =>
    AssemblyDefinition.ReadAssembly(new MemoryStream(PackageExporter.BuildAssembly(package, template)));

static (string Type, string LocalId) Emitted(AssemblyDefinition asm, string category)
{
    var type = asm.MainModule.Types.Single(t => t.Namespace == "Sts2ContentRuntime." + category);
    return (type.FullName, (string)type.Methods.Single(m => m.IsConstructor).Body.Instructions.Single(i => i.OpCode == OpCodes.Ldstr).Operand);
}

var alpha = Example("alpha");
alpha.Validate();
var template = Template();
using var before = Export(alpha, template);
var originalId = alpha.Characters[0].CharacterId;
alpha.Characters[0] = new()
{
    CharacterId = originalId, Title = "巡夜人", Description = "换了名字和模板，仍是同一角色。",
    BaseCharacter = "Silent", StartingHp = 63, StartingGold = 122,
    UseBaseStartingDeck = false, UseBaseStartingRelics = true,
    StartingDeck = new() { new() { CardId = "brace", Count = 1 }, new() { CardId = "step", Count = 2 } },
    StartingRelics = new() { "badge" }
};
alpha.Validate();

var temp = Path.Combine(Path.GetTempPath(), "sts2-character-smoke-" + Guid.NewGuid().ToString("N"));
ContentPackage restored;
Directory.CreateDirectory(temp);
try
{
    var path = Path.Combine(temp, "draft.json");
    File.WriteAllText(path, JsonSerializer.Serialize(alpha));
    restored = JsonSerializer.Deserialize<ContentPackage>(File.ReadAllText(path))!;
    restored.Validate();
}
finally { Directory.Delete(temp, recursive: true); }

var traveler = restored.Characters.Single();
Check(traveler.CharacterId == originalId && traveler.Title == "巡夜人" && traveler.Description.Contains("同一角色") &&
      traveler.BaseCharacter == "Silent" && traveler.StartingHp == 63 && traveler.StartingGold == 122,
      "create, edit, and reload JSON without changing role ID");
Check(!traveler.UseBaseStartingDeck && traveler.UseBaseStartingRelics &&
      traveler.StartingDeck.Select(x => (x.CardId, x.Count)).SequenceEqual(new[] { ("brace", 1), ("step", 2) }) &&
      traveler.StartingRelics.SequenceEqual(new[] { "badge" }), "independent template flags, ordered card counts and relic choices round-trip");
Check(restored.Cards.Single(c => c.CharacterId == originalId).CardId == "step" &&
      restored.Cards.Single(c => c.CardId == "brace").CharacterId == null &&
      restored.Relics[0].Pool == "SharedRelicPool", "choosing an initial card/relic does not change its pool ownership");

var onlyRole = Example("only_role");
onlyRole.Cards.Clear();
onlyRole.Relics.Clear();
onlyRole.Validate();
Check(!onlyRole.HasCharacterPoolCards("traveler"), "character-only package uses the base reward pool");
Check(restored.HasCharacterPoolCards("traveler"), "explicit card ownership selects the custom reward pool");
var otherRole = new CharacterDefinition
{
    CharacterId = "guide", Title = traveler.Title, UseBaseStartingDeck = false,
    StartingDeck = new() { new() { CardId = "step" } }
};
restored.Characters.Add(otherRole);
restored.Validate();
Check(!restored.HasCharacterPoolCards(otherRole.CharacterId), "a starting card owned by another role does not select the custom reward pool");
restored.Characters.Remove(otherRole);

using var after = Export(restored, template);
using var other = Export(Example("beta"), template);
foreach (var category in new[] { "Characters", "CardPools", "Relics" })
{
    var a = Emitted(before, category);
    var b = Emitted(other, category);
    Check(a == Emitted(after, category), category + " identity remains stable after editing");
    Check(a.LocalId == b.LocalId && a.Type != b.Type, category + " distinct generated IDs for same local ID in another package");
}

Reject("missing card names the role and the specific reference", p => p.Characters[0].StartingDeck.Add(new() { CardId = "unknown_card" }), "alpha:traveler", "unknown_card");
Reject("qualified cross-package card reference is rejected", p => p.Characters[0].StartingDeck.Add(new() { CardId = "beta:step" }), "alpha:traveler", "beta:step");
Reject("missing relic names the role and the specific reference", p => p.Characters[0].StartingRelics.Add("unknown_relic"), "alpha:traveler", "unknown_relic");
Reject("qualified cross-package relic reference is rejected", p => p.Characters[0].StartingRelics.Add("beta:badge"), "alpha:traveler", "beta:badge");
Reject("card duplicate asks for quantity", p => p.Characters[0].StartingDeck.AddRange(new[] { new StartingCardDefinition { CardId = "step" }, new StartingCardDefinition { CardId = "step" } }), "alpha:traveler", "step", "重复", "数量");
Reject("relic duplicate is identified", p => p.Characters[0].StartingRelics.AddRange(new[] { "badge", "badge" }), "alpha:traveler", "badge", "重复");
Reject("oversized quantity identified before summing", p => p.Characters[0].StartingDeck.Add(new() { CardId = "step", Count = int.MaxValue }), "alpha:traveler", "step", "1–20");
Reject("package quantity cap excludes template", p =>
{
    for (int i = 0; i < 6; i++)
    {
        string id = "card_" + i;
        p.Cards.Add(new() { CardId = id, Title = id, Effects = new() { new() } });
        p.Characters[0].StartingDeck.Add(new() { CardId = id, Count = 20 });
    }
}, "alpha:traveler", "120", "100");
Reject("disabled template card list requires replacement", p => p.Characters[0].UseBaseStartingDeck = false, "alpha:traveler", "至少选一张");
Reject("disabled template relic list requires replacement", p => p.Characters[0].UseBaseStartingRelics = false, "alpha:traveler", "至少选一件");
Reject("owned card requires an existing custom role", p => p.Cards[0].CharacterId = "not_a_role", "not_a_role");
Reject("relic has no custom character pool", p => p.Relics[0].Pool = "traveler", "Unsupported relic pool");
Console.WriteLine("Offline JSON, validation and exporter-structure tests only. No game, Godot, save, or gameplay was loaded.");
