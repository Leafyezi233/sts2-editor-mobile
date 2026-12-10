using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2EditorMobile.Content;

namespace Sts2ContentRuntime;

internal static class ContentActions
{
    internal static async Task Execute(ContentAction action, Player owner, AbstractModel source, PlayerChoiceContext context)
    {
        switch (action.Kind)
        {
            case "block": await CreatureCmd.GainBlock(owner.Creature, action.Amount, BlockProps.nonCardUnpowered, null, false); break;
            case "draw": await CardPileCmd.Draw(context, action.Amount, owner, false); break;
            case "energy": await PlayerCmd.GainEnergy(action.Amount, owner); break;
            case "strength": await PowerCmd.Apply<StrengthPower>(context, owner.Creature, action.Amount, owner.Creature, null); break;
            case "heal": await CreatureCmd.Heal(owner.Creature, action.Amount); break;
            case "gold": await PlayerCmd.GainGold(action.Amount, owner); break;
            case "pay_gold":
                if (owner.Gold < action.Amount) throw new InvalidOperationException("Insufficient gold.");
                await PlayerCmd.LoseGold(action.Amount, owner, GoldLossType.Spent); break;
            case "lose_hp": await CreatureCmd.Damage(context, owner.Creature, action.Amount, DamageProps.nonCardHpLoss, (MegaCrit.Sts2.Core.Entities.Creatures.Creature)null!); break;
            case "grant_card":
                var card = RuntimeEntry.Cards.OfType<DefinedCard>().Single(c => c.ContentId == action.Content!.ContentId);
                await CardPileCmd.Add(owner.RunState.CreateCard(card, owner), PileType.Deck); break;
            case "grant_relic":
                var relic = RuntimeEntry.Relics.OfType<DefinedRelic>().Single(r => r.ContentId == action.Content!.ContentId);
                await RelicCmd.Obtain(relic.ToMutable(), owner); break;
            default: throw new InvalidDataException("Unsupported content action: " + action.Kind);
        }
    }
}
