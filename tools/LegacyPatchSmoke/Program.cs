using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Unlocks;
using STS2EditorMobile;

static void Assert(bool yes, string label)
{
    if (!yes) throw new Exception(label);
    Console.WriteLine("PASS " + label);
}
static CardPatch Variable(string kind, string id, double value, string name = "Value") => new() { id = id, kind = kind, vars = new() { [name] = value } };
static PatchFile Records(params CardPatch[] patches) => new() { cards = [..patches] };

var card = new CardModel { Id = "CARD.FIXTURE", Title = "Fixture card" };
var ambiguousOriginal = new CardModel { Id = "CARD.AMBIGUOUS" };
var relic = new RelicModel { Id = "RELIC.FIXTURE" };
var potion = new DexterityPotion { Id = "POTION.DEXTERITY_POTION" };
var strength = new StrengthPotion { Id = "POTION.STRENGTH_POTION" };
var transientPotion = new TransientPotion { Id = "POTION.TRANSIENT" };
var evt = new BrainLeech { Id = "EVENT.BRAIN_LEECH" };
var transientEvent = new TransientEvent { Id = "EVENT.TRANSIENT", SharedDescriptionKey = evt.Id };
var character = new CharacterModel { Id = "CHARACTER.FIXTURE" };
var ironclad = new Ironclad { Id = "CHARACTER.IRONCLAD" };
var otherModule = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Fixture.ThirdParty"), AssemblyBuilderAccess.Run)
    .DefineDynamicModule("Fixture");
var otherType = otherModule.DefineType("ThirdPartyCard", TypeAttributes.Public, typeof(CardModel)).CreateType()!;
var other = (CardModel)Activator.CreateInstance(otherType)!;
var duplicate = (CardModel)Activator.CreateInstance(otherType)!;
typeof(CardModel).GetProperty("Id")!.SetValue(other, "ThirdParty.CustomCard");
typeof(CardModel).GetProperty("Id")!.SetValue(duplicate, ambiguousOriginal.Id);
ModelDb.AllCards.AddRange([duplicate, other, card, ambiguousOriginal]);
ModelDb.AllRelics.Add(relic);
ModelDb.AllPotions.AddRange([potion, strength, transientPotion]);
ModelDb.AllEvents.AddRange([evt, transientEvent]);
ModelDb.AllCharacters.AddRange([character, ironclad]);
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

    Assert(Patches.Collect("character").Count == 2 &&
        Patches.EditableFields("character", character).Vars.Count == 0, "non-whitelisted character is listed, read only");
    var build = ReleaseInfoManager.Instance!.ReleaseInfo;
    var originalVersion = build.Version;
    build.Version = "0.115.0";
    Assert(!StockIroncladStart.EnsureInstalled() && Patches.EditableFields("potion", potion).Vars.Count == 0 &&
        Patches.EditableFields("event", evt).Vars.Count == 0, "unverified game release fails closed");
    build.Version = null;
    Assert(!StockIroncladStart.EnsureInstalled(), "unknown release fails closed");
    build.Version = originalVersion;

    HarmonyLib.Harmony.FailInstallingFactory = true;
    Assert(!StockIroncladStart.EnsureInstalled() && Patches.EditableFields("character", ironclad).Vars.Count == 0 &&
        Player.CreateForNewRun(ironclad, new(), 1) == new Player(80, 80, 99), "partial Harmony setup is rolled back and remains inert");
    HarmonyLib.Harmony.FailInstallingFactory = false;
    Assert(StockIroncladStart.EnsureInstalled() && Patches.EditableFields("character", ironclad).Vars.Count == 2,
        "exact Ironclad starting-stat scope installed in dispatcher fixture");
    var ironPatch = LegacyPatchPolicy.Draft(null, "character", ironclad.Id, null, new Dictionary<string, decimal>
    {
        [StockPatchCapabilities.StartingHp] = 92, [StockPatchCapabilities.StartingGold] = 0
    });
    LegacyPatchPolicy.Plan(ironPatch, Patches.EditableFields("character", ironclad));
    var ironFile = Records(ironPatch);
    Patches.Save(ironFile);
    Assert(Player.CreateForNewRun(ironclad, new(), 1) == new Player(80, 80, 99), "saving an Ironclad patch does not change current process");
    Assert(Patches.Apply(Patches.Load()) == 1 && Player.CreateForNewRun(ironclad, new(), 1) == new Player(92, 92, 0) &&
        ironclad.StartingHp == 80 && ironclad.StartingGold == 99, "Ironclad overrides are scoped to fresh-run stat reads");
    Assert(Player.CreateForNewRun(character, new(), 1) == new Player(75, 75, 99) &&
        Player.CreateForNewRun(new Ironclad { Id = "CHARACTER.FAKE" }, new(), 1) == new Player(80, 80, 99),
        "another role or noncanonical ID cannot read overrides");
    bool threw = false;
    try { Player.CreateForNewRun(ironclad, new(), ulong.MaxValue); }
    catch (InvalidOperationException) { threw = true; }
    Assert(threw && ironclad.StartingHp == 80, "factory finalizer clears thread-local scope on errors");

    var badIron = new CardPatch { kind = "character", id = ironclad.Id, vars = new()
        { [StockPatchCapabilities.StartingHp] = 0, [StockPatchCapabilities.StartingGold] = 123 } };
    Assert(Patches.Apply(Records(badIron)) == 0 && Player.CreateForNewRun(ironclad, new(), 1) == new Player(80, 80, 99),
        "out of range Ironclad HP rejects the whole record, including a valid gold field");
    Assert(Patches.Apply(Records(Variable("character", ironclad.Id, 10000, StockPatchCapabilities.StartingGold))) == 0 &&
        Patches.Apply(Records(Variable("character", ironclad.Id, 2.5, StockPatchCapabilities.StartingHp))) == 0,
        "Ironclad gold upper bound and fractional HP rejected");
    Assert(Patches.Apply(Records(Variable("character", ironclad.Id, 999, StockPatchCapabilities.StartingHp))) == 1 &&
        Player.CreateForNewRun(ironclad, new(), 1) == new Player(999, 999, 99), "partial valid Ironclad patch leaves unconfigured gold stock");
    LegacyPatchPolicy.ArchiveAndReplace(ironFile, "character", ironclad.Id, [ironPatch], null);
    Patches.Save(ironFile);
    Assert(Player.CreateForNewRun(ironclad, new(), 1).MaxHp == 999 && Patches.Apply(Patches.Load()) == 0 &&
        Player.CreateForNewRun(ironclad, new(), 1) == new Player(80, 80, 99), "Ironclad archive restores stock values only on next replay");

    Assert(Patches.Apply(Records(Variable("relic", relic.Id, 7))) == 1 && relic.Var("Value").BaseValue == 7,
        "relic stable existing value is writable");
    Assert(Patches.Apply(Records(Variable("potion", potion.Id, 8, "DexterityPower"), Variable("potion", strength.Id, 6, "StrengthPower"))) == 2 &&
        potion.Var("DexterityPower").BaseValue == 8 && strength.Var("StrengthPower").BaseValue == 6,
        "native potion whitelist: only DexterityPotion.DexterityPower and StrengthPotion.StrengthPower");
    Assert(Patches.Apply(Records(Variable("potion", potion.Id, 3), Variable("potion", transientPotion.Id, 17),
        Variable("potion", strength.Id, 100, "StrengthPower"))) == 0 && potion.Var("Value").BaseValue == 5 && strength.Var("StrengthPower").BaseValue == 6,
        "native potion whitelist denies extra, unrelated, and out-of-range fields");
    var drifting = new DexterityPotion { Id = potion.Id, Transient = true };
    ModelDb.AllPotions.Remove(potion);
    ModelDb.AllPotions.Add(drifting);
    Assert(Patches.Apply(Records(Variable("potion", drifting.Id, 4, "DexterityPower"))) == 0,
        "native potion whitelist also denies transient values of the exact type");
    ModelDb.AllPotions.Remove(drifting);
    ModelDb.AllPotions.Add(potion);

    var brainPatch = new CardPatch { kind = "event", id = evt.Id, vars = new() { ["RipHpLoss"] = 6, ["FromCardChoiceCount"] = 3 } };
    Assert(Patches.Apply(Records(brainPatch)) == 1 && evt.Var("RipHpLoss").BaseValue == 6 && evt.Var("FromCardChoiceCount").BaseValue == 3,
        "native event whitelist: BrainLeech RipHpLoss and FromCardChoiceCount");
    Assert(Patches.Apply(Records(Variable("event", evt.Id, 6, "FromCardChoiceCount"), Variable("event", transientEvent.Id, 17))) == 0 &&
        evt.Var("FromCardChoiceCount").BaseValue == 3 && transientEvent.Var("Value").BaseValue == 5,
        "native event whitelist denies unrelated models and out-of-range choices");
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
        new() { kind = "event", id = evt.Id, cost = 2 }, Variable("potion", potion.Id, double.MaxValue, "DexterityPower"),
        Variable("relic", relic.Id, double.Epsilon));
    Assert(Patches.Apply(pf) == 0 && card.CanonicalEnergyCost == 2 && potion.Var("DexterityPower").BaseValue == 8 &&
        relic.Var("Value").BaseValue == 7, "unsupported fields, overflow, or underflow reject entire entries");

    var oldMixedJson = """
      {"format":"sts2em-patches/1","futureRoot":{"keep":1},"cards":[
        {"kind":"event","id":"EVENT.BRAIN_LEECH","vars":{"RipHpLoss":90,"OldVar":3},"description":"旧原文","options":["unknown"]},
        {"kind":"card","id":"ThirdParty.CustomCard","vars":{"Value":8}}
      ]}
      """;
    File.WriteAllText(Patches.PatchPath, oldMixedJson);
    var before = Patches.Load();
    var picked = before.cards[0];
    var d = LegacyPatchPolicy.Diagnose(picked, Patches.EditableFields("event", evt));
    Assert(d.Kept.Count == 1 && d.Issues.Count == 3 && d.Recoverable.vars["RipHpLoss"] == 90 &&
        Patches.Apply(before) == 0 && evt.Var("RipHpLoss").BaseValue == 6 && File.ReadAllText(Patches.PatchPath) == oldMixedJson,
        "mixed legacy event offers exact recoverable field but never auto-migrates or partially applies");
    var latest = Patches.Load();
    latest.cards[0].vars["RipHpLoss"] = 91;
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
        Patches.Apply(latest) == 1 && evt.Var("RipHpLoss").BaseValue == 90,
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
    pf = Records(new CardPatch { id = fail.Id, cost = 2 }, Variable("potion", potion.Id, 12, "DexterityPower"));
    Assert(Patches.Apply(pf) == 1 && fail.CanonicalEnergyCost == 1 && potion.Var("DexterityPower").BaseValue == 12,
        "mutating setter exception rolls back and unrelated records continue");
}
finally
{
    if (Directory.Exists(root)) Directory.Delete(root, true);
}
