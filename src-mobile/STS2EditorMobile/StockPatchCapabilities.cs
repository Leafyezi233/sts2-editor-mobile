using System;
using System.Reflection;
using MegaCrit.Sts2.Core.Models;

namespace STS2EditorMobile;

// Native-consumer evidence is specific to the verified official 0.114.0 game API.
internal static class StockPatchCapabilities
{
    internal const string Ironclad = "MegaCrit.Sts2.Core.Models.Characters.Ironclad";
    internal const string BrainLeech = "MegaCrit.Sts2.Core.Models.Events.BrainLeech";
    internal const string DexterityPotion = "MegaCrit.Sts2.Core.Models.Potions.DexterityPotion";
    internal const string StrengthPotion = "MegaCrit.Sts2.Core.Models.Potions.StrengthPotion";
    internal const string StartingHp = "character.startingHp";
    internal const string StartingGold = "character.startingGold";

    internal static Assembly GameAssembly => typeof(CardModel).Assembly;

    static object? ReadMember(Type type, string name, object? instance)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        return type.GetProperty(name, flags)?.GetValue(instance) ?? type.GetField(name, flags)?.GetValue(instance);
    }

    internal static bool IsVerifiedRelease()
    {
        try
        {
            var managerType = GameAssembly.GetType("MegaCrit.Sts2.Core.Debug.ReleaseInfoManager");
            var manager = managerType == null ? null : ReadMember(managerType, "Instance", null);
            var info = manager == null ? null : ReadMember(manager.GetType(), "ReleaseInfo", manager);
            var version = info == null ? null : ReadMember(info.GetType(), "Version", info)?.ToString();
            if (version == null) return false;
            return (version.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? version.Substring(1) : version) == "0.114.0";
        }
        catch { return false; }
    }

    internal static bool IsExact(AbstractModel model, string typeName)
    {
        try
        {
            var exact = GameAssembly.GetType(typeName);
            return exact != null && model.GetType() == exact &&
                string.Equals(Patches.IdOf(model), ModelDb.GetId(exact).ToString(), StringComparison.Ordinal) &&
                !string.IsNullOrEmpty(Patches.IdOf(model));
        }
        catch { return false; }
    }

    internal sealed record Rule(string Name, decimal Min, decimal Max);
    static readonly Rule[] Dexterity = { new("DexterityPower", 1, 99) };
    static readonly Rule[] Strength = { new("StrengthPower", 1, 99) };
    static readonly Rule[] Leech = { new("RipHpLoss", 0, 999), new("FromCardChoiceCount", 1, 5) };

    internal static Rule[] NativeVariables(string kind, AbstractModel model)
    {
        if (!IsVerifiedRelease()) return Array.Empty<Rule>();
        if (kind == "potion" && model is PotionModel)
        {
            if (IsExact(model, DexterityPotion)) return Dexterity;
            if (IsExact(model, StrengthPotion)) return Strength;
        }
        if (kind == "event" && model is EventModel && IsExact(model, BrainLeech)) return Leech;
        return Array.Empty<Rule>();
    }
}
