using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace STS2EditorMobile;

public sealed class CardPatch
{
    // Historical JSON shape: "cards" also contains relics, potions and events.
    public string kind { get; set; } = "card";
    public string id { get; set; } = "";
    public int? cost { get; set; }
    public Dictionary<string, double> vars { get; set; } = new();
    public string? description { get; set; }
    // Preserve unrecognized fields when another record is updated; never apply them silently.
    [JsonExtensionData] public Dictionary<string, JsonElement>? unsupported { get; set; }
}

public sealed class PatchFile
{
    public string format { get; set; } = "sts2em-patches/1";
    public List<CardPatch> cards { get; set; } = new();
    public List<CardPatch> archivedPatches { get; set; } = new();
    [JsonExtensionData] public Dictionary<string, JsonElement>? extra { get; set; }
}

internal static class LegacyPatchPolicy
{
    internal sealed record Field<T>(T Before, Action<T> Write, decimal? Min = null, decimal? Max = null);

    internal sealed record Fields(Field<int>? Cost, IReadOnlyDictionary<string, Field<decimal>> Vars);
    internal sealed record Write(Action Apply, Action Undo);
    internal sealed record Diagnosis(CardPatch Recoverable, List<string> Kept, List<string> Issues, List<Write> Writes);

    internal static bool EditableKind(string kind) => kind is "card" or "relic" or "potion" or "event" or "character";
    internal static string KindOf(CardPatch patch) => string.IsNullOrEmpty(patch.kind) ? "card" : patch.kind.ToLowerInvariant();
    internal static bool Matches(CardPatch patch, string kind, string id) =>
        string.Equals(patch.id, id, StringComparison.OrdinalIgnoreCase) && KindOf(patch) == kind;

    internal static Diagnosis Diagnose(CardPatch patch, Fields fields)
    {
        var d = new Diagnosis(new CardPatch { kind = patch.kind, id = patch.id }, new(), new(), new());
        if (!EditableKind(KindOf(patch)))
        {
            d.Issues.Add("此类模型只读或不支持");
            return d;
        }

        void Add<T>(Field<T> field, T value)
        {
            if (!EqualityComparer<T>.Default.Equals(field.Before, value))
                d.Writes.Add(new(() => field.Write(value), () => field.Write(field.Before)));
        }

        if (patch.cost is int cost)
        {
            var target = fields.Cost;
            if (KindOf(patch) != "card" || target == null)
                d.Issues.Add("基础费用：找不到可写字段");
            else if (cost != target.Before && (cost < 0 || target.Before < 0))
                d.Issues.Add("基础费用：特殊费用只读，普通费用不能为负数");
            else
            {
                d.Recoverable.cost = cost;
                d.Kept.Add("基础费用 = " + cost);
                Add(target, cost);
            }
        }

        var duplicates = patch.vars.Keys.GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Skip(1).Any()).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in patch.vars)
        {
            if (duplicates.Contains(name) || !fields.Vars.TryGetValue(name, out var target))
            {
                d.Issues.Add("数值 " + name + "：不存在、不可写或重复");
                continue;
            }
            if (!double.IsFinite(value))
            {
                d.Issues.Add("数值 " + name + "：不是有限数值");
                continue;
            }
            decimal exact;
            try { exact = (decimal)value; }
            catch (OverflowException) { d.Issues.Add("数值 " + name + "：超出范围"); continue; }
            if ((double)exact != value)
            {
                d.Issues.Add("数值 " + name + "：不能准确转换到游戏数值格式");
                continue;
            }
            if ((target.Min.HasValue && (exact < target.Min.Value || decimal.Truncate(exact) != exact)) ||
                (target.Max.HasValue && exact > target.Max.Value))
            {
                d.Issues.Add("数值 " + name + "：需要整数，范围 " + target.Min + "–" + target.Max);
                continue;
            }
            d.Recoverable.vars.Add(name, value);
            d.Kept.Add("数值 " + name + " = " + exact);
            Add(target, exact);
        }

        if (patch.description != null)
            d.Issues.Add("描述文本：没有可验证的独占本地化键及格式契约，此版只读");
        if (patch.unsupported is { Count: > 0 })
            d.Issues.Add("未知字段：" + string.Join(", ", patch.unsupported.Keys));
        return d;
    }

    // Invalid fields block the entire entry; Diagnose is read-only and never auto-migrates.
    internal static List<Write> Plan(CardPatch patch, Fields fields)
    {
        var d = Diagnose(patch, fields);
        if (d.Issues.Count > 0) throw new InvalidDataException(string.Join("；", d.Issues));
        return d.Writes;
    }

    internal static CardPatch[] RequireUnchanged(PatchFile file, string kind, string id, IReadOnlyList<CardPatch> expected)
    {
        var current = file.cards.Where(p => Matches(p, kind, id)).ToArray();
        if (!expected.Select(p => JsonSerializer.Serialize(p)).SequenceEqual(current.Select(p => JsonSerializer.Serialize(p))))
            throw new InvalidDataException("补丁已变化，请返回重新检查。");
        return current;
    }

    internal static void ArchiveAndReplace(PatchFile file, string kind, string id, IReadOnlyList<CardPatch> expected,
        CardPatch? replacement)
    {
        if (expected.Count == 0) throw new InvalidDataException("没有可归档的记录。");
        file.archivedPatches.AddRange(RequireUnchanged(file, kind, id, expected));
        Replace(file, kind, id, replacement);
    }

    internal static void Commit(IReadOnlyList<Write> writes)
    {
        int i = 0;
        try
        {
            for (; i < writes.Count; i++) writes[i].Apply();
        }
        catch (Exception error)
        {
            // The failing setter may already have mutated its target before throwing.
            var failures = new List<Exception> { error };
            for (; i >= 0; i--)
                try { writes[i].Undo(); }
                catch (Exception undo) { failures.Add(undo); }
            if (failures.Count > 1)
                throw new AggregateException("应用失败，且回退不完整。", failures);
            throw;
        }
    }

    internal static CardPatch Draft(CardPatch? previous, string kind, string id, int? cost,
        IReadOnlyDictionary<string, decimal> changedVars)
    {
        var p = new CardPatch { kind = previous == null ? kind : previous.kind, id = previous?.id ?? id,
            cost = cost ?? previous?.cost, description = previous?.description,
            vars = new(previous?.vars ?? new(), StringComparer.OrdinalIgnoreCase) };
        foreach (var (name, value) in changedVars)
        {
            double encoded = (double)value;
            // Guard the existing double-valued JSON schema against silent precision loss.
            if ((decimal)encoded != value)
                throw new InvalidDataException("补丁数值不能准确保存在旧格式中：" + name);
            p.vars[name] = encoded;
        }
        return p;
    }

    internal static void Replace(PatchFile file, string kind, string id, CardPatch? patch)
    {
        file.cards.RemoveAll(p => Matches(p, kind, id));
        if (patch != null) file.cards.Add(patch);
    }
}
