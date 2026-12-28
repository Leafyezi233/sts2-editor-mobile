using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
namespace Sts2ContentRuntime;
[ModInitializer(nameof(Init))]
public static class RuntimeEntry
{
    internal static readonly List<CardModel> Cards = new();
    internal static readonly List<RelicModel> Relics = new();
    internal static readonly List<EventModel> Events = new();
    internal static readonly List<PotionModel> Potions = new();
    internal static readonly List<DefinedCharacter> Characters = new();
    internal static readonly List<DefinedCharacterPool> CharacterPools = new();
    internal static readonly Dictionary<ModelId, CardPoolModel> Pools = new();
    internal static IEnumerable<CardModel> CardsFor(CardPoolModel pool) => Cards.Where(c => Pools.TryGetValue(c.Id, out var assigned) &&
        NativeTemplateSelector.SameRuntimePoolType(assigned, pool) && assigned.Id.Equals(pool.Id));
    private static bool _registering;
    public static void Init() => new Harmony("sts2.content." + PackageData.Current.PackageId).PatchAll(typeof(RuntimeEntry).Assembly);
    internal static void Register()
    {
        if (_registering) return;
        _registering = true;
        try
        {
            // Constructors assign stable ModelIds; native InitIds runs only after the serialization cache is ready.
            foreach (var type in typeof(RuntimeEntry).Assembly.GetTypes().Where(t => !t.IsAbstract &&
                (typeof(DefinedCard).IsAssignableFrom(t) || typeof(DefinedRelic).IsAssignableFrom(t) || typeof(DefinedEvent).IsAssignableFrom(t) || typeof(DefinedPotion).IsAssignableFrom(t) || typeof(DefinedCharacter).IsAssignableFrom(t) || typeof(DefinedCharacterPool).IsAssignableFrom(t))).OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                ModelDb.Inject(type);
                var model = ModelDb.GetById<AbstractModel>(ModelDb.GetId(type));
                switch (model)
                {
                    case DefinedCard c when !Cards.Contains(c): Cards.Add(c); break;
                    case DefinedRelic r when !Relics.Contains(r): Relics.Add(r); break;
                    case DefinedEvent e when !Events.Contains(e): Events.Add(e); break;
                    case DefinedPotion p when !Potions.Contains(p): Potions.Add(p); break;
                    case DefinedCharacter c when !Characters.Contains(c): Characters.Add(c); break;
                    case DefinedCharacterPool p when !CharacterPools.Contains(p): CharacterPools.Add(p); break;
                }
            }
            var field = typeof(CardModel).GetField("_pool", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingFieldException("CardModel._pool");
            foreach (var card in Cards.Cast<DefinedCard>())
            {
                var definition = PackageData.Find(card.ContentId);
                CardPoolModel pool = definition.CharacterId != null ? CharacterPools.Single(p => p.ContentId == definition.CharacterId)
                    : NativeTemplates.CardPool(definition.Pool);
                field.SetValue(card, pool); Pools[card.Id] = pool;
            }
        }
        catch (Exception e) { Console.WriteLine("[Sts2Content " + PackageData.Current.PackageId + "] registration failed: " + e); throw; }
        finally { _registering = false; }
    }
    internal static void MergeLocalization()
    {
        foreach (var card in Cards.Cast<DefinedCard>())
        {
            var title = card.TitleLocString; var desc = card.Description;
            LocManager.Instance.GetTable(title.LocTable)?.MergeWith(new Dictionary<string,string> { [title.LocEntryKey] = card.Title });
            LocManager.Instance.GetTable(desc.LocTable)?.MergeWith(new Dictionary<string,string> { [desc.LocEntryKey] = card.DescriptionText });
        }
        foreach (var relic in Relics.Cast<DefinedRelic>())
            LocManager.Instance.GetTable("relics")?.MergeWith(new Dictionary<string,string> {
                [relic.Id.Entry + ".title"] = relic.Definition.Title, [relic.Id.Entry + ".description"] = relic.Definition.Description, [relic.Id.Entry + ".flavor"] = relic.Definition.Flavor });
        foreach (var ev in Events.Cast<DefinedEvent>()) ev.MergeLocalization();
        foreach (var potion in Potions.Cast<DefinedPotion>())
            LocManager.Instance.GetTable("potions")?.MergeWith(new Dictionary<string,string> {
                [potion.Id.Entry + ".title"] = potion.Definition.Title, [potion.Id.Entry + ".description"] = potion.Definition.Description });
        foreach (var character in Characters) character.MergeLocalization();
    }
}
[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.Init))]
internal static class ModelInitPatch { [HarmonyPostfix] static void Postfix() => RuntimeEntry.Register(); }
[HarmonyPatch(typeof(ModelIdSerializationCache), nameof(ModelIdSerializationCache.Init))]
internal static class CacheInitPatch { [HarmonyPrefix] static void Prefix() => RuntimeEntry.Register(); }
[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.Preload))]
internal static class PreloadPatch { [HarmonyPostfix] static void Postfix() => RuntimeEntry.MergeLocalization(); }
[HarmonyPatch(typeof(LocManager), nameof(LocManager.SetLanguage), new[] { typeof(string) })]
internal static class ContentLocalePatch { [HarmonyPostfix] static void Postfix() => RuntimeEntry.MergeLocalization(); }
[HarmonyPatch(typeof(CardPoolModel), "get_AllCards")]
internal static class CardsPatch
{
    [HarmonyPostfix] static void Postfix(CardPoolModel __instance, ref IEnumerable<CardModel> __result)
    {
        __result = __result.Concat(RuntimeEntry.CardsFor(__instance)).DistinctBy(c => c.Id);
    }
}
[HarmonyPatch(typeof(CardPoolModel), "get_AllCardIds")]
internal static class CardIdsPatch
{
    [HarmonyPostfix] static void Postfix(CardPoolModel __instance, ref IEnumerable<ModelId> __result)
    {
        __result = __result.Concat(RuntimeEntry.CardsFor(__instance).Select(c => c.Id)).Distinct();
    }
}