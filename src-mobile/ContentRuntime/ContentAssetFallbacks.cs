using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Relics;

namespace Sts2ContentRuntime;

// Use resources already shipped with the user's game; do not redistribute game art.
// Custom imported assets are not implemented yet. These are explicit placeholder visuals.
[HarmonyPatch]
internal static class EventPortraitFallback
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(EventModel), "InitialPortraitPath");
    [HarmonyPrefix] static bool Prefix(EventModel __instance, ref string __result)
    {
        if (__instance is not DefinedEvent) return true;
        __result = (string)AccessTools.PropertyGetter(typeof(EventModel), "InitialPortraitPath").Invoke(ModelDb.Event<BrainLeech>(), null)!;
        return false;
    }
}
[HarmonyPatch]
internal static class RelicPackedIconFallback
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(RelicModel), "PackedIconPath");
    [HarmonyPrefix] static bool Prefix(RelicModel __instance, ref string __result)
    {
        if (__instance is not DefinedRelic) return true;
        __result = ModelDb.Relic<Anchor>().PackedIconPath; return false;
    }
}
[HarmonyPatch]
internal static class RelicOutlineFallback
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(RelicModel), "PackedIconOutlinePath");
    [HarmonyPrefix] static bool Prefix(RelicModel __instance, ref string __result)
    {
        if (__instance is not DefinedRelic) return true;
        __result = (string)AccessTools.PropertyGetter(typeof(RelicModel), "PackedIconOutlinePath").Invoke(ModelDb.Relic<Anchor>(), null)!; return false;
    }
}
[HarmonyPatch]
internal static class RelicBigIconFallback
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(RelicModel), "BigIconPath");
    [HarmonyPrefix] static bool Prefix(RelicModel __instance, ref string __result)
    {
        if (__instance is not DefinedRelic) return true;
        __result = (string)AccessTools.PropertyGetter(typeof(RelicModel), "BigIconPath").Invoke(ModelDb.Relic<Anchor>(), null)!; return false;
    }
}
