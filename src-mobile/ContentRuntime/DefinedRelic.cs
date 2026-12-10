using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using STS2EditorMobile.Content;

namespace Sts2ContentRuntime;

public abstract class DefinedRelic : RelicModel
{
    public string ContentId { get; }
    public RelicDefinition Definition => PackageData.Current.Relics.Single(r => r.RelicId == ContentId);
    protected DefinedRelic(string id) { ContentId = id; }
    private HashSet<int> _used = new();
    private bool _combatStartPending;
    protected override void DeepCloneFields() { base.DeepCloneFields(); _used = new HashSet<int>(_used); }
    public override RelicRarity Rarity => Enum.Parse<RelicRarity>(Definition.Rarity);
    public override bool IsAllowedInShops => Definition.AllowInShops;
    public override Task AfterObtained() => Trigger("obtained", new ThrowingPlayerChoiceContext());
    public override Task BeforeCombatStart()
    {
        _used.Clear();
        _combatStartPending = true;
        return Task.CompletedTask;
    }
    // Opening rules run at the first owner turn, with the real interactive choice context.
    public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || !_combatStartPending) return;
        _combatStartPending = false; // Claim before await, including re-entrant hooks.
        await Trigger("combat_start", context);
    }
    public override Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player) =>
        player == Owner ? Trigger("turn_start", context) : Task.CompletedTask;
    public override Task AfterCombatVictory(CombatRoom room) => Trigger("victory", new ThrowingPlayerChoiceContext());
    private async Task Trigger(string trigger, PlayerChoiceContext context)
    {
        if (Owner == null) return;
        for (int i = 0; i < Definition.Rules.Count; i++)
        {
            var rule = Definition.Rules[i];
            if (rule.Trigger != trigger || (rule.OncePerCombat && _used.Contains(i))) continue;
            if (rule.HealthPercentAtMost is int percent && Owner.Creature.CurrentHp * 100m > Owner.Creature.MaxHp * (decimal)percent) continue;
            // Claim before awaiting: re-entrant hooks cannot grant the same limited rule twice.
            if (rule.OncePerCombat) _used.Add(i);
            foreach (var action in rule.Effects) await ContentActions.Execute(action, Owner, this, context);
        }
    }
}
