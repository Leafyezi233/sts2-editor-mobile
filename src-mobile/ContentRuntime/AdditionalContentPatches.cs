using HarmonyLib;
using MegaCrit.Sts2.Core.Models;

namespace Sts2ContentRuntime;

[HarmonyPatch(typeof(RelicPoolModel), "get_AllRelics")]
internal static class RelicsPatch
{
    [HarmonyPostfix] static void Postfix(RelicPoolModel __instance, ref IEnumerable<RelicModel> __result)
    {
        if (NativeTemplates.IsSharedRelicPool(__instance))
            __result = __result.Concat(RuntimeEntry.Relics).DistinctBy(r => r.Id);
    }
}
[HarmonyPatch(typeof(RelicPoolModel), "get_AllRelicIds")]
internal static class RelicIdsPatch
{
    [HarmonyPostfix] static void Postfix(RelicPoolModel __instance, ref HashSet<ModelId> __result)
    {
        if (NativeTemplates.IsSharedRelicPool(__instance))
            __result = __result.Concat(RuntimeEntry.Relics.Select(r => r.Id)).ToHashSet();
    }
}
[HarmonyPatch(typeof(ModelDb), "get_AllSharedEvents")]
internal static class SharedEventsPatch
{
    [HarmonyPostfix] static void Postfix(ref IEnumerable<EventModel> __result) =>
        __result = __result.Concat(RuntimeEntry.Events).DistinctBy(e => e.Id);
}
[HarmonyPatch(typeof(ModelDb), "get_AllEvents")]
internal static class AllEventsPatch
{
    [HarmonyPostfix] static void Postfix(ref IEnumerable<EventModel> __result) =>
        __result = __result.Concat(RuntimeEntry.Events).DistinctBy(e => e.Id);
}
[HarmonyPatch(typeof(PotionPoolModel), "get_AllPotions")]
internal static class PotionsPatch
{
    [HarmonyPostfix] static void Postfix(PotionPoolModel __instance, ref IEnumerable<PotionModel> __result)
    {
        if (NativeTemplates.IsSharedPotionPool(__instance))
            __result = __result.Concat(RuntimeEntry.Potions).DistinctBy(p => p.Id);
    }
}
[HarmonyPatch(typeof(PotionPoolModel), "get_AllPotionIds")]
internal static class PotionIdsPatch
{
    [HarmonyPostfix] static void Postfix(PotionPoolModel __instance, ref IEnumerable<ModelId> __result)
    {
        if (NativeTemplates.IsSharedPotionPool(__instance))
            __result = __result.Concat(RuntimeEntry.Potions.Select(p => p.Id)).Distinct();
    }
}
