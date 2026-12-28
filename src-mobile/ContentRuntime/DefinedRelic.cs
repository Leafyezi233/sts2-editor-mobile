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
    private Dictionary<int, int> _triggerCounts = new();
    private bool _combatStartPending;
    private int _turnCount;
    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _triggerCounts = new Dictionary<int, int>(_triggerCounts);
    }
    public override RelicRarity Rarity => Enum.Parse<RelicRarity>(Definition.Rarity);
    public override bool IsAllowedInShops => Definition.AllowInShops;
    public override bool ShowCounter => Definition.Rules.Any(r => r.TriggerEveryNTurns != null);
    public override int DisplayAmount => ShowCounter ? _turnCount : 0;
    public override Task AfterObtained() => Trigger("obtained", new ThrowingPlayerChoiceContext());
    public override Task BeforeCombatStart()
    {
        _triggerCounts.Clear();
        _combatStartPending = true;
        _turnCount = 0;
        if (ShowCounter) InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }
    // Opening rules run at the first owner turn, with the real interactive choice context.
    public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext context, Player player)
    {
        if (player != Owner || !_combatStartPending) return;
        _combatStartPending = false; // Claim before await, including re-entrant hooks.
        await Trigger("combat_start", context);
    }
    public override async Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player)
    {
        if (player != Owner) return;
        _turnCount++;
        if (ShowCounter) InvokeDisplayAmountChanged();
        await Trigger("turn_start", context);
    }
    public override Task AfterCombatVictory(CombatRoom room) => Trigger("victory", new ThrowingPlayerChoiceContext());
    private async Task Trigger(string trigger, PlayerChoiceContext context)
    {
        if (Owner == null) return;
        for (int i = 0; i < Definition.Rules.Count; i++)
        {
            var rule = Definition.Rules[i];
            if (rule.Trigger != trigger) continue;
            int used = _triggerCounts.TryGetValue(i, out int c) ? c : 0;
            int? maxLimit = rule.MaxTriggersPerCombat ?? (rule.OncePerCombat ? 1 : null);
            if (maxLimit is int limit && used >= limit) continue;
            if (rule.TriggerEveryNTurns is int everyN && (_turnCount <= 0 || _turnCount % everyN != 0)) continue;
            if (rule.HealthPercentAtMost is int maxPct && Owner.Creature.CurrentHp * 100m > Owner.Creature.MaxHp * (decimal)maxPct) continue;
            if (rule.HealthPercentAtLeast is int minPct && Owner.Creature.CurrentHp * 100m < Owner.Creature.MaxHp * (decimal)minPct) continue;
            // Claim before awaiting: re-entrant hooks cannot grant the same limited rule twice.
            _triggerCounts[i] = used + 1;
            Flash();
            foreach (var action in rule.Effects) await ContentActions.Execute(action, Owner, this, context);
        }
    }
}
