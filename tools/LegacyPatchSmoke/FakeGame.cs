// Fakes let the actual production adapter and persistence run without game assemblies.
// They intentionally do not certify the STS2 ABI, scene hooks, or game behavior.
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;

namespace Godot
{
    public static class OS
    {
        public static string Root = "";
        public static string GetExecutablePath() => Path.Combine(Root, "fixture-game");
    }
}
namespace STS2EditorMobile
{
    public static class ModEntry
    {
        public static readonly List<string> Log = new();
        public static void Say(string text) => Log.Add(text);
    }
}
namespace MegaCrit.Sts2.Core.Entities.Cards
{
    public enum PileType { Hand }
}
namespace MegaCrit.Sts2.Core.Localization
{
    public sealed class LocTable
    {
        private readonly Dictionary<string, string> _translations = new();
        public void Add(string key, string value) => _translations.Add(key, value);
        public string Read(string key) => _translations[key];
    }
    public sealed record LocString(string LocTable, string LocEntryKey)
    {
        public string GetFormattedText() => GetRawText();
        public string GetRawText() => LocManager.Instance.GetTable(LocTable).Read(LocEntryKey);
    }
    public sealed class LocManager
    {
        public static LocManager Instance = new();
        public LocTable Table = new();
        public LocTable GetTable(string name) => Table;
    }
}
namespace MegaCrit.Sts2.Core.Localization.DynamicVars
{
    public sealed class DynamicVar
    {
        public string Name { get; init; } = "";
        public decimal BaseValue { get; set; }
    }
    public sealed class DynamicVarSet : Dictionary<string, DynamicVar> { }
}
namespace MegaCrit.Sts2.Core.Models
{
    public abstract class AbstractModel
    {
        public string Id { get; init; } = "";
        public string Title { get; init; } = "";
        public string? SharedDescriptionKey { get; init; }
        public LocString Description => new("fixture", SharedDescriptionKey ?? Id);
        public virtual DynamicVarSet DynamicVars => StoredVars;
        protected readonly DynamicVarSet StoredVars = new();
        public DynamicVar Var(string name) => StoredVars[name];
        protected AbstractModel() => StoredVars.Add("Value", new DynamicVar { Name = "Value", BaseValue = 5 });
    }
    public class CardModel : AbstractModel
    {
        public int CanonicalEnergyCost { get; private set; } = 1;
        public int Signals { get; private set; }
        public bool FailWhenCostChanges { get; set; }
        public void InvokeEnergyCostChanged()
        {
            Signals++;
            if (FailWhenCostChanges && CanonicalEnergyCost != 1) throw new InvalidOperationException("fixture setter failed");
        }
        public string GetDescriptionForPile(MegaCrit.Sts2.Core.Entities.Cards.PileType pile, object x) =>
            Description.GetRawText();
    }
    public class RelicModel : AbstractModel { }
    public class PotionModel : AbstractModel { }
    public sealed class TransientPotion : PotionModel
    {
        public override DynamicVarSet DynamicVars => new() { ["Value"] = new DynamicVar { Name = "Value", BaseValue = 5 } };
    }
    public class EventModel : AbstractModel { }
    public sealed class TransientEvent : EventModel
    {
        public override DynamicVarSet DynamicVars => new() { ["Value"] = new DynamicVar { Name = "Value", BaseValue = 5 } };
    }
    public class CharacterModel : AbstractModel { }
    public static class ModelDb
    {
        public static List<CardModel> AllCards = new();
        public static List<RelicModel> AllRelics = new();
        public static List<PotionModel> AllPotions = new();
        public static List<EventModel> AllEvents = new();
        public static List<CharacterModel> AllCharacters = new();
    }
}
