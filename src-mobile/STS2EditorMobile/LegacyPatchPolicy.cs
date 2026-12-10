using System;
using System.Collections.Generic;
using System.IO;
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
}

internal static class LegacyPatchPolicy
{
    internal sealed record Field<T>(T Before, Action<T> Write);

    internal sealed record Fields(Field<int>? Cost, IReadOnlyDictionary<string, Field<decimal>> Vars,
        Field<string>? Description);
    internal sealed record Write(Action Apply, Action Undo);

    internal static bool EditableKind(string kind) => kind is "card" or "relic" or "potion" or "event";
    internal static string KindOf(CardPatch patch) => string.IsNullOrEmpty(patch.kind) ? "card" : patch.kind.ToLowerInvariant();
    internal static bool Matches(CardPatch patch, string kind, string id) =>
        string.Equals(patch.id, id, StringComparison.OrdinalIgnoreCase) && KindOf(patch) == kind;

    // A draft can be planned repeatedly without touching the game. Startup uses the same
    // plan and commits it only after all selected fields have been checked.
    internal static List<Write> Plan(CardPatch patch, Fields fields)
    {
        if (!EditableKind(KindOf(patch))) throw new InvalidDataException("此类原版模型只读或不支持。");
        if (patch.unsupported is { Count: > 0 })
            throw new InvalidDataException("不支持的补丁字段：" + string.Join(", ", patch.unsupported.Keys));
        var writes = new List<Write>();
        void Add<T>(Field<T> field, T value)
        {
            if (!EqualityComparer<T>.Default.Equals(field.Before, value))
                writes.Add(new(() => field.Write(value), () => field.Write(field.Before)));
        }

        if (patch.cost is int cost)
        {
            var target = fields.Cost;
            if (KindOf(patch) != "card" || target == null)
                throw new InvalidDataException("没有可写的卡牌基础费用。");
            // Existing files may contain an unchanged negative sentinel (for example X cost).
            if (cost != target.Before && (cost < 0 || target.Before < 0))
                throw new InvalidDataException("特殊费用只读；普通费用不能小于 0。");
            Add(target, cost);
        }

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in patch.vars)
        {
            if (!keys.Add(name) || !fields.Vars.TryGetValue(name, out var target))
                throw new InvalidDataException("补丁数值不存在、不可写或重复：" + name);
            if (!double.IsFinite(value))
                throw new InvalidDataException("补丁数值必须是有限数值：" + name);
            decimal exact;
            try { exact = (decimal)value; }
            catch (OverflowException) { throw new InvalidDataException("补丁数值超出范围：" + name); }
            Add(target, exact);
        }

        if (patch.description != null)
        {
            if (string.IsNullOrWhiteSpace(patch.description))
                throw new InvalidDataException("描述文本不能为空。");
            var target = fields.Description ?? throw new InvalidDataException("当前本地化没有可写的描述条目。");
            Add(target, patch.description);
        }
        return writes;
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
        IReadOnlyDictionary<string, decimal> changedVars, string? description)
    {
        var p = new CardPatch { kind = previous == null ? kind : previous.kind, id = previous?.id ?? id,
            cost = cost ?? previous?.cost, description = description ?? previous?.description,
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
