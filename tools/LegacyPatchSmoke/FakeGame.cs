// Fakes let the actual production adapter and persistence run without game assemblies.
// They intentionally do not certify the STS2 ABI, scene hooks, or game behavior.
using System.Reflection;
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
    public class CharacterModel : AbstractModel
    {
        public virtual int StartingHp => 75;
        public virtual int StartingGold => 99;
    }
    public static class ModelDb
    {
        public static List<CardModel> AllCards = new();
        public static List<RelicModel> AllRelics = new();
        public static List<PotionModel> AllPotions = new();
        public static List<EventModel> AllEvents = new();
        public static List<CharacterModel> AllCharacters = new();
        public static string GetId(Type type) => type.Name switch
        {
            "Ironclad" => "CHARACTER.IRONCLAD", "BrainLeech" => "EVENT.BRAIN_LEECH",
            "DexterityPotion" => "POTION.DEXTERITY_POTION", "StrengthPotion" => "POTION.STRENGTH_POTION",
            _ => throw new KeyNotFoundException(type.Name)
        };
    }
}


namespace MegaCrit.Sts2.Core.Models.Characters
{
    using MegaCrit.Sts2.Core.Models;
    public class Ironclad : CharacterModel
    {
        public override int StartingHp => HarmonyLib.Harmony.Result(typeof(Ironclad).GetProperty(nameof(StartingHp))!.GetMethod!, this, 80);
        public override int StartingGold => HarmonyLib.Harmony.Result(typeof(Ironclad).GetProperty(nameof(StartingGold))!.GetMethod!, this, 99);
    }
}
namespace MegaCrit.Sts2.Core.Models.Potions
{
    using MegaCrit.Sts2.Core.Models;
    public class DexterityPotion : PotionModel
    {
        public bool Transient { get; init; }
        public DexterityPotion() => StoredVars.Add("DexterityPower", new DynamicVar { Name = "DexterityPower", BaseValue = 2 });
        public override DynamicVarSet DynamicVars => !Transient ? StoredVars : new() {
            ["DexterityPower"] = new DynamicVar { Name = "DexterityPower", BaseValue = 2 }
        };
    }
    public class StrengthPotion : PotionModel
    {
        public StrengthPotion() => StoredVars.Add("StrengthPower", new DynamicVar { Name = "StrengthPower", BaseValue = 2 });
    }
}
namespace MegaCrit.Sts2.Core.Models.Events
{
    using MegaCrit.Sts2.Core.Models;
    public class BrainLeech : EventModel
    {
        public BrainLeech()
        {
            StoredVars.Add("RipHpLoss", new DynamicVar { Name = "RipHpLoss", BaseValue = 5 });
            StoredVars.Add("FromCardChoiceCount", new DynamicVar { Name = "FromCardChoiceCount", BaseValue = 5 });
        }
    }
}
namespace MegaCrit.Sts2.Core.Debug
{
    public sealed class ReleaseInfoManager
    {
        public static ReleaseInfoManager? Instance { get; set; } = new();
        public FixtureRelease ReleaseInfo { get; } = new();
    }
    public sealed class FixtureRelease { public string? Version { get; set; } = "v0.114.0"; }
}
namespace MegaCrit.Sts2.Core.Unlocks
{
    public sealed class UnlockState { }
}
namespace MegaCrit.Sts2.Core.Entities.Players
{
    using MegaCrit.Sts2.Core.Models;
    using MegaCrit.Sts2.Core.Unlocks;
    public sealed record Player(int CurrentHp, int MaxHp, int Gold)
    {
        public static Player CreateForNewRun(CharacterModel model, UnlockState unlock, ulong seed)
        {
            var hooks = HarmonyLib.Harmony.Hooks(MethodBase.GetCurrentMethod()!);
            object?[] args = { model, null };
            hooks.Prefix?.Invoke(null, args);
            try
            {
                if (seed == ulong.MaxValue) throw new InvalidOperationException("Fixture new-run error");
                return new(model.StartingHp, model.StartingHp, model.StartingGold);
            }
            finally { hooks.Finalizer?.Invoke(null, [args[1]]); }
        }
    }
}
namespace HarmonyLib
{
    // Hook dispatch stub (not the real detouring mechanism).
    public enum HarmonyPatchType { All }
    public sealed record HarmonyMethod(MethodInfo Method);
    public sealed class Harmony
    {
        readonly string _owner;
        internal static bool FailInstallingFactory;
        static readonly Dictionary<MethodBase, (string Owner, MethodInfo? Prefix, MethodInfo? Postfix, MethodInfo? Finalizer)> Installed = new();
        public Harmony(string owner) => _owner = owner;
        public void Patch(MethodBase method, HarmonyMethod? prefix = null, HarmonyMethod? postfix = null, HarmonyMethod? finalizer = null)
        {
            if (FailInstallingFactory && method.Name == "CreateForNewRun") throw new InvalidOperationException("fixture Harmony patch failed");
            Installed.Add(method, (_owner, prefix?.Method, postfix?.Method, finalizer?.Method));
        }
        public void Unpatch(MethodBase method, HarmonyPatchType type, string id)
        {
            if (Installed.TryGetValue(method, out var p) && p.Owner == id) Installed.Remove(method);
        }
        internal static (string Owner, MethodInfo? Prefix, MethodInfo? Postfix, MethodInfo? Finalizer) Hooks(MethodBase method) =>
            Installed.GetValueOrDefault(method);
        internal static int Result(MethodBase method, object model, int value)
        {
            object?[] args = { model, value };
            Hooks(method).Postfix?.Invoke(null, args);
            return (int)args[1]!;
        }
    }
}
