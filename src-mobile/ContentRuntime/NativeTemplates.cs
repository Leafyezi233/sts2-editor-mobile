using MegaCrit.Sts2.Core.Models;

namespace Sts2ContentRuntime;

internal static class NativeTemplates
{
    static readonly System.Reflection.Assembly Game = typeof(AbstractModel).Assembly;

    internal static CharacterModel Character(string name) =>
        NativeTemplateSelector.Character(Game, ModelDb.AllCharacters, name);

    internal static CardPoolModel CharacterPool(string name) =>
        NativeTemplateSelector.CharacterPool(Game, new[] { Character(name).CardPool }, name);

    internal static CardPoolModel CardPool(string name) =>
        NativeTemplateSelector.CardPool(Game, ModelDb.AllCardPools, name);

    internal static bool IsSharedRelicPool(RelicPoolModel pool) =>
        NativeTemplateSelector.IsSharedRelicPool(Game, pool);

    internal static bool IsSharedPotionPool(PotionPoolModel pool) =>
        NativeTemplateSelector.IsSharedPotionPool(Game, pool);
}
