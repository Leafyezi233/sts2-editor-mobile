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

    // Pool selection depends on authored ownership, not registration timing or the starting deck.
    public bool HasCharacterPoolCards(string characterId) =>
        Cards.Any(card => string.Equals(card.CharacterId, characterId, StringComparison.Ordinal));

    private void ValidateCharacters()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var cardIds = new HashSet<string>(Cards.Select(card => card.CardId), StringComparer.Ordinal);
        var relicIds = new HashSet<string>(Relics.Select(relic => relic.RelicId), StringComparer.Ordinal);
        for (int i = 0; i < Characters.Count; i++)
        {
            var c = Characters[i];
            if (c == null) throw new ArgumentException($"包 [{PackageId}] 的第 {i + 1} 个角色为空。");
            string characterId = c.CharacterId ?? "(null)";
            string scope = $"角色 [{PackageId}:{characterId}]";
            try { RequireId(characterId); }
            catch (ArgumentException ex) { throw new ArgumentException($"{scope}：{ex.Message}", ex); }
            if (!ids.Add(characterId)) throw new ArgumentException($"{scope}：角色 ID 重复。");
            if (string.IsNullOrWhiteSpace(c.Title)) throw new ArgumentException($"{scope}：请输入角色名称。");
            if (!BuiltInCharacters.Contains(c.BaseCharacter))
                throw new ArgumentException($"{scope}：未知的原版模板 [{c.BaseCharacter ?? "(null)"}]。");
            if (c.StartingHp is < 1 or > 999 || c.StartingGold is < 0 or > 9999)
                throw new ArgumentException($"{scope}：初始生命须为 1–999，金币须为 0–9999。");
            if (c.StartingDeck == null || c.StartingDeck.Count > 64)
                throw new ArgumentException($"{scope}：初始卡组列表不能为空值，最多 64 种本包卡牌。");
            if (c.StartingRelics == null || c.StartingRelics.Count > 16)
                throw new ArgumentException($"{scope}：初始遗物列表不能为空值，最多 16 件本包遗物。");
            if (!c.UseBaseStartingDeck && c.StartingDeck.Count == 0)
                throw new ArgumentException($"{scope}：关闭模板初始卡组后，至少选一张本包卡牌。");
            if (!c.UseBaseStartingRelics && c.StartingRelics.Count == 0)
                throw new ArgumentException($"{scope}：关闭模板初始遗物后，至少选一件本包遗物。");

            var selectedCards = new HashSet<string>(StringComparer.Ordinal);
            int cardCount = 0;
            for (int j = 0; j < c.StartingDeck.Count; j++)
            {
                var entry = c.StartingDeck[j];
                if (entry == null) throw new ArgumentException($"{scope}：初始卡组第 {j + 1} 项为空。");
                if (!cardIds.Contains(entry.CardId))
                    throw new ArgumentException($"{scope}：初始卡牌 [{entry.CardId ?? "(null)"}] 不存在于本包。");
                if (!selectedCards.Add(entry.CardId))
                    throw new ArgumentException($"{scope}：初始卡牌 [{entry.CardId}] 重复，请在同一项设置数量。");
                if (entry.Count is < 1 or > 20)
                    throw new ArgumentException($"{scope}：初始卡牌 [{entry.CardId}] 数量为 {entry.Count}，须为 1–20。");
                cardCount += entry.Count;
            }
            if (cardCount > 100) throw new ArgumentException($"{scope}：已选 {cardCount} 张本包初始卡牌，最多 100 张（不含模板）。");

            var selectedRelics = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in c.StartingRelics)
            {
                if (!relicIds.Contains(id))
                    throw new ArgumentException($"{scope}：初始遗物 [{id ?? "(null)"}] 不存在于本包。");
                if (!selectedRelics.Add(id))
                    throw new ArgumentException($"{scope}：初始遗物 [{id}] 重复，每件只能选一次。");
            }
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
        ValidateEvents();
    }

    private void ValidateEvents()
    {
        var messageJson = new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        string Value(string value) => value == null ? "（空值）" : System.Text.Json.JsonSerializer.Serialize(value, messageJson);
        static ArgumentException Error(string at, string problem) => new(at + "：" + problem);
        void Id(string at, string label, string value)
        {
            try { RequireId(value); }
            catch (ArgumentException)
            {
                throw Error(at, label + " " + Value(value) + " 无效；请用 1–48 位小写英文字母、数字或下划线，以字母开头。");
            }
        }

        var eventIds = new HashSet<string>(StringComparer.Ordinal);
        for (int e = 0; e < Events.Count; e++)
        {
            var ev = Events[e];
            if (ev == null) throw Error($"第 {e + 1} 个事件", "内容为空。");
            string whereEvent = "事件 " + Value(ev.EventId);
            Id(whereEvent, "事件 ID", ev.EventId);
            if (!eventIds.Add(ev.EventId)) throw Error(whereEvent, "事件 ID 重复。");
            if (string.IsNullOrWhiteSpace(ev.Title)) throw Error(whereEvent, "请填写事件名称。");
            if (ev.Acts == null || ev.Acts.Count is < 1 or > 3 || ev.Acts.Distinct().Count() != ev.Acts.Count || ev.Acts.Any(a => a is < 1 or > 3))
                throw Error(whereEvent, $"章节 [{(ev.Acts == null ? "空值" : string.Join(", ", ev.Acts))}] 无效；请选择不重复的 1–3 章。");
            if (ev.Pages == null || ev.Pages.Count is < 1 or > 32)
                throw Error(whereEvent, $"页面数量为 {ev.Pages?.Count.ToString() ?? "空值"}，应有 1–32 页。");

            string PageAt(string id) => whereEvent + " / 页 " + Value(id);
            string OptionAt(string page, string option) => PageAt(page) + " / 选项 " + Value(option);
            var pages = new Dictionary<string, EventPageDefinition>(StringComparer.Ordinal);
            for (int p = 0; p < ev.Pages.Count; p++)
            {
                var page = ev.Pages[p];
                if (page == null) throw Error(whereEvent + $" / 第 {p + 1} 页", "内容为空。");
                string wherePage = PageAt(page.PageId);
                Id(wherePage, "页面 ID", page.PageId);
                if (!pages.TryAdd(page.PageId, page)) throw Error(wherePage, "页面 ID 重复。");
                if (string.IsNullOrWhiteSpace(page.Text)) throw Error(wherePage, "请填写页面正文。");
                if (page.Options == null || (page.IsEnd ? page.Options.Count != 0 : page.Options.Count is < 1 or > 6))
                    throw Error(wherePage, $"选项数量为 {page.Options?.Count.ToString() ?? "空值"}；结束页不能有选项，普通页需有 1–6 个选项。");

                var optionIds = new HashSet<string>(StringComparer.Ordinal);
                for (int o = 0; o < page.Options.Count; o++)
                {
                    var option = page.Options[o];
                    if (option == null) throw Error(wherePage + $" / 第 {o + 1} 个选项", "内容为空。");
                    string at = OptionAt(page.PageId, option.OptionId);
                    Id(at, "选项 ID", option.OptionId);
                    if (!optionIds.Add(option.OptionId)) throw Error(at, "选项 ID 重复。");
                    if (string.IsNullOrWhiteSpace(option.Title)) throw Error(at, "请填写选项标题。");
                    if (option.RequiredGold is < 0 or > 9999)
                        throw Error(at, $"金币门槛 {option.RequiredGold} 无效，应为 0–9999。");
                    if (option.EndEvent && !string.IsNullOrEmpty(option.NextPageId))
                        throw Error(at, "已勾选结束事件，请清空跳转目标 " + Value(option.NextPageId) + "。");
                    if (!option.EndEvent) Id(at, "跳转目标", option.NextPageId);

                    if (option.Effects == null || option.Effects.Count > 32)
                        throw Error(at, $"效果数量为 {option.Effects?.Count.ToString() ?? "空值"}，应为 0–32。");
                    int payment = 0;
                    int reward = 0;
                    for (int i = 0; i < option.Effects.Count; i++)
                    {
                        var action = option.Effects[i];
                        string whereEffect = at + $" / 第 {i + 1} 个效果";
                        if (action == null) throw Error(whereEffect, "内容为空。");
                        string kind = action.Kind;
                        if (kind is not ("gold" or "pay_gold" or "heal" or "lose_hp" or "grant_card" or "grant_relic"))
                            throw Error(whereEffect, "不支持效果 " + Value(kind) + "。");
                        if (action.Amount is < 1 or > 999)
                            throw Error(whereEffect, $"{kind} 的数值 {action.Amount} 无效，应为 1–999。");

                        if (kind is "grant_card" or "grant_relic")
                        {
                            var reference = action.Content;
                            if (reference == null) throw Error(whereEffect, kind + " 缺少内容引用。");
                            if (reference.PackageId != PackageId)
                                throw Error(whereEffect, "引用包 " + Value(reference.PackageId) + " 不属于当前包 " + Value(PackageId) +
                                    "；引用 ID：" + Value(reference.ContentId) + "。");
                            Id(whereEffect, "引用内容 ID", reference.ContentId);
                            string expected = kind == "grant_card" ? "card" : "relic";
                            if (reference.Kind != expected || action.Amount != 1)
                                throw Error(whereEffect, $"引用 {Value(reference.ContentId)} 的类型 {Value(reference.Kind)} 或数量 {action.Amount} 无效；应为 {expected}，数量为 1。");
                            bool found = expected == "card"
                                ? Cards.Any(c => c.CardId == reference.ContentId)
                                : Relics.Any(r => r.RelicId == reference.ContentId);
                            if (!found) throw Error(whereEffect, "当前包找不到引用 " + Value(reference.ContentId) + "（" + expected + "）。");
                        }
                        else if (action.Content != null)
                            throw Error(whereEffect, kind + " 不接受内容引用 " + Value(action.Content.ContentId) + "。");

                        if (kind is "pay_gold" or "lose_hp")
                        {
                            if (reward != 0)
                                throw Error(whereEffect, $"代价 {kind} {action.Amount} 排在第 {reward} 个奖励之后；请把代价放在所有奖励前。");
                            if (kind == "pay_gold") payment += action.Amount;
                        }
                        else if (reward == 0) reward = i + 1;
                    }
                    if (option.RequiredGold < payment)
                        throw Error(at, $"金币门槛 {option.RequiredGold} 不能覆盖总支付 {payment}。");
                }
            }

            Id(whereEvent, "起始页 ID", ev.InitialPageId);
            if (!pages.ContainsKey(ev.InitialPageId))
                throw Error(whereEvent, "找不到起始页 " + Value(ev.InitialPageId) + "。");
            foreach (var page in ev.Pages)
            {
                foreach (var option in page.Options.Where(o => !o.EndEvent))
                    if (!pages.ContainsKey(option.NextPageId))
                        throw Error(OptionAt(page.PageId, option.OptionId), "找不到跳转目标 " + Value(option.NextPageId) + "。");
                if (!page.IsEnd && !page.Options.Any(o => o.RequiredGold == 0 && o.Effects.All(a => a.Kind is not ("pay_gold" or "lose_hp"))))
                {
                    var locks = page.Options.Select(o => Value(o.OptionId) + $"（金币门槛 {o.RequiredGold}" +
                        string.Concat(o.Effects.Where(a => a.Kind is "pay_gold" or "lose_hp").Select(a => $"，{a.Kind} {a.Amount}")) + "）");
                    throw Error(PageAt(page.PageId), "没有免费选项；至少一个选项须零金币门槛、不付金币、不扣生命。当前：" + string.Join("、", locks) + "。");
                }
            }

            var visiting = new HashSet<string>(StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var path = new List<string>();
            void Visit(string id)
            {
                if (!visited.Add(id)) return;
                visiting.Add(id); path.Add(id);
                foreach (var option in pages[id].Options.Where(o => !o.EndEvent))
                {
                    if (visiting.Contains(option.NextPageId))
                        throw Error(OptionAt(id, option.OptionId), "跳转到 " + Value(option.NextPageId) + " 形成回环：" +
                            string.Join(" → ", path.SkipWhile(p => p != option.NextPageId).Append(option.NextPageId).Select(Value)) + "。");
                    Visit(option.NextPageId);
                }
                visiting.Remove(id); path.RemoveAt(path.Count - 1);
            }
            Visit(ev.InitialPageId);
            if (visited.Count != pages.Count)
                throw Error(whereEvent, "从起始页 " + Value(ev.InitialPageId) + " 无法到达页 " +
                    string.Join("、", ev.Pages.Where(p => !visited.Contains(p.PageId)).Select(p => Value(p.PageId))) + "。");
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
