using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Sts2ContentRuntime;

// The runtime passes the assembly of AbstractModel, never the list item's assembly.
// No lookup by simple type name or CLR assignability is sufficient here: an external
// assembly can publish the same name (even the same namespace) or a subclass.
internal static class NativeTemplateSelector
{
    const string CharacterNamespace = "MegaCrit.Sts2.Core.Models.Characters.";
    const string CardPoolNamespace = "MegaCrit.Sts2.Core.Models.CardPools.";
    const string SharedRelicPool = "MegaCrit.Sts2.Core.Models.RelicPools.SharedRelicPool";
    const string SharedPotionPool = "MegaCrit.Sts2.Core.Models.PotionPools.SharedPotionPool";

    static bool IsCharacterTemplate(string name) => name is "Ironclad" or "Silent" or "Defect" or "Regent" or "Necrobinder";

    internal static T Character<T>(Assembly game, IEnumerable<T> candidates, string name) where T : class =>
        IsCharacterTemplate(name)
            ? Select(game, candidates, CharacterNamespace + name)
            : throw new ArgumentException("Unsupported native character template: " + name);

    internal static T CharacterPool<T>(Assembly game, IEnumerable<T> candidates, string characterName) where T : class =>
        IsCharacterTemplate(characterName)
            ? Select(game, candidates, CardPoolNamespace + characterName + "CardPool")
            : throw new ArgumentException("Unsupported native character template: " + characterName);

    internal static T CardPool<T>(Assembly game, IEnumerable<T> candidates, string name) where T : class => name switch
    {
        "IroncladCardPool" or "SilentCardPool" or "DefectCardPool" or "RegentCardPool" or "NecrobinderCardPool" or "ColorlessCardPool"
            => Select(game, candidates, CardPoolNamespace + name),
        _ => throw new ArgumentException("Unsupported native card pool: " + name)
    };

    internal static bool IsSharedRelicPool(Assembly game, object? candidate) =>
        candidate != null && candidate.GetType() == ExactType(game, SharedRelicPool);

    internal static bool IsSharedPotionPool(Assembly game, object? candidate) =>
        candidate != null && candidate.GetType() == ExactType(game, SharedPotionPool);

    internal static bool SameRuntimePoolType(object assigned, object candidate) => assigned.GetType() == candidate.GetType();

    static Type? ExactType(Assembly game, string fullName)
    {
        var type = game.GetType(fullName, throwOnError: false, ignoreCase: false);
        return type?.Assembly == game ? type : null;
    }

    static T Select<T>(Assembly game, IEnumerable<T> candidates, string fullName) where T : class
    {
        var exactType = ExactType(game, fullName);
        if (exactType == null)
            throw new InvalidOperationException("The game's native template type is unavailable: " + fullName);
        var matches = candidates.Where(candidate => candidate != null && candidate.GetType() == exactType)
            .Take(2).ToArray();
        return matches.Length == 1 ? matches[0]
            : throw new InvalidOperationException("Expected exactly one native template, found " +
                (matches.Length == 2 ? "at least two: " : "none: ") + fullName);
    }
}
