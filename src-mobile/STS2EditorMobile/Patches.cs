using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;

namespace STS2EditorMobile;

public sealed class Entry
{
    public string Kind = "card";
    public string Id = "";
    public string Title = "";
    public bool IsOriginal;
    public bool ConflictingId;
    public AbstractModel? Model;
}

/// <summary>
/// Applies a declarative JSON patch file onto the canonical models, so numbers can be
/// edited on-device without compiling anything. This is the mobile editor's write path.
/// </summary>
public static class Patches
{
    static readonly FieldInfo? CostField =
        typeof(CardModel).GetField("<CanonicalEnergyCost>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);

    static readonly FieldInfo? CanonicalCostField = CostField;

    static readonly Regex Placeholder = new(@"\{([A-Za-z0-9_]+):[^}]*\}", RegexOptions.Compiled);

    public static string PatchDir
    {
        get
        {
            try
            {
                var exeDir = Path.GetDirectoryName(OS.GetExecutablePath()) ?? ".";
                return Path.Combine(exeDir, "mods", "STS2EditorMobile");
            }
            catch { return "mods/STS2EditorMobile"; }
        }
    }

    public static string PatchPath => Path.Combine(PatchDir, "patches.json");

    static readonly JsonSerializerOptions FileOptions = new()
    {
        PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true, WriteIndented = true
    };
    static void ValidateFile(PatchFile pf)
    {
        if (pf.format != "sts2em-patches/1" || pf.cards == null || pf.archivedPatches == null || pf.cards.Any(c => c == null || c.vars == null || string.IsNullOrWhiteSpace(c.id)))
            throw new InvalidDataException("补丁格式无效；已停止操作，原文件保留。");
    }
    public static PatchFile Load() => SafeJsonFile.Load(PatchPath, () => new PatchFile(), FileOptions, ValidateFile);
    public static void Save(PatchFile pf)
    {
        SafeJsonFile.Save(PatchPath, pf, FileOptions, ValidateFile);
        ModEntry.Say("PATCH saved " + pf.cards.Count + " entries -> " + PatchPath);
    }

    // ---------- generic model access (cards, relics, potions, events share DynamicVars) ----------

    static PropertyInfo? PropOf(object model, string name)
    {
        try
        {
            return model.GetType().GetProperty(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
        catch { return null; }
    }

    public static DynamicVarSet? VarSetOf(object model)
    {
        try { return PropOf(model, "DynamicVars")?.GetValue(model) as DynamicVarSet; } catch { return null; }
    }

    public static IEnumerable<DynamicVar> CanonicalVarsOf(object model)
    {
        try
        {
            if (PropOf(model, "CanonicalVars")?.GetValue(model) is IEnumerable<DynamicVar> e) return e.ToList();
        }
        catch { }
        return Array.Empty<DynamicVar>();
    }

    public static DynamicVar? FindVar(object model, string name)
    {
        try
        {
            var set = VarSetOf(model);
            if (set != null && set.TryGetValue(name, out var v) && v != null) return v;
        }
        catch { }
        return CanonicalVarsOf(model).FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public static List<(string name, decimal value)> VarsOf(object model)
    {
        var list = new List<(string, decimal)>();
        try
        {
            var set = VarSetOf(model);
            if (set != null)
                foreach (var kv in set) list.Add((kv.Key, kv.Value.BaseValue));
            if (list.Count == 0)
                foreach (var v in CanonicalVarsOf(model)) list.Add((v.Name, v.BaseValue));
        }
        catch { }
        return list;
    }

    public static string StrProp(object model, string name)
    {
        try
        {
            var v = PropOf(model, name)?.GetValue(model);
            if (v == null) return null;
            if (v is string s) return s;
            var str = v.ToString();
            return string.IsNullOrEmpty(str) ? null : str;
        }
        catch { return null; }
    }

    public static string TitleOf(object model)
    {
        try
        {
            var t = PropOf(model, "Title")?.GetValue(model);
            if (t is string s) return s;
            if (t is MegaCrit.Sts2.Core.Localization.LocString ls) return ls.GetFormattedText();
            return t?.ToString() ?? "";
        }
        catch { return ""; }
    }

    static readonly MethodInfo? CardDescForPile =
        typeof(CardModel).GetMethod("GetDescriptionForPile", BindingFlags.Instance | BindingFlags.Public);

    /// <summary>Replaces {Var:fmt()} tokens with the model's live values; unknown tokens stay visible.</summary>
    static string FormatRaw(object model, string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        return Placeholder.Replace(raw, m =>
        {
            var key = m.Groups[1].Value;
            var v = FindVar(model, key);
            return v != null ? v.BaseValue.ToString() : m.Value;
        });
    }

    /// <summary>
    /// Never calls LocString.GetFormattedText() first: with an empty variable dictionary SmartFormat
    /// logs an error and rewrites unknown tokens into (Token) form. The card renderer is used when every
    /// token is known, otherwise the raw template is substituted here.
    /// </summary>
    public static string DescOf(object model)
    {
        try
        {
            var raw = RawDescOf(model);
            var resolvable = true;
            if (!string.IsNullOrEmpty(raw))
            {
                foreach (Match mm in Placeholder.Matches(raw))
                {
                    if (FindVar(model, mm.Groups[1].Value) == null) { resolvable = false; break; }
                }
            }

            if (resolvable && model is CardModel card && CardDescForPile != null)
            {
                try
                {
                    var text = CardDescForPile.Invoke(card, new object?[]
                    {
                        MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand, null
                    }) as string;
                    if (!string.IsNullOrEmpty(text)) return text;
                }
                catch { }
            }

            if (!string.IsNullOrEmpty(raw)) return FormatRaw(model, raw);
            return DescStringOf(model)?.GetFormattedText() ?? "";
        }
        catch (Exception e) { return "<" + e.GetType().Name + ">"; }
    }

    static IEnumerable<LocString> DescriptionStrings(object model)
    {
        foreach (var name in new[] { "DynamicDescription", "Description", "InitialDescription" })
        {
            LocString? value = null;
            try { value = PropOf(model, name)?.GetValue(model) as LocString; }
            catch { }
            if (value != null) yield return value;
        }
    }

    static LocString? DescStringOf(object model) => DescriptionStrings(model).FirstOrDefault();

    /// <summary>Unformatted template text (placeholders like {Damage:diff()} left intact).</summary>
    public static string RawDescOf(object model)
    {
        try
        {
            var ls = DescStringOf(model);
            if (ls == null) return "";
            var raw = ls.GetRawText();
            return string.IsNullOrEmpty(raw) ? ls.GetFormattedText() ?? "" : raw;
        }
        catch { return ""; }
    }

    // Diagnostic only. The accessible model catalog is not a complete list of consumers
    // of a localization key, so even a single observed owner never enables writes.
    internal static string[] KnownSharedDescriptionModels(Entry selected)
    {
        if (selected.Model == null) return Array.Empty<string>();
        var keys = DescriptionStrings(selected.Model).Select(ls => (ls.LocTable, ls.LocEntryKey)).ToHashSet();
        if (keys.Count == 0) return Array.Empty<string>();
        return new[] { "card", "relic", "potion", "event", "character" }.SelectMany(Collect)
            .Where(e => e.Model != null && !ReferenceEquals(e.Model, selected.Model))
            .Where(e => DescriptionStrings(e.Model!).Any(ls => keys.Contains((ls.LocTable, ls.LocEntryKey))))
            .Select(e => e.Id).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(id => id).ToArray();
    }

    static bool IsOriginal(AbstractModel model) => model.GetType().Assembly == typeof(CardModel).Assembly;

    internal static LegacyPatchPolicy.Fields EditableFields(string kind, AbstractModel model)
    {
        var vars = new Dictionary<string, LegacyPatchPolicy.Field<decimal>>(StringComparer.OrdinalIgnoreCase);
        if (!LegacyPatchPolicy.EditableKind(kind) || !IsOriginal(model))
            return new(null, vars);

        if (kind == "character")
        {
            StockIroncladStart.AddFields(model, vars);
            return new(null, vars);
        }

        void AddDynamic(string name, decimal? min = null, decimal? max = null, bool direct = false)
        {
            DynamicVar? Get()
            {
                if (!direct) return FindVar(model, name);
                var set = VarSetOf(model);
                return set != null && set.TryGetValue(name, out var found) ? found : null;
            }

            try
            {
                var target = Get();
                // Do not write absent, transient or copy-on-read values.
                if (target != null && ReferenceEquals(target, Get()) &&
                    (!min.HasValue || (target.BaseValue >= min && target.BaseValue <= max && decimal.Truncate(target.BaseValue) == target.BaseValue)))
                    vars.Add(name, new(target.BaseValue, value => target.BaseValue = value, min, max));
            }
            catch { }
        }

        if (kind is "potion" or "event")
        {
            foreach (var rule in StockPatchCapabilities.NativeVariables(kind, model))
                AddDynamic(rule.Name, rule.Min, rule.Max, direct: true);
        }
        else
        {
            foreach (var group in VarsOf(model).GroupBy(x => x.name, StringComparer.OrdinalIgnoreCase))
                if (group.Count() == 1) AddDynamic(group.Key);
        }

        LegacyPatchPolicy.Field<int>? cost = null;
        if (kind == "card" && model is CardModel card && CostField is { IsInitOnly: false } field)
        {
            try
            {
                if (field.GetValue(card) is int value)
                    cost = new(value, edited => { field.SetValue(card, edited); card.InvokeEnergyCostChanged(); });
            }
            catch { }
        }
        return new(cost, vars);
    }

    internal static string Preview(AbstractModel model, string raw, IReadOnlyDictionary<string, decimal> values) =>
        string.IsNullOrEmpty(raw) ? DescOf(model) : Placeholder.Replace(raw, m =>
            values.TryGetValue(m.Groups[1].Value, out var value) ? value.ToString() : m.Value);

    public static string IdOf(AbstractModel c)
    {
        try { return c.Id.ToString() ?? ""; } catch { return ""; }
    }

    public static int GetCost(CardModel card)
    {
        try { return (int)(CostField?.GetValue(card) ?? -1); } catch { return -1; }
    }

    /// <summary>Canonical (base) energy cost, the in-combat clone inherits this one.</summary>
    public static int GetCanonicalCost(CardModel card)
    {
        try { return (int)(CanonicalCostField?.GetValue(card) ?? GetCost(card)); } catch { return GetCost(card); }
    }

    // ---------- collections ----------

    public static List<Entry> Collect(string kind)
    {
        var list = new List<Entry>();
        try
        {
            IEnumerable<AbstractModel> src = kind switch
            {
                "relic" => ModelDb.AllRelics ?? Enumerable.Empty<RelicModel>(),
                "potion" => ModelDb.AllPotions ?? Enumerable.Empty<PotionModel>(),
                "event" => ModelDb.AllEvents ?? Enumerable.Empty<EventModel>(),
                "card" => ModelDb.AllCards ?? Enumerable.Empty<CardModel>(),
                "character" => ModelDb.AllCharacters ?? Enumerable.Empty<CharacterModel>(),
                _ => Enumerable.Empty<AbstractModel>(),
            };
            var seen = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in src.OrderByDescending(IsOriginal))
            {
                var id = IdOf(m);
                if (string.IsNullOrEmpty(id)) continue;
                if (seen.TryGetValue(id, out var prior))
                {
                    if (!ReferenceEquals(prior.Model, m)) prior.ConflictingId = true;
                    continue;
                }
                var entry = new Entry { Kind = kind, Id = id, Title = TitleOf(m), Model = m, IsOriginal = IsOriginal(m) };
                seen.Add(id, entry);
                list.Add(entry);
            }
        }
        catch (Exception e) { ModEntry.Say("PATCH collect failed: " + kind + " " + e.Message); }
        return list;
    }

    // Startup, Journal, and other consumers resolve and validate records identically.
    internal sealed record ValidatedPatch(CardPatch Patch, AbstractModel Model, List<LegacyPatchPolicy.Write> Writes);

    internal static IEnumerable<ValidatedPatch> Validated(PatchFile pf, string? onlyKind = null)
    {
        foreach (var category in pf.cards.GroupBy(LegacyPatchPolicy.KindOf).Where(g => onlyKind == null || g.Key == onlyKind))
        {
            var kind = category.Key;
            var originals = Collect(kind).Where(e => e.IsOriginal).ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var group in category.GroupBy(p => p.id, StringComparer.OrdinalIgnoreCase))
            {
                var p = group.First();
                ValidatedPatch valid;
                try
                {
                    if (!LegacyPatchPolicy.EditableKind(kind)) throw new InvalidDataException("此类原版模型只读或不支持。");
                    if (group.Skip(1).Any()) throw new InvalidDataException("重复补丁 ID。");
                    if (!originals.TryGetValue(p.id, out var entry) || entry.Model == null)
                        throw new InvalidDataException("找不到原版模型的精确 ID。");
                    if (entry.ConflictingId) throw new InvalidDataException("有不同模型占用同一 ID，不会猜测目标。");
                    valid = new(p, entry.Model, LegacyPatchPolicy.Plan(p, EditableFields(kind, entry.Model)));
                }
                catch (Exception e)
                {
                    ModEntry.Say($"PATCH rejected: {kind} '{p.id}': {e.Message}");
                    continue;
                }
                yield return valid;
            }
        }
    }

    public static int Apply(PatchFile pf)
    {
        StockIroncladStart.Reset();
        int applied = 0;
        foreach (var valid in Validated(pf))
        {
            try
            {
                LegacyPatchPolicy.Commit(valid.Writes);
                if (valid.Writes.Count > 0) applied++;
            }
            catch (Exception e) { ModEntry.Say($"PATCH failed: {LegacyPatchPolicy.KindOf(valid.Patch)} '{valid.Patch.id}': {e.Message}"); }
        }
        ModEntry.Say($"PATCH done, {applied}/{pf.cards.Count} entries changed");
        return applied;
    }
}
