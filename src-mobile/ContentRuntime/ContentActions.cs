#nullable enable
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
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
    private static Creature[] LivingEnemies(Player owner) =>
        owner.Creature.CombatState?.HittableEnemies?.ToArray() ?? Array.Empty<Creature>();

    internal static async Task Execute(ContentAction action, Player owner, AbstractModel source, PlayerChoiceContext context, Creature? target = null)
    {
        switch (action.Kind)
        {
            case "block": await CreatureCmd.GainBlock(owner.Creature, action.Amount, BlockProps.nonCardUnpowered, null, false); break;
            case "draw": await CardPileCmd.Draw(context, action.Amount, owner, false); break;
            case "energy": await PlayerCmd.GainEnergy(action.Amount, owner); break;
            case "strength": await PowerCmd.Apply<StrengthPower>(context, owner.Creature, action.Amount, owner.Creature, null); break;
            case "dexterity": await PowerCmd.Apply<DexterityPower>(context, owner.Creature, action.Amount, owner.Creature, null); break;
            case "damage":
                if (target != null)
                    await CreatureCmd.Damage(context, target, action.Amount, DamageProps.nonCardUnpowered, owner.Creature);
                break;
            case "weak":
                if (target != null)
                    await PowerCmd.Apply<WeakPower>(context, target, action.Amount, owner.Creature, null);
                break;
            case "vulnerable":
                if (target != null)
                    await PowerCmd.Apply<VulnerablePower>(context, target, action.Amount, owner.Creature, null);
                break;
            case "poison":
                if (target != null)
                    await PowerCmd.Apply<PoisonPower>(context, target, action.Amount, owner.Creature, null);
                break;
            case "damage_all":
                foreach (var enemy in LivingEnemies(owner))
                    await CreatureCmd.Damage(context, enemy, action.Amount, DamageProps.nonCardUnpowered, owner.Creature);
                break;
            case "weak_all":
                foreach (var enemy in LivingEnemies(owner))
                    await PowerCmd.Apply<WeakPower>(context, enemy, action.Amount, owner.Creature, null);
                break;
            case "vulnerable_all":
                foreach (var enemy in LivingEnemies(owner))
                    await PowerCmd.Apply<VulnerablePower>(context, enemy, action.Amount, owner.Creature, null);
                break;
            case "poison_all":
                foreach (var enemy in LivingEnemies(owner))
                    await PowerCmd.Apply<PoisonPower>(context, enemy, action.Amount, owner.Creature, null);
                break;
            case "heal": await CreatureCmd.Heal(owner.Creature, action.Amount); break;
            case "gain_max_hp": await CreatureCmd.GainMaxHp(owner.Creature, action.Amount); break;
            case "lose_max_hp": await CreatureCmd.LoseMaxHp(context, owner.Creature, action.Amount, null); break;
            case "gold": await PlayerCmd.GainGold(action.Amount, owner); break;
            case "pay_gold":
                if (owner.Gold < action.Amount) throw new InvalidOperationException("Insufficient gold.");
                await PlayerCmd.LoseGold(action.Amount, owner, GoldLossType.Spent); break;
            case "lose_hp": await CreatureCmd.Damage(context, owner.Creature, action.Amount, DamageProps.nonCardHpLoss, (Creature)null!); break;
            case "grant_card":
                var card = RuntimeEntry.Cards.OfType<DefinedCard>().Single(c => c.ContentId == action.Content!.ContentId);
                await CardPileCmd.Add(owner.RunState.CreateCard(card, owner), PileType.Deck); break;
            case "grant_relic":
                var relic = RuntimeEntry.Relics.OfType<DefinedRelic>().Single(r => r.ContentId == action.Content!.ContentId);
                await RelicCmd.Obtain(relic.ToMutable(), owner); break;
            case "grant_potion":
                var potion = RuntimeEntry.Potions.OfType<DefinedPotion>().Single(p => p.ContentId == action.Content!.ContentId);
                await PotionCmd.TryToProcure(potion.ToMutable(), owner, -1); break;
            default: throw new InvalidDataException("Unsupported content action: " + action.Kind);
        }
    }
}
