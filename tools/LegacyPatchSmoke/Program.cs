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
var card = new CardModel { Id = "CARD.FIXTURE", Title = "Fixture card" };
var relic = new RelicModel { Id = "RELIC.FIXTURE" };
var potion = new PotionModel { Id = "POTION.FIXTURE" };
var evt = new EventModel { Id = "EVENT.FIXTURE" };
var transient = new TransientEvent { Id = "EVENT.TRANSIENT" };
var character = new CharacterModel { Id = "CHARACTER.FIXTURE" };
var otherModule = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Fixture.ThirdParty"), AssemblyBuilderAccess.Run)
    .DefineDynamicModule("Fixture");
var otherType = otherModule.DefineType("ThirdPartyCard", TypeAttributes.Public, typeof(CardModel)).CreateType()!;
var other = (CardModel)Activator.CreateInstance(otherType)!;
var duplicate = (CardModel)Activator.CreateInstance(otherType)!;
typeof(CardModel).GetProperty("Id")!.SetValue(other, "ThirdParty.CustomCard");
typeof(CardModel).GetProperty("Id")!.SetValue(duplicate, card.Id);
ModelDb.AllCards.AddRange([duplicate, other, card]);
ModelDb.AllRelics.Add(relic);
ModelDb.AllPotions.Add(potion);
ModelDb.AllEvents.AddRange([evt, transient]);
ModelDb.AllCharacters.Add(character);
LocManager.Instance.Table.Add(card.Id, "Count {Value:diff()}");
LocManager.Instance.Table.Add(evt.Id, "Intro {Value:diff()}");

var root = Path.Combine(Path.GetTempPath(), "sts2-legacy-smoke-" + Guid.NewGuid().ToString("N"));
Godot.OS.Root = root;
try
{
    var cardDraft = LegacyPatchPolicy.Draft(null, "card", card.Id, 2, new Dictionary<string, decimal> { ["Value"] = 9 },
        "New count {Value:diff()}");
    LegacyPatchPolicy.Plan(cardDraft, Patches.EditableFields("card", card));
    var preview = Patches.Preview(card, cardDraft.description, new Dictionary<string, decimal> { ["Value"] = 9 });
    Assert(preview == "New count 9" && card.CanonicalEnergyCost == 1 && card.Var("Value").BaseValue == 5 &&
        LocManager.Instance.Table.Read(card.Id) == "Count {Value:diff()}" && card.Signals == 0, "draft/preview does not mutate");
    var pf = Patches.Load();
    LegacyPatchPolicy.Replace(pf, "card", card.Id, cardDraft);
    Patches.Save(pf);
    Assert(card.CanonicalEnergyCost == 1 && card.Var("Value").BaseValue == 5 && card.Signals == 0 &&
        LocManager.Instance.Table.Read(card.Id) == "Count {Value:diff()}", "save does not mutate");
    Assert(Patches.Apply(Patches.Load()) == 1 && card.CanonicalEnergyCost == 2 && card.Signals == 1 &&
        card.Var("Value").BaseValue == 9 && LocManager.Instance.Table.Read(card.Id) == cardDraft.description,
        "startup applies real adapter card cost, existing variable and translation key");

    var existing = Patches.Load().cards.Single();
    var retained = LegacyPatchPolicy.Draft(existing, "card", "card.fixture", null,
        new Dictionary<string, decimal> { ["value"] = 10 }, null);
    Assert(retained.id == card.Id && retained.description == existing.description && retained.cost == existing.cost &&
        retained.vars.Count == 1 && existing.vars["Value"] == 9, "partial edit preserves ID and other fields");
    pf = Patches.Load();
    LegacyPatchPolicy.Replace(pf, "card", card.Id, null);
    Patches.Save(pf);
    Assert(Patches.Load().cards.Count == 0 && Patches.Apply(Patches.Load()) == 0 && card.CanonicalEnergyCost == 2 &&
        File.Exists(Patches.PatchPath + ".bak"), "remove persists, preserves backup and does not pretend to revert live game");

    static CardPatch Variable(string kind, string id, double value) => new() { id = id, kind = kind, vars = new() { ["Value"] = value } };
    pf.cards.AddRange([
        Variable("relic", relic.Id, 7), Variable("potion", potion.Id, 8),
        new CardPatch { kind = "event", id = evt.Id, description = "Updated intro", vars = new() { ["Value"] = 6 } },
        Variable("event", transient.Id, 8), Variable("character", character.Id, 8),
        Variable("card", card.Title, 13), Variable("invented", card.Id, 19)
    ]);
    pf.cards.Add(Variable("card", other.Id, 77));
    var listedCards = Patches.Collect("card");
    Assert(listedCards.Any(e => e.Id == other.Id && !e.IsOriginal) &&
        listedCards.Single(e => e.Id == card.Id).Model == card && other.Var("Value").BaseValue == 5,
        "third-party entry is visible read only; exact ID collision prefers the game model");
    Assert(Patches.Collect("character").Single().Id == character.Id &&
        Patches.EditableFields("character", character).Vars.Count == 0, "character is listed, read only");
    Assert(Patches.Apply(pf) == 3 && relic.Var("Value").BaseValue == 7 && potion.Var("Value").BaseValue == 8 &&
        evt.Var("Value").BaseValue == 6 && LocManager.Instance.Table.Read(evt.Id) == "Updated intro" &&
        transient.Var("Value").BaseValue == 5 && character.Var("Value").BaseValue == 5 && card.Var("Value").BaseValue == 9 && other.Var("Value").BaseValue == 5,
        "stable relic/potion/event fields only; refuse transient event vars, characters and non-ID matches");

    pf.cards = [
        new() { kind = "card", id = card.Id, cost = 8, vars = new() { ["Missing"] = 1 } },
        new() { kind = "event", id = evt.Id, cost = 2, description = "must not apply" },
        Variable("potion", potion.Id, double.MaxValue),
        new() { kind = "relic", id = relic.Id, description = "no existing translation key", vars = new() { ["Value"] = 75 } }
    ];
    Assert(Patches.Apply(pf) == 0 && card.CanonicalEnergyCost == 2 && potion.Var("Value").BaseValue == 8 &&
        LocManager.Instance.Table.Read(evt.Id) == "Updated intro" && relic.Var("Value").BaseValue == 7,
        "unsupported fields or overflow reject full entry before any write");
    pf.cards = [Variable("relic", relic.Id, 100), Variable("relic", relic.Id.ToLowerInvariant(), 200)];
    Assert(Patches.Apply(pf) == 0 && relic.Var("Value").BaseValue == 7, "duplicate ID is never silently ordered");
    pf.cards = [new() { kind = null, id = card.Id, cost = -1 }];
    Assert(Patches.Apply(pf) == 0 && card.CanonicalEnergyCost == 2, "negative ordinary card cost rejected");

    var extra = JsonSerializer.Deserialize<CardPatch>("""{"kind":"event","id":"EVENT.FIXTURE","vars":{"Value":90},"options":["unsupported"]}""")!;
    pf.cards = [extra, Variable("potion", potion.Id, 18)];
    Patches.Save(pf);
    var withExtra = Patches.Load();
    Assert(withExtra.cards[0].unsupported!.ContainsKey("options") && Patches.Apply(withExtra) == 1 &&
        potion.Var("Value").BaseValue == 18 && evt.Var("Value").BaseValue == 6,
        "unknown authored fields preserved on disk, entire entry refused, independent entry committed");

    var fail = new CardModel { Id = "CARD.FAIL", FailWhenCostChanges = true };
    ModelDb.AllCards.Add(fail);
    pf.cards = [new() { id = fail.Id, cost = 2 }, Variable("potion", potion.Id, 12)];
    Assert(Patches.Apply(pf) == 1 && fail.CanonicalEnergyCost == 1 && potion.Var("Value").BaseValue == 12,
        "mutating setter exception rolls back and unrelated records continue");
}
finally
{
    if (Directory.Exists(root)) Directory.Delete(root, true);
}
