using MegaCrit.Sts2.Core.Events;
using STS2EditorMobile.Content;
using Sts2ContentRuntime;

static void Check(bool ok, string label)
{
    if (!ok) throw new InvalidOperationException(label);
    Console.WriteLine("PASS " + label);
}

static async Task<SmokeEvent> Open(int gold, Action<EventDefinition>? configure = null)
{
    var definition = EventExample.Create("smoke_story");
    configure?.Invoke(definition);
    PackageData.Current = new()
    {
        SchemaVersion = 3,
        PackageId = "smoke_pack",
        Name = "Fake runtime fixture",
        Events = new() { definition }
    };
    PackageData.Current.Validate();
    var runtime = new SmokeEvent();
    runtime.Owner.Gold = gold;
    await runtime.OpenForTest();
    return runtime;
}

static EventOption Option(SmokeEvent e, string id) => e.VisibleOptions.Single(o => o.Id.EndsWith("." + id, StringComparison.Ordinal));
static Func<Task> Callback(SmokeEvent e, string id) => Option(e, id).Callback ?? throw new InvalidOperationException("Locked: " + id);
static bool Page(SmokeEvent e, string id) => e.CurrentText?.Key == "SMOKE_ONLY.content.page." + id;

var paid = await Open(25);
var staleStart = Callback(paid, "help");
await Callback(paid, "buy_soup")();
Check(paid.Owner.Gold == 10 && paid.Owner.Creature.CurrentHp == 28 &&
    paid.Owner.Commands.SequenceEqual(new[] { "pay_gold", "heal" }) && Page(paid, "rest") && !paid.Finished,
    "paid route debits 15, heals 8 and moves to rest");
await staleStart();
Check(paid.Owner.Gold == 10 && paid.Owner.Commands.Count == 2 && Page(paid, "rest"),
    "old start-page callback cannot execute after moving to rest");
await Callback(paid, "head_out")();
Check(paid.Finished && Page(paid, "road") && paid.VisibleOptions.Count == 0, "paid route terminates on road page");

var free = await Open(0);
Check(Option(free, "buy_soup").Callback == null && Option(free, "help").Callback != null,
    "insufficient starting gold disables paid option but not free option");
await Callback(free, "help")();
Check(free.Owner.Gold == 6 && free.Owner.Creature.CurrentHp == 20 &&
    free.Owner.Commands.SequenceEqual(new[] { "gold" }) && Page(free, "yard") && !free.Finished,
    "free route adds 6 and moves to yard");
await Callback(free, "head_out")();
Check(free.Finished && Page(free, "road") && free.VisibleOptions.Count == 0, "free route terminates on road page");

var recheck = await Open(15);
var oldPaid = Callback(recheck, "buy_soup");
recheck.Owner.Gold = 14;
await oldPaid();
Check(recheck.Owner.Gold == 14 && recheck.Owner.Commands.Count == 0 && !recheck.Finished &&
    Page(recheck, "start") && Option(recheck, "buy_soup").Callback == null,
    "gold is rechecked at click; refreshing current page now locks the option");

var overlap = await Open(0);
var inCommand = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
overlap.Owner.BeforeCommand = _ => { inCommand.TrySetResult(); return resume.Task; };
var click = Callback(overlap, "help");
var first = click();
await inCommand.Task.WaitAsync(TimeSpan.FromSeconds(3));
var second = click();
bool secondReturnedBeforeResume = second.IsCompletedSuccessfully;
resume.SetResult();
await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(3));
Check(secondReturnedBeforeResume && overlap.Owner.Gold == 6 && overlap.Owner.Commands.SequenceEqual(new[] { "gold" }) &&
    Page(overlap, "yard"), "overlapping duplicate callbacks cannot duplicate reward");

var failed = await Open(0, eventDefinition =>
    eventDefinition.Pages[0].Options.Single(o => o.OptionId == "help").Effects.Add(new() { Kind = "heal", Amount = 1 }));
failed.Owner.BeforeCommand = kind => kind == "heal"
    ? Task.FromException(new InvalidOperationException("fixture injected command failure"))
    : Task.CompletedTask;
var retry = Callback(failed, "help");
await retry();
Check(failed.Finished && Page(failed, "start") && failed.Owner.Gold == 6 && failed.Owner.Creature.CurrentHp == 20 &&
    failed.Owner.Commands.SequenceEqual(new[] { "gold", "heal" }) && failed.VisibleOptions.Count == 0,
    "partial failure finishes instead of offering a retry");
await retry();
Check(failed.Owner.Gold == 6 && failed.Owner.Commands.Count == 2,
    "retained failed-option callback cannot replay the already applied reward");

var leave = await Open(0);
var freeAfterLeave = Callback(leave, "help");
await Callback(leave, "leave")();
await freeAfterLeave();
Check(leave.Finished && Page(leave, "start") && leave.Owner.Gold == 0 && leave.Owner.Commands.Count == 0,
    "direct exit is free and prior callbacks are stale");

var endsImmediately = await Open(0, eventDefinition =>
{
    eventDefinition.InitialPageId = "road";
    eventDefinition.Pages.RemoveAll(page => page.PageId != "road");
});
Check(endsImmediately.Finished && Page(endsImmediately, "road") && endsImmediately.VisibleOptions.Count == 0,
    "terminal initial page finishes immediately");

Console.WriteLine("Production DefinedEvent state transitions with fake game ports only. No game or Godot loaded.");

sealed class SmokeEvent : DefinedEvent
{
    public SmokeEvent() : base("smoke_story") { }
}
