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

public sealed class CardPatch
{
    /// <summary>"card" | "relic" | "potion" | "event". Defaults to card.</summary>
    public string kind { get; set; } = "card";
    public string id { get; set; } = "";
    public int? cost { get; set; }
    public Dictionary<string, double> vars { get; set; } = new();
    public string? description { get; set; }
}

public sealed class PatchFile
{
    public string format { get; set; } = "sts2em-patches/1";
    public List<CardPatch> cards { get; set; } = new();
}

public sealed class Entry
{
    public string Kind = "card";
    public string Id = "";
    public string Title = "";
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
        if (pf.format != "sts2em-patches/1" || pf.cards == null || pf.cards.Any(c => c == null || c.vars == null || string.IsNullOrWhiteSpace(c.id)))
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

    public static void SetVar(object model, string name, decimal value)
    {
        try
        {
            var v = FindVar(model, name);
            if (v != null) v.BaseValue = value;
        }
        catch (Exception e) { ModEntry.Say("PATCH set var failed: " + e.Message); }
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

    static readonly FieldInfo? TransField =
        typeof(LocTable).GetField("_translations", BindingFlags.Instance | BindingFlags.NonPublic);

    static LocString? DescStringOf(object model)
    {
        foreach (var name in new[] { "DynamicDescription", "Description", "InitialDescription" })
        {
            try
            {
                var v = PropOf(model, name)?.GetValue(model) as LocString;
                if (v != null) return v;
            }
            catch { }
        }
        return null;
    }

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

    /// <summary>
    /// Rewrites the localization entry that backs a model's description.
    /// Game text is not stored on the model: LocString is a (table,key) pointer, so the write has to land
    /// in LocManager's translation dictionary.
    /// </summary>
    public static bool OverrideDescription(object model, string text)
    {
        try
        {
            var ls = DescStringOf(model);
            if (ls == null) { ModEntry.Say("PATCH desc: model has no LocString"); return false; }

            var table = LocManager.Instance?.GetTable(ls.LocTable);
            if (table == null) { ModEntry.Say("PATCH desc: table not found: " + ls.LocTable); return false; }

            if (TransField?.GetValue(table) is Dictionary<string, string> dict)
            {
                dict[ls.LocEntryKey] = text;
                ModEntry.Say($"PATCH desc override {ls.LocTable}/{ls.LocEntryKey} = {text}");
                return true;
            }
            ModEntry.Say("PATCH desc: _translations field not reachable");
            return false;
        }
        catch (Exception e)
        {
            ModEntry.Say("PATCH desc override failed: " + e.GetType().Name + ": " + e.Message);
            return false;
        }
    }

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

    public static void SetCost(CardModel card, int value)
    {
        try
        {
            CostField?.SetValue(card, value);
            card.InvokeEnergyCostChanged();
        }
        catch (Exception e) { ModEntry.Say("PATCH set cost failed: " + e.Message); }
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
                _ => ModelDb.AllCards ?? Enumerable.Empty<CardModel>(),
            };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in src)
            {
                var id = IdOf(m);
                if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                list.Add(new Entry { Kind = kind, Id = id, Title = TitleOf(m), Model = m });
            }
        }
        catch (Exception e) { ModEntry.Say("PATCH collect failed: " + kind + " " + e.Message); }
        return list;
    }

    public static AbstractModel? Resolve(string kind, string id)
    {
        try
        {
            var kinds = string.IsNullOrEmpty(kind) ? new[] { "card", "relic", "potion", "event" } : new[] { kind };
            foreach (var k in kinds)
            {
                var hit = Collect(k).FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase))
                          ?? Collect(k).FirstOrDefault(e => string.Equals(e.Title, id, StringComparison.OrdinalIgnoreCase));
                if (hit?.Model != null) return hit.Model;
            }
        }
        catch { }
        return null;
    }

    // ---------- apply ----------

    public static int Apply(PatchFile pf)
    {
        int applied = 0;
        try
        {
            if (pf.cards.Count == 0) return 0;

            foreach (var p in pf.cards)
            {
                var model = Resolve(p.kind, p.id);
                if (model == null)
                {
                    ModEntry.Say($"PATCH miss: {p.kind} '{p.id}' not found");
                    continue;
                }

                int n = 0;
                if (p.cost.HasValue && model is CardModel card)
                {
                    var before = GetCost(card);
                    SetCost(card, p.cost.Value);
                    ModEntry.Say($"PATCH {p.id} cost {before} -> {p.cost.Value}");
                    n++;
                }

                foreach (var kv in p.vars)
                {
                    var dv = FindVar(model, kv.Key);
                    if (dv == null)
                    {
                        var have = string.Join(",", VarsOf(model).Select(v => v.name));
                        ModEntry.Say($"PATCH {p.id} var '{kv.Key}' missing (have: {have})");
                        continue;
                    }
                    var before = dv.BaseValue;
                    dv.BaseValue = (decimal)kv.Value;
                    ModEntry.Say($"PATCH {p.id} {kv.Key} {before} -> {dv.BaseValue}");
                    n++;
                }

                if (!string.IsNullOrEmpty(p.description))
                {
                    if (OverrideDescription(model, p.description!)) n++;
                }

                if (n > 0) applied++;

                var names = string.Join(",", VarsOf(model).Select(v => v.name + "=" + v.value));
                var desc = DescOf(model);
                if (desc.Length > 200) desc = desc.Substring(0, 200);
                ModEntry.Say($"PATCH vars {p.id}: [{names}]");
                ModEntry.Say($"PATCH desc {p.id}: {desc}");
            }
        }
        catch (Exception e)
        {
            ModEntry.Say("PATCH apply failed: " + e.GetType().Name + ": " + e.Message);
        }
        ModEntry.Say($"PATCH done, {applied}/{pf.cards.Count} entries touched");
        return applied;
    }
}