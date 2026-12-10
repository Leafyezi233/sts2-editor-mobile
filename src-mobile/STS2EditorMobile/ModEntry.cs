using System;
using System.Linq;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
#if STS2_B0_DIAGNOSTIC
using MegaCrit.Sts2.Core.Combat;
#endif
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
#if STS2_B0_DIAGNOSTIC
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
#endif

namespace STS2EditorMobile;

[ModInitializer(nameof(Init))]
public static class ModEntry
{
    public const string LogTag = "[STS2EM]";

    public static void Init()
    {
        try
        {
            var harmony = new Harmony("sts2.editormobile");
            harmony.PatchAll(typeof(ModEntry).Assembly);
            Say("mod loaded, harmony patched OK");

#if STS2_B0_DIAGNOSTIC
            // Combat entry is a plain C# event (not a patchable method), so subscribe instead of patching.
            try
            {
                CombatManager.Instance.CombatBegan += JournalDevice.OnCombatBegin;
                Say("DEVICE subscribed CombatManager.CombatBegan");
                RunManager.Instance.RunStarted += B0.OnRunStarted;
                Say("DEVICE subscribed RunManager.RunStarted");
            }
            catch (Exception he) { Say("DEVICE subscribe failed: " + he.Message); }
#endif
        }
        catch (Exception e)
        {
            Say("INIT FAILED: " + e);
        }
    }

    public static void Say(string msg)
    {
        try { Log.Info(LogTag + " " + msg, 0); } catch { }
        try { GD.Print(LogTag + " " + msg); } catch { }
        Console.WriteLine(LogTag + " " + msg);
    }
}

/// <summary>Read-only content probe: proves we can enumerate v0.111 content from a mod.</summary>
public static class Probe
{
    public static void Report(string when)
    {
        try
        {
            int cards = SafeCount(() => ModelDb.AllCards);
            int relics = SafeCount(() => ModelDb.AllRelics);
            int potions = SafeCount(() => ModelDb.AllPotions);
            int events = SafeCount(() => ModelDb.AllEvents);
            int enchants = SafeCount(() => ModelDb.DebugEnchantments);
            int afflictions = SafeCount(() => ModelDb.DebugAfflictions);
            int powers = SafeCount(() => ModelDb.AllPowers);
            int chars = SafeCount(() => ModelDb.AllCharacters);
            int monsters = SafeCount(() => ModelDb.Monsters);
            int encounters = SafeCount(() => ModelDb.AllEncounters);
            int acts = SafeCount(() => ModelDb.Acts);
            ModEntry.Say($"CONTENT[{when}] cards={cards} relics={relics} potions={potions} events={events} " +
                         $"enchantments={enchants} afflictions={afflictions} powers={powers} characters={chars} " +
                         $"monsters={monsters} encounters={encounters} acts={acts}");
            try
            {
                var sample = ModelDb.AllCards?.Take(8).Select(c => Patches.IdOf(c) + "/" + c.Title);
                ModEntry.Say("IDS " + string.Join(" | ", sample ?? Enumerable.Empty<string>()));
            }
            catch { }
        }
        catch (Exception e)
        {
            ModEntry.Say($"PROBE FAILED[{when}]: {e.GetType().Name}: {e.Message}");
        }
    }

    static int SafeCount<T>(Func<System.Collections.Generic.IEnumerable<T>> f)
    {
        try { var e = f(); return e == null ? -1 : e.Count(); }
        catch { return -2; }
    }
}

[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.Init))]
public static class PatchModelDbInit
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        ModEntry.Say("hook: ModelDb.Init done");
        Probe.Report("after-init");
        StockIroncladStart.EnsureInstalled();
        try { Patches.Apply(Patches.Load()); }
        catch (Exception e) { ModEntry.Say("patch stage failed: " + e.Message); }
#if STS2_B0_DIAGNOSTIC
        try { B0.Register(); }
        catch (Exception e) { ModEntry.Say("B0 register stage failed: " + e.Message); }
#endif
    }
}

[HarmonyPatch(typeof(NMainMenu), nameof(NMainMenu._Ready), new Type[0])]
public static class PatchMainMenuReady
{
    [HarmonyPostfix]
    public static void Postfix(NMainMenu __instance)
    {
        ModEntry.Say("hook: NMainMenu._Ready");
        EditorUi.AttachToMainMenu(__instance);
    }
}

#if STS2_B0_DIAGNOSTIC
[HarmonyPatch(typeof(ModelIdSerializationCache), nameof(ModelIdSerializationCache.Init))]
public static class PatchModelIdCacheInit
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        ModEntry.Say("hook: ModelIdSerializationCache.Init done");
        try { B0.Register(); }
        catch (Exception e) { ModEntry.Say("B0 register after cache init failed: " + e.Message); }
    }
}
#endif

[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.Preload), new Type[0])]
public static class PatchModelDbPreload
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        ModEntry.Say("hook: ModelDb.Preload done");
        Probe.Report("after-preload");
    }
}
