using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;

namespace STS2EditorMobile;

// The getter hooks are scoped to Player.CreateForNewRun, not selection, existing runs,
// save loading or any other caller. No CharacterModel object is written or registered.
internal static class StockIroncladStart
{
    const string HookId = "sts2.editormobile.stockironcladstart";
    const int Unset = -1;
    static int _hp = Unset, _gold = Unset;
    static bool _installed;
    [ThreadStatic] static CharacterModel? _newRunModel;

    internal static void Reset() { Volatile.Write(ref _hp, Unset); Volatile.Write(ref _gold, Unset); }

    static MethodInfo? VerifiedGetter(Type ironclad, string name)
    {
        var getter = ironclad.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        var method = getter?.GetMethod;
        return getter?.SetMethod == null && method is { IsVirtual: true } &&
            method.ReturnType == typeof(int) && method.GetParameters().Length == 0 &&
            method.GetBaseDefinition().DeclaringType == typeof(CharacterModel) ? method : null;
    }

    static HarmonyMethod Hook(string name) => new(typeof(StockIroncladStart).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!);

    internal static bool EnsureInstalled()
    {
        if (_installed) return StockPatchCapabilities.IsVerifiedRelease();
        if (!StockPatchCapabilities.IsVerifiedRelease()) return false;
        Harmony? harmony = null;
        MethodInfo? hp = null, gold = null, newRun = null;
        try
        {
            var game = StockPatchCapabilities.GameAssembly;
            var type = game.GetType(StockPatchCapabilities.Ironclad);
            var player = game.GetType("MegaCrit.Sts2.Core.Entities.Players.Player");
            if (type == null || type.BaseType != typeof(CharacterModel) || player == null) return false;
            hp = VerifiedGetter(type, nameof(CharacterModel.StartingHp));
            gold = VerifiedGetter(type, nameof(CharacterModel.StartingGold));
            newRun = player.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .SingleOrDefault(m =>
                {
                    if (m.Name != "CreateForNewRun" || m.ReturnType != player || m.IsGenericMethod) return false;
                    var args = m.GetParameters();
                    return args.Length == 3 && args[0].ParameterType == typeof(CharacterModel) &&
                        args[1].ParameterType.Assembly == game && args[1].ParameterType.FullName == "MegaCrit.Sts2.Core.Unlocks.UnlockState" &&
                        args[2].ParameterType == typeof(ulong);
                });
            if (hp == null || gold == null || newRun == null) return false;

            harmony = new Harmony(HookId);
            harmony.Patch(hp, postfix: Hook(nameof(AfterHp)));
            harmony.Patch(gold, postfix: Hook(nameof(AfterGold)));
            harmony.Patch(newRun, prefix: Hook(nameof(BeginNewRun)), finalizer: Hook(nameof(EndNewRun)));
            _installed = true;
            ModEntry.Say("PATCH Ironclad new-run stat hooks installed");
            return true;
        }
        catch (Exception e)
        {
            if (harmony != null)
                foreach (var method in new[] { newRun, gold, hp })
                    if (method != null)
                        try { harmony.Unpatch(method, HarmonyPatchType.All, HookId); } catch { }
            // Even if unpatch fails, _installed remains false and callbacks are inert.
            ModEntry.Say("PATCH Ironclad new-run hooks skipped: " + e.Message);
            return false;
        }
    }

    internal static bool AddFields(AbstractModel model, Dictionary<string, LegacyPatchPolicy.Field<decimal>> fields)
    {
        if (!_installed || !StockPatchCapabilities.IsVerifiedRelease() ||
            model is not CharacterModel character || !StockPatchCapabilities.IsExact(model, StockPatchCapabilities.Ironclad))
            return false;

        // Read the stock getters outside hook scope, then verify the known native defaults.
        // Use active override values only for transactional before/undo, never as defaults.
        var previous = _newRunModel;
        _newRunModel = null;
        try
        {
            if (character.StartingHp != 80 || character.StartingGold != 99) return false;
            var hp = Volatile.Read(ref _hp);
            var gold = Volatile.Read(ref _gold);
            fields.Add(StockPatchCapabilities.StartingHp, new(hp == Unset ? 80 : hp,
                value => Volatile.Write(ref _hp, (int)value), 1, 999));
            fields.Add(StockPatchCapabilities.StartingGold, new(gold == Unset ? 99 : gold,
                value => Volatile.Write(ref _gold, (int)value), 0, 9999));
            return true;
        }
        catch { return false; }
        finally { _newRunModel = previous; }
    }

    static void BeginNewRun(CharacterModel __0, out CharacterModel? __state)
    {
        __state = _newRunModel;
        _newRunModel = _installed && __0 != null && (Volatile.Read(ref _hp) != Unset || Volatile.Read(ref _gold) != Unset)
            && StockPatchCapabilities.IsExact(__0, StockPatchCapabilities.Ironclad) ? __0 : null;
    }

    static void EndNewRun(CharacterModel? __state) => _newRunModel = __state;

    static void AfterHp(CharacterModel __instance, ref int __result)
    {
        var value = Volatile.Read(ref _hp);
        if (_installed && _newRunModel != null && ReferenceEquals(_newRunModel, __instance) && value != Unset)
            __result = value;
    }

    static void AfterGold(CharacterModel __instance, ref int __result)
    {
        var value = Volatile.Read(ref _gold);
        if (_installed && _newRunModel != null && ReferenceEquals(_newRunModel, __instance) && value != Unset)
            __result = value;
    }
}
