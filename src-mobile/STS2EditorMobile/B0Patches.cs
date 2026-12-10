using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;

namespace STS2EditorMobile;

// 让 TestCard 归属到一个卡池：CardModel.get_Pool() 会扫描各 CardPoolModel.AllCardIds 找归属池，
// 找不到就抛 InvalidProgramException。这里只把卡追加到它被指定的那一个池，避免污染其它角色池。
[HarmonyPatch]
internal static class B0PoolPatches
{
    [HarmonyPostfix]
    [HarmonyPatch(typeof(CardPoolModel), "get_AllCards")]
    private static void AllCards_Postfix(CardPoolModel __instance, ref IEnumerable<CardModel> __result)
    {
        var card = B0.Card; var pool = B0.Pool;
        if (card == null || pool == null) return;
        if (!SamePool(__instance, pool)) return;
        __result = __result.Concat(new[] { card }).DistinctBy(c => c.Id);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(CardPoolModel), "get_AllCardIds")]
    private static void AllCardIds_Postfix(CardPoolModel __instance, ref IEnumerable<ModelId> __result)
    {
        var card = B0.Card; var pool = B0.Pool;
        if (card == null || pool == null) return;
        if (!SamePool(__instance, pool)) return;
        __result = __result.Concat(new[] { card.Id }).Distinct();
    }

    static bool SamePool(CardPoolModel a, CardPoolModel b)
    {
        if (ReferenceEquals(a, b)) return true;
        try { return a != null && b != null && a.Id.Equals(b.Id); } catch { return false; }
    }
}
