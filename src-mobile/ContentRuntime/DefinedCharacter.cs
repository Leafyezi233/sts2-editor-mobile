using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Entities.Characters;
using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Entities.Creatures;
using STS2EditorMobile.Content;
namespace Sts2ContentRuntime;
public abstract class DefinedCharacter : CharacterModel
{
    public string ContentId { get; }
    public CharacterDefinition Definition => PackageData.Current.Characters.Single(c => c.CharacterId == ContentId);
    public CharacterModel BaseCharacter => ModelDb.AllCharacters.Single(c => c is not DefinedCharacter && c.GetType().Name == Definition.BaseCharacter);
    protected DefinedCharacter(string id) { ContentId = id; }
    public override bool IsPlayable => true;
    public override Color NameColor => BaseCharacter.NameColor;
    public override CharacterGender Gender => BaseCharacter.Gender;
    protected override CharacterModel UnlocksAfterRunAs => null!;
    public override int StartingHp => Definition.StartingHp;
    public override int StartingGold => Definition.StartingGold;
    public override int MaxEnergy => BaseCharacter.MaxEnergy;
    public override Color EnergyLabelOutlineColor => BaseCharacter.EnergyLabelOutlineColor;
    public override Color DialogueColor => BaseCharacter.DialogueColor;
    public override Color MapDrawingColor => BaseCharacter.MapDrawingColor;
    public override Color RemoteTargetingLineColor => BaseCharacter.RemoteTargetingLineColor;
    public override Color RemoteTargetingLineOutline => BaseCharacter.RemoteTargetingLineOutline;
    protected override IEnumerable<string> ExtraAssetPaths => (IEnumerable<string>)AccessTools.PropertyGetter(typeof(CharacterModel), "ExtraAssetPaths").Invoke(BaseCharacter, null)!;
    public override int BaseOrbSlotCount => BaseCharacter.BaseOrbSlotCount;
    public override bool ShouldAlwaysShowStarCounter => BaseCharacter.ShouldAlwaysShowStarCounter;
    public override CardPoolModel CardPool => PackageData.Current.HasCharacterPoolCards(ContentId)
        ? RuntimeEntry.CharacterPools.Single(p => p.ContentId == ContentId)
        : BaseCharacter.CardPool;
    public override RelicPoolModel RelicPool => BaseCharacter.RelicPool;
    public override PotionPoolModel PotionPool => BaseCharacter.PotionPool;
    public override IEnumerable<CardModel> StartingDeck => (Definition.UseBaseStartingDeck ? BaseCharacter.StartingDeck : Array.Empty<CardModel>())
        .Concat(Definition.StartingDeck.SelectMany(e => Enumerable.Repeat(RuntimeEntry.Cards.Cast<DefinedCard>().Single(c => c.ContentId == e.CardId), e.Count)));
    public override IReadOnlyList<RelicModel> StartingRelics => (Definition.UseBaseStartingRelics ? BaseCharacter.StartingRelics : Array.Empty<RelicModel>())
        .Concat(Definition.StartingRelics.Select(id => RuntimeEntry.Relics.Cast<DefinedRelic>().Single(r => r.ContentId == id))).ToArray();
    public override float AttackAnimDelay => BaseCharacter.AttackAnimDelay;
    public override float CastAnimDelay => BaseCharacter.CastAnimDelay;
    public override float PowerUpAnimDelay => BaseCharacter.PowerUpAnimDelay;
    public override List<string> GetArchitectAttackVfx() => BaseCharacter.GetArchitectAttackVfx();
    public override CreatureAnimator GenerateAnimator(MegaSprite sprite, Creature creature) => BaseCharacter.GenerateAnimator(sprite, creature);
    public override string CharacterSelectSfx => BaseCharacter.CharacterSelectSfx;
    public override string CharacterTransitionSfx => BaseCharacter.CharacterTransitionSfx;
    internal void MergeLocalization()
    {
        LocManager.Instance.GetTable("characters")?.MergeWith(new Dictionary<string,string> { [Id.Entry + ".title"] = Definition.Title, [Id.Entry + ".titleObject"] = Definition.Title });
        LocManager.Instance.GetTable("characters")?.MergeWith(new Dictionary<string,string> { [CharacterSelectTitle] = Definition.Title, [CharacterSelectDesc] = Definition.Description });
    }
}
public abstract class DefinedCharacterPool : CardPoolModel
{
    public string ContentId { get; }
    protected DefinedCharacterPool(string id) { ContentId = id; }
    private CharacterDefinition Definition => PackageData.Current.Characters.Single(c => c.CharacterId == ContentId);
    private CardPoolModel BasePool => ModelDb.AllCharacters.Single(c => c is not DefinedCharacter && c.GetType().Name == Definition.BaseCharacter).CardPool;
    public override string Title => Definition.Title;
    public override string EnergyColorName => BasePool.EnergyColorName;
    public override string CardFrameMaterialPath => BasePool.CardFrameMaterialPath;
    public override Color DeckEntryCardColor => BasePool.DeckEntryCardColor;
    public override Color EnergyOutlineColor => BasePool.EnergyOutlineColor;
    public override bool IsColorless => false;
    protected override CardModel[] GenerateAllCards() => RuntimeEntry.Cards.Cast<DefinedCard>().Where(c => PackageData.Find(c.ContentId).CharacterId == ContentId).Cast<CardModel>().ToArray();
}
[HarmonyPatch(typeof(ModelDb), "get_AllCharacters")]
internal static class DefinedCharactersPatch
{
    [HarmonyPostfix] static void Postfix(ref IEnumerable<CharacterModel> __result) => __result = __result.Concat(RuntimeEntry.Characters).DistinctBy(c => c.Id);
}
// Route private and nonvirtual resource getters on custom instances only. Never alias IDs or game assets globally.
[HarmonyPatch]
internal static class BorrowedCharacterPathsPatch
{
    static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[] {
        "VisualsPath", "IconTexturePath", "IconOutlineTexturePath", "IconPath", "EnergyCounterPath", "MerchantAnimPath", "RestSiteAnimPath",
        "ArmPointingTexturePath", "ArmRockTexturePath", "ArmPaperTexturePath", "ArmScissorsTexturePath", "CharacterSelectBg", "CharacterSelectIconPath", "CharacterSelectLockedIconPath", "CharacterSelectTransitionPath", "MapMarkerPath", "TrailPath",
        "AttackSfx", "CastSfx", "PowerUpSfx", "DeathSfx" }.Select(n => AccessTools.PropertyGetter(typeof(CharacterModel), n) ?? throw new MissingMemberException("CharacterModel." + n));
    [HarmonyPrefix] static bool Prefix(CharacterModel __instance, System.Reflection.MethodBase __originalMethod, ref string __result)
    {
        if (__instance is not DefinedCharacter c) return true;
        __result = (string)((System.Reflection.MethodInfo)__originalMethod).Invoke(c.BaseCharacter, null)!; return false;
    }
}
