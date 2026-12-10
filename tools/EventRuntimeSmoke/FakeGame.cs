// Test-defined ports for DefinedEvent. No game binaries, code, assets, dispatch,
// registration or persistence are used here.
global using SmokeFixture;

namespace SmokeFixture
{
    public sealed class FakePlayer
    {
        public int Gold { get; set; }
        public FakeCreature Creature { get; } = new();
        public List<string> Commands { get; } = new();
        public Func<string, Task>? BeforeCommand { get; set; }
    }
    public sealed class FakeCreature
    {
        public int CurrentHp { get; set; } = 20;
    }
}

namespace MegaCrit.Sts2.Core.Localization
{
    public sealed record LocString(string Table, string Key);
    public sealed class LocManager
    {
        public static LocManager Instance { get; } = new();
        public FakeLocTable? GetTable(string _) => null;
    }
    public sealed class FakeLocTable
    {
        public void MergeWith(Dictionary<string, string> _) { }
    }
}

namespace MegaCrit.Sts2.Core.HoverTips { public interface IHoverTip { } }
namespace MegaCrit.Sts2.Core.Runs
{
    public sealed record FakeAct(int Index);
    public interface IRunState { FakeAct Act { get; } }
}
namespace MegaCrit.Sts2.Core.GameActions.Multiplayer
{
    public sealed class ThrowingPlayerChoiceContext { }
}

namespace MegaCrit.Sts2.Core.Events
{
    using MegaCrit.Sts2.Core.HoverTips;
    using MegaCrit.Sts2.Core.Localization;
    using MegaCrit.Sts2.Core.Models;
    public sealed class EventOption
    {
        public EventOption(EventModel @event, Func<Task>? chosen, LocString title,
            LocString description, string id, IReadOnlyList<IHoverTip> tips)
        {
            Id = id;
            Callback = chosen;
        }
        public string Id { get; }
        public Func<Task>? Callback { get; }
    }
}

namespace MegaCrit.Sts2.Core.Models
{
    using MegaCrit.Sts2.Core.Events;
    using MegaCrit.Sts2.Core.Localization;
    using MegaCrit.Sts2.Core.Runs;

    public sealed record FakeId(string Entry);
    public abstract class EventModel
    {
        public FakeId Id { get; } = new("SMOKE_ONLY");
        public FakePlayer Owner { get; } = new();
        public LocString? CurrentText { get; private set; }
        public IReadOnlyList<EventOption> VisibleOptions { get; private set; } = Array.Empty<EventOption>();
        public bool Finished { get; private set; }

        public abstract LocString InitialDescription { get; }
        public abstract bool IsAllowed(IRunState runState);
        public virtual Task AfterEventStarted() => Task.CompletedTask;
        protected abstract IReadOnlyList<EventOption> GenerateInitialOptions();

        public async Task OpenForTest()
        {
            SetEventState(InitialDescription, GenerateInitialOptions());
            await AfterEventStarted();
        }

        protected void SetEventState(LocString text, IReadOnlyList<EventOption> options)
        {
            CurrentText = text;
            VisibleOptions = options;
        }

        protected void SetEventFinished(LocString text)
        {
            Finished = true;
            SetEventState(text, Array.Empty<EventOption>());
        }
    }
}

namespace Sts2ContentRuntime
{
    using MegaCrit.Sts2.Core.GameActions.Multiplayer;
    using STS2EditorMobile.Content;

    internal static class PackageData
    {
        public static ContentPackage Current { get; set; } = new();
    }

    internal static class ContentActions
    {
        // Deterministically pause or fail a simulated command without assuming
        // how the native game dispatches or resolves that command.
        public static async Task Execute(ContentAction action, FakePlayer owner, DefinedEvent _,
            ThrowingPlayerChoiceContext __)
        {
            owner.Commands.Add(action.Kind);
            if (owner.BeforeCommand != null) await owner.BeforeCommand(action.Kind);
            switch (action.Kind)
            {
                case "pay_gold": owner.Gold -= action.Amount; break;
                case "gold": owner.Gold += action.Amount; break;
                case "heal": owner.Creature.CurrentHp += action.Amount; break;
                default: throw new InvalidOperationException("Unexpected fake command " + action.Kind);
            }
        }
    }
}
