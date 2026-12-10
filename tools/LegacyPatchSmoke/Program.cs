using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using STS2EditorMobile;

static void Assert(bool yes, string label)
{
    if (!yes) throw new Exception(label);
    Console.WriteLine("PASS " + label);
}
static CardPatch Variable(string kind, string id, double value) => new() { id = id, kind = kind, vars = new() { ["Value"] = value } };
static PatchFile Records(params CardPatch[] patches) => new() { cards = [..patches] };

var card = new CardModel { Id = "CARD.FIXTURE", Title = "Fixture card" };
var ambiguousOriginal = new CardModel { Id = "CARD.AMBIGUOUS" };
var relic = new RelicModel { Id = "RELIC.FIXTURE" };
var potion = new PotionModel { Id = "POTION.FIXTURE" };
var transientPotion = new TransientPotion { Id = "POTION.TRANSIENT" };
var evt = new EventModel { Id = "EVENT.FIXTURE" };
var transientEvent = new TransientEvent { Id = "EVENT.TRANSIENT", SharedDescriptionKey = evt.Id };
var character = new CharacterModel { Id = "CHARACTER.FIXTURE" };
var otherModule = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Fixture.ThirdParty"), AssemblyBuilderAccess.Run)
    .DefineDynamicModule("Fixture");
var otherType = otherModule.DefineType("ThirdPartyCard", TypeAttributes.Public, typeof(CardModel)).CreateType()!;
var other = (CardModel)Activator.CreateInstance(otherType)!;
var duplicate = (CardModel)Activator.CreateInstance(otherType)!;
typeof(CardModel).GetProperty("Id")!.SetValue(other, "ThirdParty.CustomCard");
typeof(CardModel).GetProperty("Id")!.SetValue(duplicate, ambiguousOriginal.Id);
ModelDb.AllCards.AddRange([duplicate, other, card, ambiguousOriginal]);
ModelDb.AllRelics.Add(relic);
ModelDb.AllPotions.AddRange([potion, transientPotion]);
ModelDb.AllEvents.AddRange([evt, transientEvent]);
ModelDb.AllCharacters.Add(character);
LocManager.Instance.Table.Add(card.Id, "Count {Value:diff()}");
LocManager.Instance.Table.Add(evt.Id, "Intro {Value:diff()}");

var root = Path.Combine(Path.GetTempPath(), "sts2-legacy-smoke-" + Guid.NewGuid().ToString("N"));
Godot.OS.Root = root;
try
{
    var cardDraft = LegacyPatchPolicy.Draft(null, "card", card.Id, 2, new Dictionary<string, decimal> { ["Value"] = 9 });
    LegacyPatchPolicy.Plan(cardDraft, Patches.EditableFields("card", card));
    var preview = Patches.Preview(card, Patches.RawDescOf(card), new Dictionary<string, decimal> { ["Value"] = 9 });
    Assert(preview == "Count 9" && card.CanonicalEnergyCost == 1 && card.Var("Value").BaseValue == 5 && card.Signals == 0,
        "draft previews stock description without mutating model");
    var pf = Patches.Load();
    LegacyPatchPolicy.Replace(pf, "card", card.Id, cardDraft);
    Patches.Save(pf);
    Assert(card.CanonicalEnergyCost == 1 && card.Var("Value").BaseValue == 5 && card.Signals == 0 &&
        LocManager.Instance.Table.Read(card.Id) == "Count {Value:diff()}", "save does not mutate");

    Assert(Journal.SyncFromPatches() == 1 && Journal.Load().missingCards.Single().cost == 2 &&
        Journal.Load().cardRecordKind == "historical-patch-snapshots" && card.CanonicalEnergyCost == 1,
        "Journal reflects validated saved cost (not the live cost) and labels historical snapshots");
    Assert(Patches.Apply(Patches.Load()) == 1 && card.CanonicalEnergyCost == 2 && card.Signals == 1 &&
        card.Var("Value").BaseValue == 9, "startup applies real adapter card cost and existing variable");

    var existing = Patches.Load().cards.Single();
    var retained = LegacyPatchPolicy.Draft(existing, "card", "card.fixture", null,
        new Dictionary<string, decimal> { ["value"] = 10 });
    Assert(retained.id == card.Id && retained.cost == existing.cost && retained.vars.Count == 1 && existing.vars["Value"] == 9,
        "partial edit preserves existing ID and other fields");
    pf = Patches.Load();
    LegacyPatchPolicy.ArchiveAndReplace(pf, "card", card.Id, [existing], null);
    Patches.Save(pf);
    Assert(Patches.Load().cards.Count == 0 && Patches.Apply(Patches.Load()) == 0 && card.CanonicalEnergyCost == 2 &&
        Patches.Load().archivedPatches.Single().id == card.Id && File.Exists(Patches.PatchPath + ".bak"),
        "archive preserves original record and backup, does not pretend to revert live game");
    Assert(Journal.SyncFromPatches() == 0 && Journal.Load().missingCards.Single().id == card.Id &&
        Journal.Load().missingCards.Single().cost == 2, "removing a patch preserves the earlier Journal snapshot");

    Assert(Patches.Collect("character").Single().Id == character.Id &&
        Patches.EditableFields("character", character).Vars.Count == 0, "character is listed, read only");
    Assert(Patches.Apply(Records(Variable("relic", relic.Id, 7))) == 1 && relic.Var("Value").BaseValue == 7,
        "relic stable existing value is writable");
    Assert(Patches.Apply(Records(Variable("potion", potion.Id, 8), Variable("potion", transientPotion.Id, 17))) == 1 &&
        potion.Var("Value").BaseValue == 8 && transientPotion.Var("Value").BaseValue == 5,
        "potion allows stable exposed value and refuses transient value");
    Assert(Patches.Apply(Records(Variable("event", evt.Id, 6), Variable("event", transientEvent.Id, 17))) == 1 &&
        evt.Var("Value").BaseValue == 6 && transientEvent.Var("Value").BaseValue == 5,
        "event allows stable exposed value and refuses transient value");
    var shared = Patches.KnownSharedDescriptionModels(Patches.Collect("event").Single(e => e.Id == evt.Id));
    Assert(shared.SequenceEqual([transientEvent.Id]), "known matching localization table and key is reported");
    var legacyDescription = new CardPatch { kind = "event", id = evt.Id, description = "Unsafe {Missing:bad()}" };
    var cardDescription = new CardPatch { id = card.Id, description = "Plain text" };
    Assert(Patches.Apply(Records(legacyDescription, cardDescription)) == 0 &&
        Patches.RawDescOf(evt) == "Intro {Value:diff()}" && Patches.RawDescOf(transientEvent) == "Intro {Value:diff()}" &&
        Patches.RawDescOf(card) == "Count {Value:diff()}", "all localization writes refused, whether shared or apparently unique");

    var listedCards = Patches.Collect("card");
    Assert(listedCards.Any(e => e.Id == other.Id && !e.IsOriginal) &&
        listedCards.Single(e => e.Id == ambiguousOriginal.Id).ConflictingId &&
        Patches.Apply(Records(Variable("card", other.Id, 77), Variable("card", ambiguousOriginal.Id, 77))) == 0 &&
        other.Var("Value").BaseValue == 5 && ambiguousOriginal.Var("Value").BaseValue == 5,
        "third-party entry and ambiguous ID are visible but will not be patched");

    pf = Records(new CardPatch { id = card.Id, cost = 8, vars = new() { ["Missing"] = 1 } },
        new() { kind = "event", id = evt.Id, cost = 2 }, Variable("potion", potion.Id, double.MaxValue),
        Variable("relic", relic.Id, double.Epsilon));
    Assert(Patches.Apply(pf) == 0 && card.CanonicalEnergyCost == 2 && potion.Var("Value").BaseValue == 8 &&
        relic.Var("Value").BaseValue == 7, "unsupported fields, overflow, or underflow reject entire entries");

    var oldMixedJson = """
      {"format":"sts2em-patches/1","futureRoot":{"keep":1},"cards":[
        {"kind":"event","id":"EVENT.FIXTURE","vars":{"Value":90,"OldVar":3},"description":"旧原文","options":["unknown"]},
        {"kind":"card","id":"ThirdParty.CustomCard","vars":{"Value":8}}
      ]}
      """;
    File.WriteAllText(Patches.PatchPath, oldMixedJson);
    var before = Patches.Load();
    var picked = before.cards[0];
    var d = LegacyPatchPolicy.Diagnose(picked, Patches.EditableFields("event", evt));
    Assert(d.Kept.Count == 1 && d.Issues.Count == 3 && d.Recoverable.vars["Value"] == 90 &&
        Patches.Apply(before) == 0 && evt.Var("Value").BaseValue == 6 && File.ReadAllText(Patches.PatchPath) == oldMixedJson,
        "mixed legacy event offers exact recoverable field but never auto-migrates or partially applies");
    var latest = Patches.Load();
    latest.cards[0].vars["Value"] = 91;
    bool staleRejected = false;
    try { LegacyPatchPolicy.ArchiveAndReplace(latest, "event", evt.Id, [picked], d.Recoverable); }
    catch (InvalidDataException) { staleRejected = true; }
    Assert(staleRejected && latest.archivedPatches.Count == 0, "migration refuses records changed since user reviewed them");
    latest = Patches.Load();
    LegacyPatchPolicy.ArchiveAndReplace(latest, "event", evt.Id, [picked], d.Recoverable);
    Patches.Save(latest);
    latest = Patches.Load();
    Assert(latest.extra!["futureRoot"].GetProperty("keep").GetInt32() == 1 &&
        latest.archivedPatches.Single().description == "旧原文" && latest.archivedPatches.Single().unsupported!.ContainsKey("options") &&
        latest.archivedPatches.Single().vars["OldVar"] == 3 && latest.cards.Any(x => x.id == other.Id) &&
        File.ReadAllText(Patches.PatchPath + ".bak") == oldMixedJson &&
        Patches.Apply(latest) == 1 && evt.Var("Value").BaseValue == 90,
        "explicit migration archives full old record, preserves root extensions and untouched third-party patches, then applies recovered value");

    pf = Records(Variable("card", card.Id, 100), Variable("card", card.Id.ToLowerInvariant(), 200),
        Variable("card", other.Id, 75), Variable("card", ambiguousOriginal.Id, 80), Variable("card", card.Title, 80),
        new() { kind = "card", id = "NO.CARD", cost = 90 });
    Patches.Save(pf);
    Assert(Patches.Apply(pf) == 0 && Journal.SyncFromPatches() == 0 && Journal.Load().missingCards.Count == 1 &&
        Journal.Load().missingCards.Single().vars["Value"] == 9 && card.Var("Value").BaseValue == 9,
        "Journal and replay share duplicate, third-party, ambiguous and exact-ID rejection");
    Patches.Save(Records(new CardPatch { id = card.Id, description = "legacy", vars = new() { ["Value"] = 13 } }));
    Assert(Journal.SyncFromPatches() == 0 && Journal.Load().missingCards.Single().vars["Value"] == 9,
        "Journal does not refresh a prior snapshot from an unsupported mixed record");

    pf = Records(new CardPatch { kind = null, id = card.Id, cost = -1 });
    Assert(Patches.Apply(pf) == 0 && card.CanonicalEnergyCost == 2, "negative ordinary card cost rejected");
    var fail = new CardModel { Id = "CARD.FAIL", FailWhenCostChanges = true };
    ModelDb.AllCards.Add(fail);
    pf = Records(new CardPatch { id = fail.Id, cost = 2 }, Variable("potion", potion.Id, 12));
    Assert(Patches.Apply(pf) == 1 && fail.CanonicalEnergyCost == 1 && potion.Var("Value").BaseValue == 12,
        "mutating setter exception rolls back and unrelated records continue");
}
finally
{
    if (Directory.Exists(root)) Directory.Delete(root, true);
}
