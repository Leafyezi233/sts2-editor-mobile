using System.Reflection;
using System.Text.Json;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2EditorMobile.Content;

namespace Sts2ContentRuntime;

// The exporter embeds package JSON and emits one concrete subclass per stable card ID.
// No reference to the editor DLL; the protocol source is compiled into this template.
public static class PackageData
{
    private static readonly Lazy<ContentPackage> Data = new(Read);
    public static ContentPackage Current => Data.Value;
    private static ContentPackage Read()
    {
        using var stream = typeof(PackageData).Assembly.GetManifestResourceStream("content.json")
            ?? throw new InvalidDataException("Missing embedded content.json");
        var data = JsonSerializer.Deserialize<ContentPackage>(stream)
            ?? throw new InvalidDataException("Empty content package");
        data.Validate();
        return data;
    }
    private static readonly Lazy<IReadOnlyDictionary<string, CardDefinition>> ById =
        new(() => Current.Cards.ToDictionary(c => c.CardId, StringComparer.Ordinal));
    public static CardDefinition Find(string id) => ById.Value.TryGetValue(id, out var card)
        ? card : throw new InvalidDataException("Unknown content card ID: " + id);
}

public abstract class DefinedCard : CardModel
{
    private readonly string _cardId;
    public string ContentId => _cardId;
    private CardDefinition Definition => PackageData.Find(_cardId);
    protected DefinedCard(string cardId) : this(cardId, PackageData.Find(cardId)) { }
    private DefinedCard(string cardId, CardDefinition definition)
        : base(definition.Cost,
            definition.Type == "Auto" ? (definition.Effects.Any(e => e.Kind == "damage") ? CardType.Attack : CardType.Skill) : Enum.Parse<CardType>(definition.Type),
            Enum.Parse<CardRarity>(definition.Rarity),
            ResolveTargetType(definition), true)
    {
        _cardId = cardId;
    }

    private static TargetType ResolveTargetType(CardDefinition definition)
    {
        if (definition.Effects.Any(e => e.Target == "single_enemy" ||
            ((e.Target ?? "auto") == "auto" && e.Kind is "damage" or "weak" or "vulnerable")))
            return TargetType.AnyEnemy;
        if (definition.Effects.Any(e => e.Target == "all_enemies"))
            return TargetType.AllEnemies;
        return TargetType.Self;
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords => Definition.Keywords.Select(Enum.Parse<CardKeyword>);

    protected override IEnumerable<DynamicVar> CanonicalVars => BuildCanonicalVars();

    private IEnumerable<DynamicVar> BuildCanonicalVars()
    {
        var effects = Definition.Effects;
        for (int i = 0; i < effects.Count; i++)
        {
            var e = effects[i];
            string key = CardDescriptionHelper.VarName(i);
            yield return e.Kind switch
            {
                "damage" => new DamageVar(key, e.Amount, ValueProp.Move),
                "block" => new BlockVar(key, e.Amount, ValueProp.Move),
                _ => new IntVar(key, e.Amount)
            };
        }
    }

    protected override void OnUpgrade()
    {
        if (Definition.UpgradedCost is int cost) EnergyCost.UpgradeBy(cost - Definition.Cost);
        var effects = Definition.Effects;
        for (int i = 0; i < effects.Count; i++)
        {
            var e = effects[i];
            int delta = e.UpgradedAmount - e.Amount;
            if (delta != 0 && DynamicVars.TryGetValue(CardDescriptionHelper.VarName(i), out var dynamicVar))
                dynamicVar.UpgradeValueBy(delta);
        }
    }

    // Describe card behavior to engine consumers, not only to the text renderer.
    public override bool GainsBlock => Definition.Effects.Any(e => e.Kind == "block");
    public string PoolName => Definition.Pool;
    public override string Title => Definition.Title;

    public string DescriptionText
    {
        get
        {
            try
            {
                string template = CardDescriptionHelper.EffectiveTemplate(Definition);
                CardDescriptionHelper.ValidateTemplate(Definition, template);
                return template;
            }
            catch (Exception ex)
            {
                Console.WriteLine("[Sts2Content " + PackageData.Current.PackageId + "] invalid description template for card " + _cardId + ": " + ex.Message);
                return CardDescriptionHelper.RenderStaticPreview(Definition, IsUpgraded);
            }
        }
    }

    private bool EvaluateCondition(EffectCondition? condition)
    {
        if (condition == null || condition.Kind == "always") return true;
        return condition.Kind switch
        {
            "hp_percent_at_most" => Owner.Creature.CurrentHp * 100m <= Owner.Creature.MaxHp * (decimal)condition.Value,
            "has_block" => Owner.Creature.Block >= condition.Value,
            "hand_count_at_least" => (Owner.PlayerCombatState?.Hand?.Cards.Count ?? 0) >= condition.Value,
            "is_upgraded" => IsUpgraded,
            _ => false
        };
    }

    private decimal ResolveEffectAmount(int index, EffectDefinition effect)
    {
        if (DynamicVars.TryGetValue(CardDescriptionHelper.VarName(index), out var dynamicVar))
            return dynamicVar.BaseValue;
        return IsUpgraded ? effect.UpgradedAmount : effect.Amount;
    }

    private IReadOnlyList<Creature> ResolveEnemyTargets(EffectDefinition effect, CardPlay play)
    {
        if (effect.Target == "all_enemies")
            return CombatState?.HittableEnemies?.ToArray() ?? Array.Empty<Creature>();
        if (play.Target == null)
            throw new InvalidOperationException(effect.Kind + " requires a target.");
        return new[] { play.Target };
    }

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var effects = Definition.Effects;
        for (int i = 0; i < effects.Count; i++)
        {
            var effect = effects[i];
            if (!EvaluateCondition(effect.Condition)) continue;
            decimal amount = ResolveEffectAmount(i, effect);
            switch (effect.Kind)
            {
                case "damage":
                    foreach (var target in ResolveEnemyTargets(effect, play))
                        await CreatureCmd.Damage(ctx, target, amount, DamageProps.card, this, play);
                    break;
                case "block":
                    await CreatureCmd.GainBlock(Owner.Creature, amount, BlockProps.card, play, false);
                    break;
                case "draw":
                    await CardPileCmd.Draw(ctx, amount, Owner, false);
                    break;
                case "energy":
                    await PlayerCmd.GainEnergy(amount, Owner);
                    break;
                case "strength":
                    await PowerCmd.Apply<StrengthPower>(ctx, Owner.Creature, amount, Owner.Creature, this);
                    break;
                case "weak":
                    foreach (var target in ResolveEnemyTargets(effect, play))
                        await PowerCmd.Apply<WeakPower>(ctx, target, amount, Owner.Creature, this);
                    break;
                case "vulnerable":
                    foreach (var target in ResolveEnemyTargets(effect, play))
                        await PowerCmd.Apply<VulnerablePower>(ctx, target, amount, Owner.Creature, this);
                    break;
                default:
                    throw new InvalidDataException("Unsupported effect: " + effect.Kind);
            }
        }
    }
}
