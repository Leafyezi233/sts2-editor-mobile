using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Timeline;

namespace STS2EditorMobile;

// B0：注册硬编码自定义卡牌 TestCard，并(1)让它进入卡池 (2)战斗开始时塞进抽牌堆。
// 关键顺序（仿照成熟 STS2 内容 mod 的做法）：
//   GetId(type) -> 确保 ModelId 进了网络/存档序列化缓存(否则反序列化时索引越界 NRE)
//   -> ModelDb.Inject(type) -> GetById<CardModel>(id) -> model.InitId(model.Id)
public static class B0
{
    static bool _registered;
    static CardModel? _card;

    public static CardModel? Card => _card;
    public static CardPoolModel? Pool { get; private set; }
    public static bool DeckTestEnabled => System.IO.File.Exists(System.IO.Path.Combine(Patches.PatchDir, "b0deck.flag"));

    // 描述/标题走游戏的本地化表：CardModel.Description 是 LocString，
    // 没有对应 key 卡片就没有描述文字。这里把 key 合并进真实的 cards 表。
    public static void EnsureLocalization()
    {
        try
        {
            if (_card == null) return;
            // Use this card's actual localization keys, never infer them from another card.
            var description = _card.Description;
            var title = _card.TitleLocString;
            var descTable = LocManager.Instance.GetTable(description.LocTable);
            var titleTable = LocManager.Instance.GetTable(title.LocTable);
            if (descTable == null || titleTable == null) return;
            string descKey = description.LocEntryKey;
            descTable.MergeWith(new Dictionary<string, string> { { descKey, "造成 12 点伤害。" } });
            titleTable.MergeWith(new Dictionary<string, string> { { title.LocEntryKey, "测试卡" } });
            var t = descTable;
            ModEntry.Say("B0 loc merged: " + descKey + " = " + t.GetRawText(descKey));
        }
        catch (Exception e) { ModEntry.Say("B0 loc failed: " + e.GetType().Name + ": " + e.Message); }
    }

    // 新开一局时把卡真正放进玩家牌库（顶层牌库列表才会显示）。
    public static void OnRunStarted(RunState state)
    {
        try
        {
            if (!DeckTestEnabled || state.Players.Count() != 1) return;
            ModEntry.Say("B0 run started (explicit single-player deck test)");
            if (_card == null) Register();
            if (_card == null) { ModEntry.Say("B0 run started but card is null"); return; }
            var player = state.Players.FirstOrDefault();
            if (player == null) { ModEntry.Say("B0 run started but no player"); return; }
            if (player.Deck.Cards.Any(c => c.Id.Equals(_card.Id))) return;
            var clone = _card.ToMutable();
            state.AddCard(clone, player);
            // Registering ownership is separate from placing the card in the persistent pile.
            if (!player.Deck.Cards.Contains(clone))
                player.Deck.AddInternal(clone, player.Deck.Cards.Count, true);
            ModEntry.Say("B0 deck contains=" + player.Deck.Cards.Contains(clone) + " id=" + clone.Id);
        }
        catch (Exception e) { ModEntry.Say("B0 deck add failed: " + e.GetType().Name + ": " + e.Message); }
    }

    // 把卡归入一个真实卡池：CardModel.get_Pool() 找不到池会抛
    //   InvalidProgramException: Card <id> is not in any card pool!
    // 这会在第一回合抽到该卡、创建 NCard 节点时炸掉整个 turn loop。
    public static void AssignPool()
    {
        try
        {
            if (_card == null) return;
            if (Pool == null)
            {
                var pools = ModelDb.AllCardPools;
                if (pools != null)
                {
                    Pool = pools.FirstOrDefault(p => p.Id.Entry.IndexOf("IRONCLAD", StringComparison.OrdinalIgnoreCase) >= 0)
                        ?? pools.FirstOrDefault();
                }
            }
            if (Pool != null)
            {
                SetPoolField(_card, Pool);
                ModEntry.Say("B0 pool assigned: " + Pool.Id + " -> " + _card.Id);
            }
            else ModEntry.Say("B0 no card pool available to assign");
        }
        catch (Exception e) { ModEntry.Say("B0 AssignPool failed: " + e.GetType().Name + ": " + e.Message); }
    }

    public static void AssignPoolTo(CardModel m)
    {
        try { if (m != null && Pool != null) SetPoolField(m, Pool); }
        catch (Exception e) { ModEntry.Say("B0 AssignPoolTo failed: " + e.Message); }
    }

    static void SetPoolField(CardModel m, CardPoolModel pool)
    {
        var f = typeof(CardModel).GetField("_pool", BindingFlags.Instance | BindingFlags.NonPublic);
        if (f != null && !ReferenceEquals(f.GetValue(m), pool)) f.SetValue(m, pool);
    }

    public static bool IsCacheInitialized()
    {
        try
        {
            var f = CacheType.GetField("_initialized", BindingFlags.Static | BindingFlags.NonPublic);
            return f != null && f.GetValue(null) is bool b && b;
        }
        catch { return false; }
    }

    public static void Register()
    {
        if (_registered && _card != null) return;

        if (!IsCacheInitialized())
        {
            ModEntry.Say("B0 manual registration deferred: ModelIdSerializationCache not initialized yet");
            return;
        }
        try
        {
            var type = typeof(TestCard);
            var id = ModelDb.GetId(type);
            ModEntry.Say("B0 GetId = " + id);

            EnsureModelIdMapped(id);

            try { ModelDb.Inject(type); ModEntry.Say("B0 Inject ok"); }
            catch (Exception ie) { ModEntry.Say("B0 Inject(" + ie.GetType().Name + "): " + ie.Message); }

            var model = ModelDb.GetById<CardModel>(id);
            if (model == null) { ModEntry.Say("B0 GetById returned NULL"); return; }
            model.InitId(model.Id);
            _card = model;
            _registered = true;
            ModEntry.Say("B0 registered canonical: type=" + model.GetType().Name + " id=" + model.Id + " title=" + model.Title);
            AssignPool();
            EnsureLocalization();
        }
        catch (Exception e) { ModEntry.Say("B0 register failed: " + e.GetType().Name + ": " + e.Message); }
    }

    // ---- ModelIdSerializationCache 桥接（自研实现，算法与游戏一致：FNV-1a）----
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
            if (!changed) { ModEntry.Say("B0 modelId already mapped: " + id); return; }

            P("CategoryIdBitSize").SetValue(null, BitSize(catList.Count));
            P("EntryIdBitSize").SetValue(null, BitSize(entList.Count));
            P("Hash").SetValue(null, ComputeHash(catList, entList));
            ModEntry.Say("B0 modelId mapped into serialization cache: " + id + " (cat=" + catList.Count + " entry=" + entList.Count + ")");
        }
        catch (Exception e) { ModEntry.Say("B0 EnsureModelIdMapped failed: " + e.GetType().Name + ": " + e.Message); }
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
