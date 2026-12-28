#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace STS2EditorMobile.Content;

// Pure data contract: deliberately independent of Godot and game assemblies.
public sealed class ContentPackage
{
    public const int CurrentSchemaVersion = 6;

    public int SchemaVersion { get; set; } = 1;
    public string PackageId { get; set; } = "";
    public string Name { get; set; } = "";
    public List<CardDefinition> Cards { get; set; } = new();
    public List<RelicDefinition> Relics { get; set; } = new();
    public List<EventDefinition> Events { get; set; } = new();
    public List<PotionDefinition> Potions { get; set; } = new();
    public List<CharacterDefinition> Characters { get; set; } = new();
    public List<AssetEntryDefinition> Assets { get; set; } = new();
    public static readonly string[] BuiltInCharacters = { "Ironclad", "Silent", "Regent", "Necrobinder", "Defect" };

    // Preserve a missing SchemaVersion as v1. Migration never changes legacy card identities.
    public void UpgradeToCurrent()
    {
        Validate();
        SchemaVersion = CurrentSchemaVersion;
    }

    public void Validate()
    {
        if (SchemaVersion is not (1 or 2 or 3 or 4 or 5 or 6)) throw new ArgumentException("Unsupported content schema.");
        RequireId(PackageId);
        if (string.IsNullOrWhiteSpace(Name)) throw new ArgumentException("Package name is required.");
        if (Cards == null || Relics == null || Events == null || Potions == null || Characters == null || Assets == null)
            throw new ArgumentException("Content collections cannot be null.");
        if (SchemaVersion == 1 && (Cards.Count < 1 || Relics.Count != 0 || Events.Count != 0))
            throw new ArgumentException("Schema 1 supports nonempty card-only packages. Migrate before adding content.");
        if (SchemaVersion < 3 && (Characters.Count != 0 || Cards.Any(c => c?.CharacterId != null)))
            throw new ArgumentException("Custom characters require schema 3.");
        if (SchemaVersion < 4 && Assets.Count != 0)
            throw new ArgumentException("Custom assets require schema 4.");
        if (SchemaVersion < 6 && Potions.Count != 0)
            throw new ArgumentException("Custom potions require schema 6.");
        if (Characters.Count > 16) throw new ArgumentException("Maximum 16 characters per package.");
        if (Assets.Count > PngAssetGuard.MaxAssets) throw new ArgumentException("Maximum 128 custom assets per package.");
        if (Cards.Count > 256 || Relics.Count > 256 || Events.Count > 128 || Potions.Count > 128 ||
            Cards.Count + Relics.Count + Events.Count + Potions.Count + Characters.Count == 0)
            throw new ArgumentException("A package needs content (max 256 cards, 256 relics, 128 events).");

        var assetsById = ValidateAssets();

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var card in Cards)
        {
            if (card == null) throw new ArgumentException("Null card.");
            RequireId(card.CardId);
            if (!ids.Add(card.CardId)) throw new ArgumentException("Duplicate card ID: " + card.CardId);
            if (string.IsNullOrWhiteSpace(card.Title)) throw new ArgumentException("Card title is required.");
            if (card.Cost < 0 || card.Cost > 9) throw new ArgumentException("Cost must be 0–9.");
            if (card.CharacterId != null)
            {
                RequireId(card.CharacterId);
                if (!Characters.Any(c => c != null && c.CharacterId == card.CharacterId))
                    throw new ArgumentException("Unknown card character: " + card.CharacterId);
            }
            if (card.CharacterId == null && !new[] { "IroncladCardPool", "SilentCardPool", "RegentCardPool", "NecrobinderCardPool", "DefectCardPool", "ColorlessCardPool" }.Contains(card.Pool))
                throw new ArgumentException("Unsupported card pool.");
            if (card.UpgradedCost is < 0 or > 9) throw new ArgumentException("Upgrade cost must be 0–9.");
            if (!new[] { "Auto", "Attack", "Skill" }.Contains(card.Type)) throw new ArgumentException("Unsupported card type.");
            if (!new[] { "Common", "Uncommon", "Rare" }.Contains(card.Rarity)) throw new ArgumentException("Unsupported rarity.");
            if (card.Keywords == null || card.Keywords.Distinct().Count() != card.Keywords.Count ||
                card.Keywords.Any(k => !new[] { "Exhaust", "Ethereal", "Innate", "Retain" }.Contains(k)))
                throw new ArgumentException("Invalid or duplicate keywords.");
            if (card.Effects == null || card.Effects.Count < 1 || card.Effects.Count > 32)
                throw new ArgumentException("A card must contain 1–32 effects.");
            if (SchemaVersion < 4 && card.DescriptionTemplate != null)
                throw new ArgumentException("Custom card description templates require schema 4.");
            ValidateCustomArtReference(card.CustomArtAssetId, "card", assetsById, "card " + card.CardId);
            foreach (var effect in card.Effects)
            {
                if (effect == null || !new[] { "damage", "block", "draw", "energy", "strength", "weak", "vulnerable" }.Contains(effect.Kind))
                    throw new ArgumentException("Unsupported effect.");
                if (effect.Amount < 0 || effect.Amount > 999 || effect.UpgradedAmount < 0 || effect.UpgradedAmount > 999)
                    throw new ArgumentException("Effect amounts must be 0–999.");
                string target = effect.Target ?? "auto";
                if (target is not ("auto" or "single_enemy" or "all_enemies" or "self"))
                    throw new ArgumentException("Unsupported effect target: " + target);
                if (SchemaVersion < 4 && target != "auto")
                    throw new ArgumentException("Explicit effect targets require schema 4.");
                if (effect.Condition != null)
                {
                    if (SchemaVersion < 4)
                        throw new ArgumentException("Effect conditions require schema 4.");
                    ValidateEffectCondition(effect.Condition);
                }
            }
            if (card.DescriptionTemplate != null)
                CardDescriptionHelper.ValidateTemplate(card, card.DescriptionTemplate);
        }
        ValidateAdditionalContent(assetsById);
        ValidateCharacters();
    }

    private Dictionary<string, AssetEntryDefinition> ValidateAssets()
    {
        var byId = new Dictionary<string, AssetEntryDefinition>(StringComparer.Ordinal);
        var files = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < Assets.Count; i++)
        {
            var asset = Assets[i];
            if (asset == null) throw new ArgumentException($"Null asset entry at index {i}.");
            RequireId(asset.AssetId);
            if (!byId.TryAdd(asset.AssetId, asset))
                throw new ArgumentException("Duplicate asset ID: " + asset.AssetId);
            if (!PngAssetGuard.IsValidFileName(asset.FileName))
                throw new ArgumentException("Invalid asset filename (must match ^[a-z0-9][a-z0-9_-]{0,47}\\.png$): " + (asset.FileName ?? "(null)"));
            if (!files.Add(asset.FileName))
                throw new ArgumentException("Duplicate asset filename: " + asset.FileName);
            if (asset.Usage is not ("card" or "relic" or "event" or "potion"))
                throw new ArgumentException("Unsupported asset usage: " + (asset.Usage ?? "(null)"));
            if (!PngAssetGuard.IsValidSha256(asset.Sha256))
                throw new ArgumentException("Invalid asset SHA256 (must be 64 lowercase hex chars) for " + asset.AssetId);
        }
        return byId;
    }

    private void ValidateCustomArtReference(string? assetId, string expectedUsage, Dictionary<string, AssetEntryDefinition> assetsById, string ownerScope)
    {
        if (assetId == null) return;
        if (SchemaVersion < 4)
            throw new ArgumentException($"Custom art on {ownerScope} requires schema 4.");
        RequireId(assetId);
        if (!assetsById.TryGetValue(assetId, out var asset))
            throw new ArgumentException($"Custom art asset '{assetId}' referenced by {ownerScope} is not declared in Assets.");
        if (!string.Equals(asset.Usage, expectedUsage, StringComparison.Ordinal))
            throw new ArgumentException($"Custom art asset '{assetId}' has usage '{asset.Usage}', expected '{expectedUsage}' for {ownerScope}.");
    }

    private static void ValidateEffectCondition(EffectCondition condition)
    {
        switch (condition.Kind)
        {
            case "always":
            case "is_upgraded":
                if (condition.Value != 0)
                    throw new ArgumentException($"Condition '{condition.Kind}' requires Value = 0.");
                break;
            case "hp_percent_at_most":
                if (condition.Value is < 1 or > 100)
                    throw new ArgumentException("Condition 'hp_percent_at_most' requires Value 1–100.");
                break;
            case "has_block":
                if (condition.Value is < 1 or > 999)
                    throw new ArgumentException("Condition 'has_block' requires Value 1–999.");
                break;
            case "hand_count_at_least":
                if (condition.Value is < 1 or > 10)
                    throw new ArgumentException("Condition 'hand_count_at_least' requires Value 1–10.");
                break;
            default:
                throw new ArgumentException("Unsupported effect condition: " + (condition.Kind ?? "(null)"));
        }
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

    private static readonly string[] RelicCombatActionsV4 = { "block", "draw", "energy", "strength" };
    private static readonly string[] RelicCombatActionsV5 = { "block", "draw", "energy", "strength", "dexterity", "damage_all", "weak_all", "vulnerable_all", "poison_all" };
    private static readonly string[] RelicNonCombatActionsV4 = { "heal", "gold" };
    private static readonly string[] RelicNonCombatActionsV5 = { "heal", "gold", "lose_hp", "grant_card", "grant_relic" };
    private static readonly string[] RelicNonCombatActionsV6 = { "heal", "gold", "lose_hp", "gain_max_hp", "lose_max_hp", "grant_card", "grant_relic", "grant_potion" };

    public static EventOutcomeDefinition PickOutcome(IReadOnlyList<EventOutcomeDefinition> outcomes, int roll)
    {
        if (outcomes == null || outcomes.Count == 0)
            throw new ArgumentException("At least one outcome is required.");
        int totalWeight = 0;
        foreach (var o in outcomes) totalWeight += o.Weight;
        if (totalWeight <= 0) throw new ArgumentException("Outcome weights must sum to > 0.");
        int target = ((roll % totalWeight) + totalWeight) % totalWeight;
        int acc = 0;
        foreach (var o in outcomes)
        {
            acc += o.Weight;
            if (target < acc) return o;
        }
        return outcomes[^1];
    }

    private void ValidateAdditionalContent(Dictionary<string, AssetEntryDefinition> assetsById)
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
            ValidateCustomArtReference(relic.CustomArtAssetId, "relic", assetsById, "relic " + relic.RelicId);
            if (relic.Rules == null || relic.Rules.Count is < 1 or > 16)
                throw new ArgumentException("A relic needs 1–16 rules.");
            foreach (var rule in relic.Rules)
            {
                if (rule == null || !new[] { "obtained", "combat_start", "turn_start", "victory" }.Contains(rule.Trigger))
                    throw new ArgumentException("Unsupported relic trigger.");
                if (rule.HealthPercentAtMost is < 1 or > 100)
                    throw new ArgumentException("Health threshold must be 1–100 or absent.");
                if (rule.HealthPercentAtLeast != null || rule.TriggerEveryNTurns != null || rule.MaxTriggersPerCombat != null)
                {
                    if (SchemaVersion < 5)
                        throw new ArgumentException("Advanced relic rule conditions require schema 5.");
                }
                if (rule.HealthPercentAtLeast is < 1 or > 100)
                    throw new ArgumentException("Minimum health threshold must be 1–100 or absent.");
                if (rule.HealthPercentAtLeast is int minPct && rule.HealthPercentAtMost is int maxPct && minPct > maxPct)
                    throw new ArgumentException("HealthPercentAtLeast cannot exceed HealthPercentAtMost.");
                if (rule.TriggerEveryNTurns != null)
                {
                    if (rule.Trigger != "turn_start")
                        throw new ArgumentException("TriggerEveryNTurns is only supported on turn_start.");
                    if (rule.TriggerEveryNTurns is < 2 or > 20)
                        throw new ArgumentException("TriggerEveryNTurns must be 2–20.");
                }
                if (rule.OncePerCombat && rule.Trigger is not ("combat_start" or "turn_start"))
                    throw new ArgumentException("Per-combat limits require a combat trigger.");
                if (rule.MaxTriggersPerCombat != null)
                {
                    if (rule.Trigger is not ("combat_start" or "turn_start"))
                        throw new ArgumentException("MaxTriggersPerCombat requires a combat trigger.");
                    if (rule.MaxTriggersPerCombat is < 1 or > 99)
                        throw new ArgumentException("MaxTriggersPerCombat must be 1–99.");
                }
                bool combat = rule.Trigger is "combat_start" or "turn_start";
                var allowed = SchemaVersion >= 6
                    ? (combat ? RelicCombatActionsV5 : RelicNonCombatActionsV6)
                    : (SchemaVersion >= 5
                        ? (combat ? RelicCombatActionsV5 : RelicNonCombatActionsV5)
                        : (combat ? RelicCombatActionsV4 : RelicNonCombatActionsV4));
                ValidateActions(rule.Effects, allowed, false);
            }
        }
        ValidatePotions(assetsById);
        ValidateEvents(assetsById);
    }

    private void ValidatePotions(Dictionary<string, AssetEntryDefinition> assetsById)
    {
        var potionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var potion in Potions)
        {
            if (potion == null) throw new ArgumentException("Null potion.");
            RequireId(potion.PotionId);
            if (!potionIds.Add(potion.PotionId)) throw new ArgumentException("Duplicate potion ID: " + potion.PotionId);
            if (string.IsNullOrWhiteSpace(potion.Title)) throw new ArgumentException("Potion title required.");
            if (!new[] { "Common", "Uncommon", "Rare" }.Contains(potion.Rarity))
                throw new ArgumentException("Unsupported potion rarity.");
            if (!new[] { "CombatOnly", "AnyTime" }.Contains(potion.Usage))
                throw new ArgumentException("Unsupported potion usage.");
            if (!new[] { "Self", "AnyEnemy", "AllEnemies" }.Contains(potion.Target))
                throw new ArgumentException("Unsupported potion target.");
            if (potion.Usage == "AnyTime" && potion.Target != "Self")
                throw new ArgumentException("AnyTime potions must target Self.");
            if (potion.Pool != "SharedPotionPool")
                throw new ArgumentException("Unsupported potion pool.");
            ValidateCustomArtReference(potion.CustomArtAssetId, "potion", assetsById, "potion " + potion.PotionId);
            if (potion.Effects == null || potion.Effects.Count is < 1 or > 16)
                throw new ArgumentException("A potion needs 1–16 effects.");
            string[] allowed = potion.Usage == "AnyTime"
                ? new[] { "heal", "gold", "gain_max_hp" }
                : potion.Target switch
                {
                    "Self" => new[] { "block", "draw", "energy", "strength", "dexterity", "heal", "gain_max_hp" },
                    "AnyEnemy" => new[] { "damage", "weak", "vulnerable", "poison" },
                    "AllEnemies" => new[] { "damage_all", "weak_all", "vulnerable_all", "poison_all" },
                    _ => Array.Empty<string>()
                };
            ValidateActions(potion.Effects, allowed, false);
        }
    }

    private void ValidateEvents(Dictionary<string, AssetEntryDefinition> assetsById)
    {
        var messageJson = new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        string Value(string? value) => value == null ? "（空值）" : System.Text.Json.JsonSerializer.Serialize(value, messageJson);
        static ArgumentException Error(string at, string problem) => new(at + "：" + problem);
        void Id(string at, string label, string value)
        {
            try { RequireId(value); }
            catch (ArgumentException)
            {
                throw Error(at, label + " " + Value(value) + " 无效；请用 1–48 位小写英文字母、数字或下划线，以字母开头。");
            }
        }

        int ValidateEventEffects(string at, List<ContentAction>? effects, bool hadPriorReward, out bool hasReward)
        {
            hasReward = hadPriorReward;
            if (effects == null || effects.Count > 32)
                throw Error(at, $"效果数量为 {effects?.Count.ToString() ?? "空值"}，应为 0–32。");
            int payment = 0;
            int reward = hadPriorReward ? 1 : 0;
            for (int i = 0; i < effects.Count; i++)
            {
                var action = effects[i];
                string whereEffect = at + $" / 第 {i + 1} 个效果";
                if (action == null) throw Error(whereEffect, "内容为空。");
                string kind = action.Kind;
                bool isV6EventAction = kind is "gain_max_hp" or "lose_max_hp" or "grant_potion";
                if (isV6EventAction && SchemaVersion < 6)
                    throw Error(whereEffect, "效果 " + Value(kind) + " 需要 Schema 6。");
                if (kind is not ("gold" or "pay_gold" or "heal" or "lose_hp" or "gain_max_hp" or "lose_max_hp" or "grant_card" or "grant_relic" or "grant_potion"))
                    throw Error(whereEffect, "不支持效果 " + Value(kind) + "。");
                if (action.Amount is < 1 or > 999)
                    throw Error(whereEffect, $"{kind} 的数值 {action.Amount} 无效，应为 1–999。");

                if (kind is "grant_card" or "grant_relic" or "grant_potion")
                {
                    var reference = action.Content;
                    if (reference == null) throw Error(whereEffect, kind + " 缺少内容引用。");
                    if (reference.PackageId != PackageId)
                        throw Error(whereEffect, "引用包 " + Value(reference.PackageId) + " 不属于当前包 " + Value(PackageId) +
                            "；引用 ID：" + Value(reference.ContentId) + "。");
                    Id(whereEffect, "引用内容 ID", reference.ContentId);
                    string expected = kind == "grant_card" ? "card" : kind == "grant_relic" ? "relic" : "potion";
                    if (reference.Kind != expected || action.Amount != 1)
                        throw Error(whereEffect, $"引用 {Value(reference.ContentId)} 的类型 {Value(reference.Kind)} 或数量 {action.Amount} 无效；应为 {expected}，数量为 1。");
                    bool found = expected switch
                    {
                        "card" => Cards.Any(c => c.CardId == reference.ContentId),
                        "relic" => Relics.Any(r => r.RelicId == reference.ContentId),
                        _ => Potions.Any(p => p != null && p.PotionId == reference.ContentId)
                    };
                    if (!found) throw Error(whereEffect, "当前包找不到引用 " + Value(reference.ContentId) + "（" + expected + "）。");
                }
                else if (action.Content != null)
                    throw Error(whereEffect, kind + " 不接受内容引用 " + Value(action.Content.ContentId) + "。");

                if (kind is "pay_gold" or "lose_hp" or "lose_max_hp")
                {
                    if (reward != 0)
                        throw Error(whereEffect, $"代价 {kind} {action.Amount} 排在第 {reward} 个奖励之后；请把代价放在所有奖励前。");
                    if (kind == "pay_gold") payment += action.Amount;
                }
                else if (reward == 0) reward = i + 1;
            }
            hasReward = reward != 0;
            return payment;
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
            ValidateCustomArtReference(ev.CustomArtAssetId, "event", assetsById, "event " + ev.EventId);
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

                    bool hasV5OptionFeatures = option.MinHp != 0 || option.MaxHpPercent != null ||
                        !string.IsNullOrEmpty(option.RequiredRelicId) || (option.Outcomes != null && option.Outcomes.Count > 0);
                    if (SchemaVersion < 5 && hasV5OptionFeatures)
                        throw Error(at, "选项生命/遗物条件与概率分支需要 Schema 5。");
                    if (option.MinHp is < 0 or > 999)
                        throw Error(at, $"最低生命要求 {option.MinHp} 无效，应为 0–999。");
                    if (option.MaxHpPercent is < 1 or > 100)
                        throw Error(at, $"生命百分比上限 {option.MaxHpPercent} 无效，应为 1–100。");
                    if (!string.IsNullOrEmpty(option.RequiredRelicId))
                    {
                        Id(at, "所需遗物 ID", option.RequiredRelicId);
                        if (!Relics.Any(r => r != null && r.RelicId == option.RequiredRelicId))
                            throw Error(at, "当前包找不到所需遗物 " + Value(option.RequiredRelicId) + "。");
                    }

                    int basePayment = ValidateEventEffects(at, option.Effects, false, out bool baseHasReward);
                    var outcomes = option.Outcomes ?? new List<EventOutcomeDefinition>();
                    if (outcomes.Count > 8)
                        throw Error(at, $"概率分支数量为 {outcomes.Count}，最多 8 条。");

                    if (outcomes.Count == 0)
                    {
                        if (option.EndEvent && !string.IsNullOrEmpty(option.NextPageId))
                            throw Error(at, "已勾选结束事件，请清空跳转目标 " + Value(option.NextPageId) + "。");
                        if (!option.EndEvent) Id(at, "跳转目标", option.NextPageId);
                        if (option.RequiredGold < basePayment)
                            throw Error(at, $"金币门槛 {option.RequiredGold} 不能覆盖总支付 {basePayment}。");
                    }
                    else
                    {
                        if (!string.IsNullOrEmpty(option.NextPageId))
                            throw Error(at, "已配置概率分支，请清空选项级跳转目标 " + Value(option.NextPageId) + "（跳转由各分支决定）。");
                        var outcomeIds = new HashSet<string>(StringComparer.Ordinal);
                        int maxOutcomePayment = 0;
                        for (int k = 0; k < outcomes.Count; k++)
                        {
                            var outcome = outcomes[k];
                            if (outcome == null) throw Error(at + $" / 第 {k + 1} 个概率分支", "内容为空。");
                            string whereOutcome = at + " / 分支 " + Value(outcome.OutcomeId);
                            Id(whereOutcome, "分支 ID", outcome.OutcomeId);
                            if (!outcomeIds.Add(outcome.OutcomeId)) throw Error(whereOutcome, "分支 ID 重复。");
                            if (outcome.Weight is < 1 or > 1000)
                                throw Error(whereOutcome, $"权重 {outcome.Weight} 无效，应为 1–1000。");
                            if (outcome.EndEvent && !string.IsNullOrEmpty(outcome.NextPageId))
                                throw Error(whereOutcome, "已勾选结束事件，请清空分支跳转目标 " + Value(outcome.NextPageId) + "。");
                            if (!outcome.EndEvent) Id(whereOutcome, "分支跳转目标", outcome.NextPageId);
                            int outPayment = ValidateEventEffects(whereOutcome, outcome.Effects, baseHasReward, out _);
                            if (outPayment > maxOutcomePayment) maxOutcomePayment = outPayment;
                        }
                        if (option.RequiredGold < basePayment + maxOutcomePayment)
                            throw Error(at, $"金币门槛 {option.RequiredGold} 不能覆盖最大可能支付 {basePayment + maxOutcomePayment}。");
                    }
                }
            }

            Id(whereEvent, "起始页 ID", ev.InitialPageId);
            if (!pages.ContainsKey(ev.InitialPageId))
                throw Error(whereEvent, "找不到起始页 " + Value(ev.InitialPageId) + "。");
            IEnumerable<(string FromOption, string Target)> OutgoingTargets(EventPageDefinition page)
            {
                foreach (var option in page.Options)
                {
                    if (option.Outcomes != null && option.Outcomes.Count > 0)
                    {
                        foreach (var outcome in option.Outcomes.Where(oc => !oc.EndEvent))
                            yield return (option.OptionId + "/" + outcome.OutcomeId, outcome.NextPageId);
                    }
                    else if (!option.EndEvent)
                    {
                        yield return (option.OptionId, option.NextPageId);
                    }
                }
            }
            bool IsFreeSafeOption(EventOptionDefinition o)
            {
                if (o.RequiredGold != 0 || o.MinHp != 0 || o.MaxHpPercent != null || !string.IsNullOrEmpty(o.RequiredRelicId))
                    return false;
                if (o.Effects.Any(a => a.Kind is "pay_gold" or "lose_hp" or "lose_max_hp")) return false;
                if (o.Outcomes != null && o.Outcomes.Any(oc => oc.Effects.Any(a => a.Kind is "pay_gold" or "lose_hp" or "lose_max_hp")))
                    return false;
                return true;
            }
            foreach (var page in ev.Pages)
            {
                foreach (var (fromOpt, target) in OutgoingTargets(page))
                    if (!pages.ContainsKey(target))
                        throw Error(OptionAt(page.PageId, fromOpt), "找不到跳转目标 " + Value(target) + "。");
                if (!page.IsEnd && !page.Options.Any(IsFreeSafeOption))
                {
                    var locks = page.Options.Select(o => Value(o.OptionId) + $"（金币门槛 {o.RequiredGold}" +
                        (o.MinHp > 0 ? $"，最低生命 {o.MinHp}" : "") +
                        (o.MaxHpPercent != null ? $"，生命上限 {o.MaxHpPercent}%" : "") +
                        (!string.IsNullOrEmpty(o.RequiredRelicId) ? $"，需遗物 {o.RequiredRelicId}" : "") +
                        string.Concat(o.Effects.Where(a => a.Kind is "pay_gold" or "lose_hp").Select(a => $"，{a.Kind} {a.Amount}")) + "）");
                    throw Error(PageAt(page.PageId), "没有免费选项；至少一个选项须无条件限制、不付金币、不扣生命。当前：" + string.Join("、", locks) + "。");
                }
            }

            var visiting = new HashSet<string>(StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var path = new List<string>();
            void Visit(string id)
            {
                if (!visited.Add(id)) return;
                visiting.Add(id); path.Add(id);
                foreach (var (fromOpt, target) in OutgoingTargets(pages[id]))
                {
                    if (visiting.Contains(target))
                        throw Error(OptionAt(id, fromOpt), "跳转到 " + Value(target) + " 形成回环：" +
                            string.Join(" → ", path.SkipWhile(p => p != target).Append(target).Select(Value)) + "。");
                    Visit(target);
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
            if (action.Kind is "grant_card" or "grant_relic" or "grant_potion")
            {
                var reference = action.Content;
                if (reference == null || reference.PackageId != PackageId)
                    throw new ArgumentException("Only same-package references are supported.");
                RequireId(reference.ContentId);
                string expected = action.Kind == "grant_card" ? "card" : action.Kind == "grant_relic" ? "relic" : "potion";
                if (reference.Kind != expected || action.Amount != 1)
                    throw new ArgumentException("Reward type mismatch or unsupported reward count.");
                bool found = expected switch
                {
                    "card" => Cards.Any(c => c.CardId == reference.ContentId),
                    "relic" => Relics.Any(r => r != null && r.RelicId == reference.ContentId),
                    _ => Potions.Any(p => p != null && p.PotionId == reference.ContentId)
                };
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

public static class PngAssetGuard
{
    public const int MaxFileBytes = 512 * 1024;
    public const int MaxTotalBytes = 16 * 1024 * 1024;
    public const int MaxAssets = 128;
    public const int MaxWidth = 1024;
    public const int MaxHeight = 1024;

    private static readonly Regex FileNamePattern = new(@"\A[a-z0-9][a-z0-9_-]{0,47}\.png\z", RegexOptions.CultureInvariant);
    private static readonly Regex Sha256Pattern = new(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public static bool IsValidFileName(string? fileName) =>
        fileName != null && FileNamePattern.IsMatch(fileName);

    public static bool IsValidSha256(string? sha256) =>
        sha256 != null && Sha256Pattern.IsMatch(sha256);

    public static string ComputeSha256Hex(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static void ValidatePngBytes(byte[]? bytes, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (bytes == null || bytes.Length < 33)
            throw new ArgumentException("PNG 文件无效或已截断。");
        if (bytes.Length > MaxFileBytes)
            throw new ArgumentException($"PNG 文件体积超出上限（{bytes.Length} B > {MaxFileBytes} B）。");
        for (int i = 0; i < PngSignature.Length; i++)
        {
            if (bytes[i] != PngSignature[i])
                throw new ArgumentException("文件头不是合法 PNG 魔数（89 50 4E 47 0D 0A 1A 0A）。");
        }
        // First chunk must be IHDR with 13-byte payload.
        int ihdrLen = ReadBigEndianInt32(bytes, 8);
        if (ihdrLen != 13 || bytes[12] != (byte)'I' || bytes[13] != (byte)'H' || bytes[14] != (byte)'D' || bytes[15] != (byte)'R')
            throw new ArgumentException("PNG 缺少合法的 IHDR 图像头。");
        width = ReadBigEndianInt32(bytes, 16);
        height = ReadBigEndianInt32(bytes, 20);
        if (width < 1 || width > MaxWidth || height < 1 || height > MaxHeight)
            throw new ArgumentException($"PNG 尺寸 {width}×{height} 超出允许范围（1–{MaxWidth}×1–{MaxHeight}）。");
    }

    public static string DeriveAssetId(string fileName, string usage)
    {
        if (!IsValidFileName(fileName))
            throw new ArgumentException("Invalid asset filename: " + fileName);
        if (usage is not ("card" or "relic" or "event"))
            throw new ArgumentException("Unsupported asset usage: " + usage);
        string stem = fileName[..^4].Replace('-', '_');
        string candidate = usage + "_" + stem;
        if (candidate.Length > 48)
        {
            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(usage + ":" + fileName))).ToLowerInvariant()[..8];
            candidate = candidate[..39] + "_" + hash;
        }
        ContentPackage.RequireId(candidate);
        return candidate;
    }

    private static int ReadBigEndianInt32(byte[] buffer, int offset) =>
        (buffer[offset] << 24) | (buffer[offset + 1] << 16) | (buffer[offset + 2] << 8) | buffer[offset + 3];
}

public static class CardDescriptionHelper
{
    private static readonly Regex PlaceholderPattern = new(@"\Aeff_(\d+)(?::(?:diff\(\)|inverseDiff\(\)))?\z", RegexOptions.CultureInvariant);

    public static string VarName(int index) => "eff_" + index;

    public static string BuildDefaultTemplate(CardDefinition card)
    {
        var lines = new List<string>(card.Effects.Count);
        for (int i = 0; i < card.Effects.Count; i++)
        {
            var e = card.Effects[i];
            string token = "{" + VarName(i) + ":diff()}";
            string target = e.Target ?? "auto";
            bool allEnemies = target == "all_enemies";
            string body = e.Kind switch
            {
                "damage" => allEnemies ? $"对所有敌人造成{token}点伤害。" : $"造成{token}点伤害。",
                "block" => $"获得{token}点[gold]格挡[/gold]。",
                "draw" => $"抽{token}张牌。",
                "energy" => $"获得{token}点能量。",
                "strength" => $"获得{token}点[gold]力量[/gold]。",
                "weak" => allEnemies ? $"给予所有敌人{token}层[gold]虚弱[/gold]。" : $"给予{token}层[gold]虚弱[/gold]。",
                "vulnerable" => allEnemies ? $"给予所有敌人{token}层[gold]易伤[/gold]。" : $"给予{token}层[gold]易伤[/gold]。",
                _ => throw new ArgumentException("Unsupported effect: " + e.Kind)
            };
            string prefix = FormatConditionPrefix(e.Condition);
            lines.Add(prefix + body);
        }
        return string.Join("\n", lines);
    }

    public static string EffectiveTemplate(CardDefinition card) =>
        string.IsNullOrWhiteSpace(card.DescriptionTemplate)
            ? BuildDefaultTemplate(card)
            : card.DescriptionTemplate.Trim();

    public static void ValidateTemplate(CardDefinition card, string template)
    {
        if (template.Length > 512)
            throw new ArgumentException("自定义描述模板不能超过 512 个字符。");
        int i = 0;
        while (i < template.Length)
        {
            char ch = template[i];
            if (ch == '}')
                throw new ArgumentException("描述模板包含未匹配的 '}'。");
            if (ch == '{')
            {
                int close = template.IndexOf('}', i + 1);
                if (close < 0)
                    throw new ArgumentException("描述模板包含未闭合的 '{'。");
                string token = template.Substring(i + 1, close - i - 1);
                if (token.Contains('{'))
                    throw new ArgumentException("描述模板不支持嵌套花括号。");
                var match = PlaceholderPattern.Match(token);
                if (!match.Success)
                    throw new ArgumentException("描述模板包含不支持的占位符：{" + token + "}。仅允许 {eff_0}、{eff_0:diff()} 或 {eff_0:inverseDiff()}。");
                if (!int.TryParse(match.Groups[1].Value, out int index) || index < 0 || index >= card.Effects.Count)
                    throw new ArgumentException($"描述模板占位符 eff_{match.Groups[1].Value} 超出当前效果数量（0–{card.Effects.Count - 1}）。");
                i = close + 1;
                continue;
            }
            i++;
        }
    }

    public static string RenderStaticPreview(CardDefinition card, bool upgraded, int strengthBonus = 0, int dexterityBonus = 0, bool stripRichTags = true)
    {
        string template = EffectiveTemplate(card);
        ValidateTemplate(card, template);
        var sb = new StringBuilder(template.Length);
        int i = 0;
        while (i < template.Length)
        {
            if (template[i] == '{')
            {
                int close = template.IndexOf('}', i + 1);
                string token = template.Substring(i + 1, close - i - 1);
                var match = PlaceholderPattern.Match(token);
                int index = int.Parse(match.Groups[1].Value);
                var e = card.Effects[index];
                int value = upgraded ? e.UpgradedAmount : e.Amount;
                if (e.Kind == "damage") value = Math.Max(0, value + strengthBonus);
                else if (e.Kind == "block") value = Math.Max(0, value + dexterityBonus);
                sb.Append(value);
                i = close + 1;
            }
            else
            {
                sb.Append(template[i]);
                i++;
            }
        }
        string rendered = sb.ToString();
        return stripRichTags ? rendered.Replace("[gold]", "").Replace("[/gold]", "") : rendered;
    }

    private static string FormatConditionPrefix(EffectCondition? condition)
    {
        if (condition == null || condition.Kind == "always") return "";
        return condition.Kind switch
        {
            "hp_percent_at_most" => $"生命≤{condition.Value}%时，",
            "has_block" => $"格挡≥{condition.Value}时，",
            "hand_count_at_least" => $"手牌≥{condition.Value}张时，",
            "is_upgraded" => "升级后：",
            _ => ""
        };
    }
}

public sealed class AssetEntryDefinition
{
    public string AssetId { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Usage { get; set; } = "card";
    public string Sha256 { get; set; } = "";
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
    public string? DescriptionTemplate { get; set; }
    public string? CustomArtAssetId { get; set; }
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
    public string? CustomArtAssetId { get; set; }
}

public sealed class RelicRuleDefinition
{
    public string Trigger { get; set; } = "combat_start";
    public int? HealthPercentAtMost { get; set; }
    public int? HealthPercentAtLeast { get; set; }
    public int? TriggerEveryNTurns { get; set; }
    public int? MaxTriggersPerCombat { get; set; }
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
    public string? CustomArtAssetId { get; set; }
}

public sealed class EventPageDefinition
{
    public string PageId { get; set; } = "start";
    public string Text { get; set; } = "";
    public bool IsEnd { get; set; }
    public List<EventOptionDefinition> Options { get; set; } = new();
}

public sealed class EventOutcomeDefinition
{
    public string OutcomeId { get; set; } = "outcome_a";
    public string Label { get; set; } = "";
    public int Weight { get; set; } = 1;
    public bool EndEvent { get; set; } = true;
    public string NextPageId { get; set; } = "";
    public List<ContentAction> Effects { get; set; } = new();
}

public sealed class EventOptionDefinition
{
    public string OptionId { get; set; } = "leave";
    public string Title { get; set; } = "离开";
    public string Description { get; set; } = "";
    public int RequiredGold { get; set; }
    public int MinHp { get; set; }
    public int? MaxHpPercent { get; set; }
    public string? RequiredRelicId { get; set; }
    public bool EndEvent { get; set; } = true;
    public string NextPageId { get; set; } = "";
    public List<ContentAction> Effects { get; set; } = new();
    public List<EventOutcomeDefinition> Outcomes { get; set; } = new();
}

public sealed class EffectCondition
{
    public string Kind { get; set; } = "always";
    public int Value { get; set; } = 0;
}

public sealed class EffectDefinition
{
    public string Kind { get; set; } = "damage";
    public int Amount { get; set; } = 6;
    public int UpgradedAmount { get; set; } = 9;
    public string Target { get; set; } = "auto";
    public EffectCondition? Condition { get; set; }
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

public sealed class PotionDefinition
{
    public string PotionId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Rarity { get; set; } = "Common";
    public string Usage { get; set; } = "CombatOnly";
    public string Target { get; set; } = "Self";
    public string Pool { get; set; } = "SharedPotionPool";
    public List<ContentAction> Effects { get; set; } = new();
    public string? CustomArtAssetId { get; set; }
}
