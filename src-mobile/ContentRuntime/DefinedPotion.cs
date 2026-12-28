#nullable enable
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using STS2EditorMobile.Content;

namespace Sts2ContentRuntime;

public abstract class DefinedPotion : PotionModel
{
    public string ContentId { get; }
    public PotionDefinition Definition => PackageData.Current.Potions.Single(p => p.PotionId == ContentId);
    protected DefinedPotion(string id) { ContentId = id; }
    public override PotionRarity Rarity => Enum.Parse<PotionRarity>(Definition.Rarity);
    public override PotionUsage Usage => Enum.Parse<PotionUsage>(Definition.Usage);
    public override TargetType TargetType => Enum.Parse<TargetType>(Definition.Target);
    protected override async Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
    {
        if (Owner == null) return;
        foreach (var action in Definition.Effects)
            await ContentActions.Execute(action, Owner, this, choiceContext, target);
    }
}
