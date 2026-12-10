using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace STS2EditorMobile.Content;

// Pure data contract: deliberately independent of Godot and game assemblies.
public sealed class ContentPackage
{
    public int SchemaVersion { get; set; } = 1;
    public string PackageId { get; set; } = "";
    public string Name { get; set; } = "";
    public List<CardDefinition> Cards { get; set; } = new();
    public List<RelicDefinition> Relics { get; set; } = new();
    public List<EventDefinition> Events { get; set; } = new();
    public List<CharacterDefinition> Characters { get; set; } = new();
    public static readonly string[] BuiltInCharacters = { "Ironclad", "Silent", "Regent", "Necrobinder", "Defect" };

    // Preserve a missing SchemaVersion as v1. Migration never changes legacy card identities.
    public void UpgradeToCurrent()
    {
        Validate();
        SchemaVersion = 3;
    }

    public void Validate()
    {
        if (SchemaVersion is not (1 or 2 or 3)) throw new ArgumentException("Unsupported content schema.");
        RequireId(PackageId);
        if (string.IsNullOrWhiteSpace(Name)) throw new ArgumentException("Package name is required.");
        if (Cards == null || Relics == null || Events == null || Characters == null)
            throw new ArgumentException("Content collections cannot be null.");
        if (SchemaVersion == 1 && (Cards.Count < 1 || Relics.Count != 0 || Events.Count != 0))
            throw new ArgumentException("Schema 1 supports nonempty card-only packages. Migrate before adding content.");
        if (SchemaVersion < 3 && (Characters.Count != 0 || Cards.Any(c => c?.CharacterId != null))) throw new ArgumentException("Custom characters require schema 3.");
        if (Characters.Count > 16) throw new ArgumentException("Maximum 16 characters per package.");
        if (Cards.Count > 256 || Relics.Count > 256 || Events.Count > 128 ||
            Cards.Count + Relics.Count + Events.Count + Characters.Count == 0)
            throw new ArgumentException("A package needs content (max 256 cards, 256 relics, 128 events).");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var card in Cards)
        {
            if (card == null) throw new ArgumentException("Null card.");
            RequireId(card.CardId);
            if (!ids.Add(card.CardId)) throw new ArgumentException("Duplicate card ID: " + card.CardId);
            if (string.IsNullOrWhiteSpace(card.Title)) throw new ArgumentException("Card title is required.");
            if (card.Cost < 0 || card.Cost > 9) throw new ArgumentException("Cost must be 0–9.");
            if (card.CharacterId != null) { RequireId(card.CharacterId); if (!Characters.Any(c => c != null && c.CharacterId == card.CharacterId)) throw new ArgumentException("Unknown card character: " + card.CharacterId); }
            if (card.CharacterId == null && !new[] { "IroncladCardPool", "SilentCardPool", "RegentCardPool", "NecrobinderCardPool", "DefectCardPool", "ColorlessCardPool" }.Contains(card.Pool)) throw new ArgumentException("Unsupported card pool.");
            if (card.UpgradedCost is < 0 or > 9) throw new ArgumentException("Upgrade cost must be 0–9.");
            if (!new[] { "Auto", "Attack", "Skill" }.Contains(card.Type)) throw new ArgumentException("Unsupported card type.");
            if (!new[] { "Common", "Uncommon", "Rare" }.Contains(card.Rarity)) throw new ArgumentException("Unsupported rarity.");
            if (card.Keywords == null || card.Keywords.Distinct().Count() != card.Keywords.Count ||
                card.Keywords.Any(k => !new[] { "Exhaust", "Ethereal", "Innate", "Retain" }.Contains(k)))
                throw new ArgumentException("Invalid or duplicate keywords.");
            if (card.Effects == null || card.Effects.Count < 1 || card.Effects.Count > 32)
                throw new ArgumentException("A card must contain 1–32 effects.");
            foreach (var effect in card.Effects)
            {
                if (effect == null || !new[] { "damage", "block", "draw", "energy", "strength", "weak", "vulnerable" }.Contains(effect.Kind))
                    throw new ArgumentException("Unsupported effect.");
                if (effect.Amount < 0 || effect.Amount > 999 || effect.UpgradedAmount < 0 || effect.UpgradedAmount > 999)
                    throw new ArgumentException("Effect amounts must be 0–999.");
            }
        }
        ValidateAdditionalContent();
        ValidateCharacters();
    }

    private void ValidateCharacters()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in Characters)
        {
            if (c == null) throw new ArgumentException("Null character.");
            RequireId(c.CharacterId);
            if (!ids.Add(c.CharacterId)) throw new ArgumentException("Duplicate character ID: " + c.CharacterId);
            if (string.IsNullOrWhiteSpace(c.Title) || !BuiltInCharacters.Contains(c.BaseCharacter)) throw new ArgumentException("Character title and valid base required.");
            if (c.StartingHp is < 1 or > 999 || c.StartingGold is < 0 or > 9999) throw new ArgumentException("Invalid starting HP/gold.");
            if (c.StartingDeck == null || c.StartingRelics == null || c.StartingDeck.Count > 64 || c.StartingRelics.Count > 16) throw new ArgumentException("Invalid starting content limits.");
            if (c.StartingDeck.Sum(x => x?.Count ?? 0) > 100) throw new ArgumentException("Maximum 100 starting cards.");
            foreach (var entry in c.StartingDeck)
                if (entry == null || entry.Count is < 1 or > 20 || !Cards.Any(x => x.CardId == entry.CardId)) throw new ArgumentException("Starting deck must reference existing package cards, count 1–20.");
            if (!c.UseBaseStartingRelics && c.StartingRelics.Count == 0) throw new ArgumentException("Character selection requires at least one starting relic.");
            if (!c.UseBaseStartingDeck && c.StartingDeck.Count == 0) throw new ArgumentException("Starting deck cannot be empty.");
            if (c.StartingDeck.Select(x => x.CardId).Distinct().Count() != c.StartingDeck.Count || c.StartingRelics.Distinct().Count() != c.StartingRelics.Count) throw new ArgumentException("Duplicate starting content; use card count.");
            if (c.StartingRelics.Any(id => !Relics.Any(r => r.RelicId == id))) throw new ArgumentException("Unknown starting relic.");
        }
    }

    private void ValidateAdditionalContent()
    {
        var relicIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var relic in Relics)
        {
            if (relic == null) throw new ArgumentException("Null relic.");
            RequireId(relic.RelicId);
            if (!relicIds.Add(relic.RelicId)) throw new ArgumentException("Duplicate relic ID: " + relic.RelicId);
            if (string.IsNullOrWhiteSpace(relic.Title)) throw new ArgumentException("Relic title required.");
            if (!new[] { "Common", "Uncommon", "Rare" }.Contains(relic.Rarity))
                throw new ArgumentException("Unsupported relic rarity.");
            // Start with a shared pool; character pools require explicit engine adapters.
            if (relic.Pool != "SharedRelicPool") throw new ArgumentException("Unsupported relic pool.");
            if (relic.Rules == null || relic.Rules.Count is < 1 or > 16)
                throw new ArgumentException("A relic needs 1–16 rules.");
            foreach (var rule in relic.Rules)
            {
                if (rule == null || !new[] { "obtained", "combat_start", "turn_start", "victory" }.Contains(rule.Trigger))
                    throw new ArgumentException("Unsupported relic trigger.");
                if (rule.HealthPercentAtMost is < 1 or > 100)
                    throw new ArgumentException("Health threshold must be 1–100 or absent.");
                if (rule.OncePerCombat && rule.Trigger is not ("combat_start" or "turn_start"))
                    throw new ArgumentException("Per-combat limits require a combat trigger.");
                bool combat = rule.Trigger is "combat_start" or "turn_start";
                ValidateActions(rule.Effects, combat ? new[] { "block", "draw", "energy", "strength" } : new[] { "heal", "gold" }, false);
            }
        }
        var eventIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ev in Events)
        {
            if (ev == null) throw new ArgumentException("Null event.");
            RequireId(ev.EventId);
            if (!eventIds.Add(ev.EventId)) throw new ArgumentException("Duplicate event ID: " + ev.EventId);
            if (string.IsNullOrWhiteSpace(ev.Title)) throw new ArgumentException("Event title required.");
            if (ev.Acts == null || ev.Acts.Count is < 1 or > 3 || ev.Acts.Distinct().Count() != ev.Acts.Count || ev.Acts.Any(a => a is < 1 or > 3))
                throw new ArgumentException("Event acts must be unique values 1–3.");
            if (ev.Pages == null || ev.Pages.Count is < 1 or > 32) throw new ArgumentException("An event needs 1–32 pages.");
            var pages = new Dictionary<string, EventPageDefinition>(StringComparer.Ordinal);
            foreach (var page in ev.Pages)
            {
                if (page == null) throw new ArgumentException("Null event page.");
                RequireId(page.PageId);
                if (!pages.TryAdd(page.PageId, page)) throw new ArgumentException("Duplicate page ID: " + page.PageId);
                if (string.IsNullOrWhiteSpace(page.Text)) throw new ArgumentException("Page text required.");
                if (page.Options == null || (page.IsEnd ? page.Options.Count != 0 : page.Options.Count is < 1 or > 6))
                    throw new ArgumentException("End pages have no options; other pages need 1–6 options.");
                var optionIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var option in page.Options)
                {
                    if (option == null) throw new ArgumentException("Null event option.");
                    RequireId(option.OptionId);
                    if (!optionIds.Add(option.OptionId) || string.IsNullOrWhiteSpace(option.Title))
                        throw new ArgumentException("Option IDs must be unique and titles nonempty.");
                    if (option.RequiredGold is < 0 or > 9999) throw new ArgumentException("Required gold must be 0–9999.");
                    if (option.EndEvent == !string.IsNullOrEmpty(option.NextPageId))
                        throw new ArgumentException("Choose exactly one: next page or end event.");
                    ValidateActions(option.Effects, new[] { "gold", "pay_gold", "heal", "lose_hp", "grant_card", "grant_relic" }, true);
                    int payment = option.Effects.Where(a => a.Kind == "pay_gold").Sum(a => a.Amount);
                    if (option.RequiredGold < payment) throw new ArgumentException("Gold condition must cover the full payment.");
                    // Up-front costs only: no reward can be executed before a failing payment.
                    bool rewardSeen = false;
                    foreach (var action in option.Effects)
                    {
                        bool cost = action.Kind is "pay_gold" or "lose_hp";
                        if (cost && rewardSeen) throw new ArgumentException("Put all costs before rewards.");
                        if (!cost) rewardSeen = true;
                    }
                }
                if (!page.IsEnd && !page.Options.Any(o => o.RequiredGold == 0 && o.Effects.All(a => a.Kind is not ("pay_gold" or "lose_hp"))))
                    throw new ArgumentException("Each page needs a free exit or continuation.");
            }
            RequireId(ev.InitialPageId);
            if (!pages.ContainsKey(ev.InitialPageId)) throw new ArgumentException("Initial page missing.");
            foreach (var page in ev.Pages)
                foreach (var option in page.Options.Where(o => !o.EndEvent))
                    if (!pages.ContainsKey(option.NextPageId)) throw new ArgumentException("Unknown next page: " + option.NextPageId);
            var visiting = new HashSet<string>(StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            void Visit(string id)
            {
                if (visiting.Contains(id)) throw new ArgumentException("Event page cycles are not supported.");
                if (!visited.Add(id)) return;
                visiting.Add(id);
                foreach (var option in pages[id].Options.Where(o => !o.EndEvent)) Visit(option.NextPageId);
                visiting.Remove(id);
            }
            Visit(ev.InitialPageId);
            if (visited.Count != pages.Count) throw new ArgumentException("Event contains unreachable pages.");
        }
    }

    private void ValidateActions(List<ContentAction> actions, string[] allowed, bool allowEmpty)
    {
        if (actions == null || actions.Count > 32 || (!allowEmpty && actions.Count == 0))
            throw new ArgumentException("Invalid action count (max 32).");
        foreach (var action in actions)
        {
            if (action == null || !allowed.Contains(action.Kind)) throw new ArgumentException("Unsupported action in this context.");
            if (action.Amount is < 1 or > 999) throw new ArgumentException("Action amount must be 1–999.");
            if (action.Kind is "grant_card" or "grant_relic")
            {
                var reference = action.Content;
                if (reference == null || reference.PackageId != PackageId)
                    throw new ArgumentException("Only same-package references are supported.");
                RequireId(reference.ContentId);
                string expected = action.Kind == "grant_card" ? "card" : "relic";
                if (reference.Kind != expected || action.Amount != 1)
                    throw new ArgumentException("Reward type mismatch or unsupported reward count.");
                bool found = expected == "card" ? Cards.Any(c => c.CardId == reference.ContentId) : Relics.Any(r => r != null && r.RelicId == reference.ContentId);
                if (!found) throw new ArgumentException("Missing referenced content: " + reference.ContentId);
            }
            else if (action.Content != null) throw new ArgumentException("Only content rewards accept references.");
        }
    }

    public static void RequireId(string id)
    {
        // Lowercase canonical IDs; no separators that can alias or escape paths.
        if (id == null || !Regex.IsMatch(id, @"\A[a-z][a-z0-9_]{0,47}\z"))
            throw new ArgumentException("IDs must be 1–48 lowercase ASCII letters, digits or underscores, starting with a letter.");
    }

    public string CardIdentity(CardDefinition card)
    {
        RequireId(PackageId);
        RequireId(card.CardId);
        return PackageId + ":" + card.CardId;
    }
}

public sealed class CardDefinition
{
    public string CardId { get; set; } = "";
    public string Title { get; set; } = "";
    public int Cost { get; set; } = 1;
    public int? UpgradedCost { get; set; }
    public string Pool { get; set; } = "IroncladCardPool";
    public string? CharacterId { get; set; }
    public string Type { get; set; } = "Auto";
    public string Rarity { get; set; } = "Common";
    public List<string> Keywords { get; set; } = new();
    public List<EffectDefinition> Effects { get; set; } = new();
}

// References carry type information without changing legacy CardIdentity.
public sealed class ContentReference
{
    public string PackageId { get; set; } = "";
    public string Kind { get; set; } = "card";
    public string ContentId { get; set; } = "";
}

public sealed class ContentAction
{
    public string Kind { get; set; } = "gold";
    public int Amount { get; set; } = 1;
    public ContentReference? Content { get; set; }
}

public sealed class RelicDefinition
{
    public string RelicId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Flavor { get; set; } = "";
    public string Rarity { get; set; } = "Common";
    public string Pool { get; set; } = "SharedRelicPool";
    public bool AllowInShops { get; set; } = true;
    public List<RelicRuleDefinition> Rules { get; set; } = new();
}

public sealed class RelicRuleDefinition
{
    public string Trigger { get; set; } = "combat_start";
    public int? HealthPercentAtMost { get; set; }
    public bool OncePerCombat { get; set; }
    public List<ContentAction> Effects { get; set; } = new();
}

public sealed class EventDefinition
{
    public string EventId { get; set; } = "";
    public string Title { get; set; } = "";
    public List<int> Acts { get; set; } = new() { 1, 2, 3 };
    public string InitialPageId { get; set; } = "start";
    public List<EventPageDefinition> Pages { get; set; } = new();
}

public sealed class EventPageDefinition
{
    public string PageId { get; set; } = "start";
    public string Text { get; set; } = "";
    public bool IsEnd { get; set; }
    public List<EventOptionDefinition> Options { get; set; } = new();
}

public sealed class EventOptionDefinition
{
    public string OptionId { get; set; } = "leave";
    public string Title { get; set; } = "离开";
    public string Description { get; set; } = "";
    public int RequiredGold { get; set; }
    public bool EndEvent { get; set; } = true;
    public string NextPageId { get; set; } = "";
    public List<ContentAction> Effects { get; set; } = new();
}

public sealed class EffectDefinition
{
    public string Kind { get; set; } = "damage";
    public int Amount { get; set; } = 6;
    public int UpgradedAmount { get; set; } = 9;
}
public sealed class CharacterDefinition
{
    public string CharacterId { get; set; } = "";
    public string Title { get; set; } = "新角色";
    public string Description { get; set; } = "";
    public string BaseCharacter { get; set; } = "Ironclad";
    public int StartingHp { get; set; } = 80;
    public int StartingGold { get; set; } = 99;
    public bool UseBaseStartingDeck { get; set; } = true;
    public bool UseBaseStartingRelics { get; set; } = true;
    public List<StartingCardDefinition> StartingDeck { get; set; } = new();
    public List<string> StartingRelics { get; set; } = new();
}
public sealed class StartingCardDefinition
{
    public string CardId { get; set; } = "";
    public int Count { get; set; } = 1;
}
