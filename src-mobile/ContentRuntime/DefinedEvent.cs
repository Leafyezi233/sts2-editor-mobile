using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using STS2EditorMobile.Content;

namespace Sts2ContentRuntime;

public abstract class DefinedEvent : EventModel
{
    public string ContentId { get; }
    public EventDefinition Definition => PackageData.Current.Events.Single(e => e.EventId == ContentId);
    private string? _page;
    private bool _busy;
    private bool _failed;
    protected DefinedEvent(string id) { ContentId = id; }
    private EventPageDefinition Page(string id) => Definition.Pages.Single(p => p.PageId == id);
    private LocString Text(string suffix) => new("events", Id.Entry + ".content." + suffix);
    public override LocString InitialDescription => Text("page." + Definition.InitialPageId);
    public override bool IsAllowed(IRunState runState) => Definition.Acts.Contains(runState.Act.Index + 1);
    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        _page = Definition.InitialPageId; _busy = false; _failed = false;
        return Options(Page(_page));
    }
    public override Task AfterEventStarted()
    {
        if (Page(Definition.InitialPageId).IsEnd) SetEventFinished(InitialDescription);
        return Task.CompletedTask;
    }
    private IReadOnlyList<EventOption> Options(EventPageDefinition page) => page.Options.Select(option =>
    {
        string key = "option." + page.PageId + "." + option.OptionId;
        var owner = Owner;
        // The native constructor treats a null callback as a locked option.
        Func<Task>? chosen = owner is not null && owner.Gold >= option.RequiredGold ? () => Choose(page, option) : null;
        return new EventOption(this, chosen, Text(key + ".title"), Text(key + ".description"), Id.Entry + ".content." + key, Array.Empty<IHoverTip>());
    }).ToArray();
    private async Task Choose(EventPageDefinition page, EventOptionDefinition option)
    {
        // Stale callbacks, double taps, and an earlier partial failure may not replay rewards.
        var owner = Owner;
        if (owner is null || _busy || _failed || _page != page.PageId) return;
        if (owner.Gold < option.RequiredGold) { SetEventState(Text("page." + page.PageId), Options(page)); return; }
        _busy = true;
        try
        {
            foreach (var action in option.Effects)
            {
                await ContentActions.Execute(action, owner, this, new ThrowingPlayerChoiceContext());
                if (owner.Creature.CurrentHp <= 0) { _page = null; SetEventFinished(Text("page." + page.PageId)); return; }
            }
            if (option.EndEvent) { _page = null; SetEventFinished(Text("page." + page.PageId)); return; }
            var next = Page(option.NextPageId); _page = next.PageId;
            if (next.IsEnd) SetEventFinished(Text("page." + next.PageId));
            else SetEventState(Text("page." + next.PageId), Options(next));
        }
        catch (Exception error)
        {
            // Commands are not transactional. Never offer a retry after a partial grant.
            _failed = true; _page = null;
            Console.WriteLine("[Sts2Content] event failed; rewards will not be replayed: " + error);
            SetEventFinished(Text("page." + page.PageId));
        }
        finally { _busy = false; }
    }
    internal void MergeLocalization()
    {
        var entries = new Dictionary<string,string> { [Id.Entry + ".title"] = Definition.Title };
        foreach (var page in Definition.Pages)
        {
            entries[Id.Entry + ".content.page." + page.PageId] = page.Text;
            foreach (var option in page.Options)
            {
                string key = Id.Entry + ".content.option." + page.PageId + "." + option.OptionId;
                entries[key + ".title"] = option.Title;
                entries[key + ".description"] = option.Description + (option.RequiredGold > 0 ? "（需要金币 " + option.RequiredGold + "）" : "");
            }
        }
        LocManager.Instance.GetTable("events")?.MergeWith(entries);
    }
}
