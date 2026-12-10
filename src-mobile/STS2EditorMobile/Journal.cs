using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;

namespace STS2EditorMobile;

public sealed class JournalCustomCard
{
    public string id { get; set; } = "";
    public string title { get; set; } = "";
    public string description { get; set; } = "";
    public string type { get; set; } = "Attack";
    public string rarity { get; set; } = "Common";
    public string target { get; set; } = "AnyEnemy";
    public int cost { get; set; } = 1;
    public int? canonicalCost { get; set; }
    public Dictionary<string, double> vars { get; set; } = new();
}

public sealed class SavedRun
{
    public string created { get; set; } = "";
    public int cardCount { get; set; }
    public string payload { get; set; } = "";
}

public sealed class JournalData
{
    public string format { get; set; } = "sts2em-journal/1";
    public List<JournalCustomCard> missingCards { get; set; } = new();
    public List<SavedRun> savedRuns { get; set; } = new();
}

/// <summary>
/// Disk side of the journal. A mod cannot register a new CardModel subclass from outside the game's
/// model registry (title/description live in localization tables keyed by ModelId), so the journal
/// is stored here and then carried into a run by stamping it onto a real card's description.
/// </summary>
public static class Journal
{
    public const string JournalId = "GAME.JOURNAL.CUSTOM";

    public static string FilePath => Path.Combine(Patches.PatchDir, "journal.json");

    static readonly JsonSerializerOptions FileOptions = new() { PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, WriteIndented = true };
    static void ValidateFile(JournalData data)
    {
        if (data.format != "sts2em-journal/1" || data.missingCards == null || data.savedRuns == null ||
            data.missingCards.Any(c => c == null || c.vars == null || string.IsNullOrWhiteSpace(c.id)) || data.savedRuns.Any(r => r == null))
            throw new InvalidDataException("记录本格式无效；已停止操作，原文件保留。");
    }
    public static JournalData Load() => SafeJsonFile.Load(FilePath, () => new JournalData(), FileOptions, ValidateFile);
    public static void Save(JournalData data)
    {
        SafeJsonFile.Save(FilePath, data, FileOptions, ValidateFile);
        ModEntry.Say("JOURNAL saved cards=" + data.missingCards.Count + " runs=" + data.savedRuns.Count);
    }

    /// <summary>Collect every currently patched card as a materialisable custom card.</summary>
    public static int SyncFromPatches()
    {
        var data = Load();
        var pf = Patches.Load();
        int add = 0;
        foreach (var p in pf.cards)
        {
            if (!string.Equals(p.kind ?? "card", "card", StringComparison.OrdinalIgnoreCase))
            {
                ModEntry.Say("JOURNAL skip non-card patch " + p.kind + "/" + p.id);
                continue;
            }
            var model = Patches.Resolve("card", p.id) as CardModel;
            if (model == null) continue;
            var existing = data.missingCards.FirstOrDefault(c => string.Equals(c.id, p.id, StringComparison.OrdinalIgnoreCase));
            var entry = existing ?? new JournalCustomCard();
            entry.id = p.id;
            entry.title = Patches.TitleOf(model);
            entry.description = p.description ?? Patches.RawDescOf(model);
            entry.type = Patches.StrProp(model, "Type") ?? "Attack";
            entry.rarity = Patches.StrProp(model, "Rarity") ?? "Common";
            entry.target = Patches.StrProp(model, "TargetType") ?? "AnyEnemy";
            entry.cost = Patches.GetCost(model);
            entry.canonicalCost = Patches.GetCanonicalCost(model);
            entry.vars = p.vars;
            if (existing == null) { data.missingCards.Add(entry); add++; }
        }
        Save(data); // Existing entries may have changed even when no IDs were added.
        return add;
    }

    /// <summary>The full journal as JSON, embedded into the voucher card's description.</summary>
    public static string Payload()
    {
        var data = Load();
        var pf = Patches.Load();
        var bundle = new { format = "sts2em-journal/1", cards = data.missingCards, patches = pf.cards };
        return JsonSerializer.Serialize(bundle);
    }

    public static void RecordRun(string payload)
    {
        var data = Load();
        data.savedRuns.Add(new SavedRun { created = DateTime.Now.ToString("o"), cardCount = data.missingCards.Count, payload = payload });
        if (data.savedRuns.Count > 20) data.savedRuns.RemoveRange(0, data.savedRuns.Count - 20);
        Save(data);
    }
}

/// <summary>
/// Turns the editor's data into something usable inside a live run. Instead of inventing a card
/// (impossible without a model registry entry), the journal is carried by a real card: at combat
/// start the first patched card's description gets rewritten to the voucher text (which contains the
/// full journal JSON in HTTP-comment markers) and the card is handed back to the player, so the
/// journal literally travels in the saved game and survives a reload.
/// </summary>
public static class JournalDevice
{
    public const string Anchor = "STS2EM-VOUCHER";

    public static void OnCombatBegin(ICombatState combat)
    {
        try
        {
            var player = combat?.Players?.FirstOrDefault();
            if (player == null) { ModEntry.Say("DEVICE no player"); return; }

            var pcm = player.PlayerCombatState;
            if (pcm == null) { ModEntry.Say("DEVICE no PlayerCombatState"); return; }

            ModEntry.Say("DEVICE combat begin: deck=" + (pcm.DrawPile?.Cards?.Count ?? -1)
                         + " hand=" + (pcm.Hand?.Cards?.Count ?? -1)
                         + " hand-cards=" + string.Join(",", pcm.Hand?.Cards?.Select(Patches.IdOf) ?? Enumerable.Empty<string>()));

            MaybeInjectTestCard(combat, player, pcm);
        }
        catch (Exception e) { ModEntry.Say("DEVICE onCombatBegin failed: " + e.GetType().Name + ": " + e.Message); }
    }

    // B0 验证用：只有当 mods 目录存在 b0test.flag 时，才把测试卡塞进抽牌堆顶（保证首抽就能看到/打出）
    static void MaybeInjectTestCard(ICombatState combat, Player player, PlayerCombatState pcm)
    {
        try
        {
            var flag = System.IO.Path.Combine(Patches.PatchDir, "b0test.flag");
            if (!System.IO.File.Exists(flag)) return;
            if (combat.Players.Count() != 1) return;
            if (player.Deck.Cards.Any(c => c is TestCard) || pcm.AllCards.Any(c => c is TestCard))
            { ModEntry.Say("B0 card already present; skip combat inject"); return; }
            if (B0.Card == null) B0.Register();
            if (B0.Card == null) { ModEntry.Say("B0 card still not registered; skip inject"); return; }
            B0.AssignPool();

            var inst = combat.CreateCard<TestCard>(player);
            B0.AssignPoolTo(inst);
            ModEntry.Say("B0 injecting into draw pile; ownerSet=" + (inst.Owner != null) + " pool=" + (inst.Pool != null ? inst.Pool.Id.ToString() : "null"));
            var t = CardPileCmd.AddGeneratedCardToCombat(inst, PileType.Draw, player, CardPilePosition.Top);
            t.ContinueWith((System.Threading.Tasks.Task<CardPileAddResult> tt) =>
            {
                try
                {
                    if (tt.IsFaulted) ModEntry.Say("B0 draw inject failed: " + (tt.Exception?.GetBaseException().Message ?? "?"));
                    else ModEntry.Say("B0 draw inject ok success=" + tt.Result.success + " draw=" + (pcm.DrawPile?.Cards?.Count ?? -1));
                }
                catch (Exception ie) { ModEntry.Say("B0 draw inject cont failed: " + ie.Message); }
            });
        }
        catch (Exception e) { ModEntry.Say("B0 MaybeInjectTestCard failed: " + e.GetType().Name + ": " + e.Message); }
    }
}