#nullable enable
using System;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Models.Relics;

namespace Sts2ContentRuntime;

// String-path fallbacks keep built-in placeholder art working whenever no custom PNG is bound
// or when Godot queries resource paths before texture getters.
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
        __result = ModelDb.Relic<Anchor>().PackedIconPath;
        return false;
    }
}

[HarmonyPatch]
internal static class RelicOutlineFallback
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(RelicModel), "PackedIconOutlinePath");
    [HarmonyPrefix] static bool Prefix(RelicModel __instance, ref string __result)
    {
        if (__instance is not DefinedRelic) return true;
        __result = (string)AccessTools.PropertyGetter(typeof(RelicModel), "PackedIconOutlinePath").Invoke(ModelDb.Relic<Anchor>(), null)!;
        return false;
    }
}

[HarmonyPatch]
internal static class RelicBigIconFallback
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(RelicModel), "BigIconPath");
    [HarmonyPrefix] static bool Prefix(RelicModel __instance, ref string __result)
    {
        if (__instance is not DefinedRelic) return true;
        __result = (string)AccessTools.PropertyGetter(typeof(RelicModel), "BigIconPath").Invoke(ModelDb.Relic<Anchor>(), null)!;
        return false;
    }
}

// Custom embedded PNG texture overrides (verified against sts2.dll v0.114.0 Texture2D getters).
// If CustomArtAssetId is null or fails to decode, the original placeholder Texture2D remains untouched.
[HarmonyPatch]
internal static class CardPortraitCustomArtPatch
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(CardModel), "Portrait");
    [HarmonyPostfix] static void Postfix(CardModel __instance, ref Texture2D __result)
    {
        if (__instance is not DefinedCard card) return;
        var tex = ContentAssetLoader.LoadTexture(PackageData.Find(card.ContentId).CustomArtAssetId);
        if (tex != null) __result = tex;
    }
}

[HarmonyPatch]
internal static class CardBigPortraitCustomArtPatch
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(CardModel), "BigPortrait");
    [HarmonyPostfix] static void Postfix(CardModel __instance, ref Texture2D __result)
    {
        if (__instance is not DefinedCard card) return;
        var tex = ContentAssetLoader.LoadTexture(PackageData.Find(card.ContentId).CustomArtAssetId);
        if (tex != null) __result = tex;
    }
}

[HarmonyPatch]
internal static class RelicIconCustomArtPatch
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(RelicModel), "Icon");
    [HarmonyPostfix] static void Postfix(RelicModel __instance, ref Texture2D __result)
    {
        if (__instance is not DefinedRelic relic) return;
        var tex = ContentAssetLoader.LoadTexture(relic.Definition.CustomArtAssetId);
        if (tex != null) __result = tex;
    }
}

[HarmonyPatch]
internal static class RelicBigIconCustomArtPatch
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(RelicModel), "BigIcon");
    [HarmonyPostfix] static void Postfix(RelicModel __instance, ref Texture2D __result)
    {
        if (__instance is not DefinedRelic relic) return;
        var tex = ContentAssetLoader.LoadTexture(relic.Definition.CustomArtAssetId);
        if (tex != null) __result = tex;
    }
}

[HarmonyPatch]
internal static class EventPortraitCustomArtPatch
{
    static MethodBase TargetMethod() => AccessTools.Method(typeof(EventModel), "CreateInitialPortrait", Type.EmptyTypes);
    [HarmonyPostfix] static void Postfix(EventModel __instance, ref Texture2D __result)
    {
        if (__instance is not DefinedEvent ev) return;
        var tex = ContentAssetLoader.LoadTexture(ev.Definition.CustomArtAssetId);
        if (tex != null) __result = tex;
    }
}

[HarmonyPatch]
internal static class PotionPackedImageFallback
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(PotionModel), "PackedImagePath");
    [HarmonyPrefix] static bool Prefix(PotionModel __instance, ref string __result)
    {
        if (__instance is not DefinedPotion) return true;
        __result = (string)AccessTools.PropertyGetter(typeof(PotionModel), "PackedImagePath").Invoke(ModelDb.Potion<PoisonPotion>(), null)!;
        return false;
    }
}

[HarmonyPatch]
internal static class PotionPackedOutlineFallback
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(PotionModel), "PackedOutlinePath");
    [HarmonyPrefix] static bool Prefix(PotionModel __instance, ref string __result)
    {
        if (__instance is not DefinedPotion) return true;
        __result = (string)AccessTools.PropertyGetter(typeof(PotionModel), "PackedOutlinePath").Invoke(ModelDb.Potion<PoisonPotion>(), null)!;
        return false;
    }
}

[HarmonyPatch]
internal static class PotionImageCustomArtPatch
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(PotionModel), "Image");
    [HarmonyPostfix] static void Postfix(PotionModel __instance, ref Texture2D __result)
    {
        if (__instance is not DefinedPotion potion) return;
        var tex = ContentAssetLoader.LoadTexture(potion.Definition.CustomArtAssetId);
        if (tex != null) __result = tex;
    }
}

[HarmonyPatch]
internal static class PotionLargeImageCustomArtPatch
{
    static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(PotionModel), "LargeImage");
    [HarmonyPostfix] static void Postfix(PotionModel __instance, ref Texture2D __result)
    {
        if (__instance is not DefinedPotion potion) return;
        var tex = ContentAssetLoader.LoadTexture(potion.Definition.CustomArtAssetId);
        if (tex != null) __result = tex;
    }
}
