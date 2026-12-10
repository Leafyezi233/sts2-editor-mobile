using System.Reflection;
using System.Text.Json;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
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
            definition.Effects.Any(e => e.Kind is "damage" or "weak" or "vulnerable") ? TargetType.AnyEnemy : TargetType.Self, true)
    {
        _cardId = cardId;
    }
    public override System.Collections.Generic.IEnumerable<CardKeyword> CanonicalKeywords => Definition.Keywords.Select(Enum.Parse<CardKeyword>);
    protected override void OnUpgrade()
    {
        if (Definition.UpgradedCost is int cost) EnergyCost.UpgradeBy(cost - Definition.Cost);
    }
    // Describe card behavior to engine consumers, not only to the text renderer.
    public override bool GainsBlock => Definition.Effects.Any(e => e.Kind == "block");
    public string PoolName => Definition.Pool;
    public override string Title => Definition.Title;
    public string DescriptionText => string.Join("\n", Definition.Effects.Select(e =>
    {
        string amount = e.Amount == e.UpgradedAmount ? e.Amount.ToString() : e.Amount + "（升级 " + e.UpgradedAmount + "）";
        return e.Kind switch
        {
            "damage" => "造成 " + amount + " 点伤害。",
            "block" => "获得 " + amount + " 点格挡。",
            "draw" => "抽 " + amount + " 张牌。",
            "energy" => "获得 " + amount + " 点能量。",
            "strength" => "获得 " + amount + " 点力量。",
            "weak" => "施加 " + amount + " 层虚弱。",
            "vulnerable" => "施加 " + amount + " 层易伤。",
            _ => throw new InvalidDataException("Unsupported effect")
        };
    }));
    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        foreach (var effect in Definition.Effects)
        {
            decimal amount = IsUpgraded ? effect.UpgradedAmount : effect.Amount;
            switch (effect.Kind)
            {
                case "damage":
                    if (play.Target == null) throw new InvalidOperationException("Damage requires a target.");
                    await CreatureCmd.Damage(ctx, play.Target, amount, DamageProps.card, this, play);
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
                    await PowerCmd.Apply<WeakPower>(ctx, play.Target ?? throw new InvalidOperationException("Weak requires a target."), amount, Owner.Creature, this);
                    break;
                case "vulnerable":
                    await PowerCmd.Apply<VulnerablePower>(ctx, play.Target ?? throw new InvalidOperationException("Vulnerable requires a target."), amount, Owner.Creature, this);
                    break;
                default: throw new InvalidDataException("Unsupported effect: " + effect.Kind);
            }
        }
    }
}
