using System.Reflection;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Timeline;
namespace Sts2ContentRuntime;
// v0.111 bridge; private API compatibility must be checked when updating game.
internal static class SerializationBridge
{
    static readonly Type CacheType = typeof(ModelIdSerializationCache);

    static FieldInfo F(string n) => CacheType.GetField(n, BindingFlags.Static | BindingFlags.NonPublic)!;
    static PropertyInfo P(string n) => CacheType.GetProperty(n, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;

    public static void EnsureModelIdMapped(ModelId id)
    {
        try
        {
            var catMap = (Dictionary<string, int>)F("_categoryNameToNetIdMap").GetValue(null)!;
            var catList = (List<string>)F("_netIdToCategoryNameMap").GetValue(null)!;
            var entMap = (Dictionary<string, int>)F("_entryNameToNetIdMap").GetValue(null)!;
            var entList = (List<string>)F("_netIdToEntryNameMap").GetValue(null)!;

            bool changed = false;
            if (!catMap.ContainsKey(id.Category)) { catMap[id.Category] = catList.Count; catList.Add(id.Category); changed = true; }
            if (!entMap.ContainsKey(id.Entry)) { entMap[id.Entry] = entList.Count; entList.Add(id.Entry); changed = true; }
            if (!changed) { Console.WriteLine("B0 modelId already mapped: " + id); return; }

            P("CategoryIdBitSize").SetValue(null, BitSize(catList.Count));
            P("EntryIdBitSize").SetValue(null, BitSize(entList.Count));
            P("Hash").SetValue(null, ComputeHash(catList, entList));
            Console.WriteLine("B0 modelId mapped into serialization cache: " + id + " (cat=" + catList.Count + " entry=" + entList.Count + ")");
        }
        catch (Exception e) { throw new InvalidOperationException("Content serialization registration failed", e); }
    }

    static int BitSize(int count) => count <= 1 ? 0 : (int)Math.Ceiling(Math.Log2(count));

    static uint ComputeHash(IReadOnlyList<string> cats, IReadOnlyList<string> ents)
    {
        uint h = 2166136261u;
        foreach (var c in cats) h = AppendString(h, c);
        foreach (var e in ents) h = AppendString(h, e);
        foreach (var ep in EpochModel.AllEpochIds) h = AppendString(h, ep);
        h = AppendInt32(h, cats.Count);
        h = AppendInt32(h, ents.Count);
        h = AppendInt32(h, EpochModel.AllEpochIds.Count);
        return h;
    }

    static uint AppendString(uint hash, string value)
    {
        unchecked { foreach (var ch in value) { hash ^= ch; hash *= 16777619u; } hash ^= 0; hash *= 16777619u; return hash; }
    }

    static uint AppendInt32(uint hash, int value)
    {
        unchecked
        {
            hash ^= (byte)(value & 0xFF); hash *= 16777619u;
            hash ^= (byte)((value >> 8) & 0xFF); hash *= 16777619u;
            hash ^= (byte)((value >> 16) & 0xFF); hash *= 16777619u;
            hash ^= (byte)((value >> 24) & 0xFF); hash *= 16777619u;
            return hash;
        }
    }
}