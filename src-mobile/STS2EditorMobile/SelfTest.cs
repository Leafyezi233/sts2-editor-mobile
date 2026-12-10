using System;
using System.IO;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Nodes;

namespace STS2EditorMobile;

/// <summary>
/// Automated UI smoke test. Runs ONLY when <mods>/STS2EditorMobile/autotest.flag exists.
/// Drives the real widget tree through the real signal handlers and saves screenshots,
/// so the touch UI can be verified in ONE game launch without a human present.
/// </summary>
public static class SelfTest
{
    public static string FlagPath => Path.Combine(Patches.PatchDir, "autotest.flag");
    public static string ShotDir => Path.Combine(Patches.PatchDir, "shots");

    static Vector2I _orig = new(1711, 962);
    static Window.ModeEnum _origMode = Window.ModeEnum.Windowed;

    static Window? RootWindow
    {
        get
        {
            try { return (Engine.GetMainLoop() as SceneTree)?.Root?.GetWindow(); }
            catch { return null; }
        }
    }

    public static bool Enabled
    {
        get { try { return File.Exists(FlagPath); } catch { return false; } }
    }

    public static void Start()
    {
        try
        {
            var root = NGame.Instance;
            if (root == null) { ModEntry.Say("AUTOTEST NGame.Instance null"); return; }
            Directory.CreateDirectory(ShotDir);
            try { _orig = DisplayServer.WindowGetSize(); } catch { }
            try { if (RootWindow != null) _origMode = RootWindow.Mode; } catch { }
            ModEntry.Say("AUTOTEST start, window=" + _orig + " mode=" + _origMode + " screen=" + DisplayServer.ScreenGetSize());

            Step(root, 1.2, "open panel", () => EditorUi.TogglePanel(), "01_panel_cards");

            // ---- card: edit numbers + rewrite description + save ----
            Step(root, 2.2, "card_0", () => Click(root, "card_0"), "02_card_editor");
            Step(root, 3.2, "plus x2", () => Click(root, "plus", 2), "03_card_plus");
            Step(root, 4.2, "open desc page", () => Click(root, "descedit"), null);
            Step(root, 4.8, "type + apply desc", () =>
            {
                if (FindFirst(root, "textedit") is TextEdit te)
                {
                    te.Text = "测试：获得{DexterityPower:diff()}点[gold]敏捷[/gold]，获得{ThornsPower:diff()}点[gold]荆棘[/gold]。";
                    ModEntry.Say("AUTOTEST desc text set");
                }
                else ModEntry.Say("AUTOTEST textedit not found");
                Click(root, "textapply");
            }, "04_desc_applied");
            Step(root, 5.8, "save", () => Click(root, "save"), "05_card_saved");

            // ---- search filter ----
            Step(root, 6.2, "back", () => Click(root, "back"), null);
            Step(root, 6.8, "search strike", () =>
            {
                if (FindFirst(root, "search") is LineEdit le)
                {
                    le.Text = "strike";
                    le.EmitSignal(LineEdit.SignalName.TextChanged, "strike");
                }
                else ModEntry.Say("AUTOTEST search LineEdit not found");
            }, "06_search_strike");
            Step(root, 7.8, "clear search", () =>
            {
                if (FindFirst(root, "search") is LineEdit le)
                {
                    le.Text = "";
                    le.EmitSignal(LineEdit.SignalName.TextChanged, "");
                }
            }, null);

            // ---- relics ----
            Step(root, 8.4, "tab_relic", () => Click(root, "tab_relic"), "07_relic_list");
            Step(root, 9.4, "relic_0", () => Click(root, "relic_0"), "08_relic_editor");
            Step(root, 10.2, "back", () => Click(root, "back"), null);

            // ---- potions ----
            Step(root, 10.8, "tab_potion", () => Click(root, "tab_potion"), "09_potion_list");
            Step(root, 11.8, "potion_0", () => Click(root, "potion_0"), "10_potion_editor");
            Step(root, 12.6, "back", () => Click(root, "back"), null);

            // ---- events ----
            Step(root, 13.2, "tab_event", () => Click(root, "tab_event"), "11_event_list");
            Step(root, 14.2, "event_0", () => Click(root, "event_0"), "12_event_editor");
            Step(root, 15.0, "back", () => Click(root, "back"), null);

            // ---- layout at other aspect ratios (20:9 phone landscape, then square) ----
            Step(root, 15.6, "1200x540", () => Resize(new Vector2I(1200, 540)), "13_phone_wide_list");
            Step(root, 16.6, "tab_card", () => Click(root, "tab_card"), null);
            Step(root, 17.2, "card_0", () => Click(root, "card_0"), "14_phone_wide_editor");
            Step(root, 18.2, "back+900x900", () => { Click(root, "back"); Resize(new Vector2I(900, 900)); }, "15_square_list");
            Step(root, 19.4, "only patched", () => Click(root, "onlypatched"), "16_only_patched");

            // ---- phone scale: emulate a device by forcing the DPI scale, at 20:9 ----
            Step(root, 20.0, "close panel", () => Click(root, "close"), null);
            Step(root, 20.4, "force phone scale + 1200x540", () =>
            {
                EditorUi.ForceScale(1.8f);
                Resize(new Vector2I(1200, 540));
            }, null);
            Step(root, 21.0, "reopen scaled", () => EditorUi.TogglePanel(), "17_phone_scale_list");
            Step(root, 22.0, "card_0 scaled", () => Click(root, "card_0"), "18_phone_scale_editor");
            Step(root, 23.0, "back + close", () => { Click(root, "back"); Click(root, "close"); }, null);
            Step(root, 23.4, "scale back to auto", () => EditorUi.ForceScale(0f), null);
            Step(root, 23.8, "reopen auto", () => EditorUi.TogglePanel(), "19_scale_back_to_auto");
            Step(root, 24.6, "close again", () => Click(root, "close"), null);

            // ---- persistence proof: reload patches.json and re-apply to a fresh read ----
            Step(root, 25.2, "reapply", () =>
            {
                ModEntry.Say("AUTOTEST reapply from disk");
                Patches.Apply(Patches.Load());
            }, null);
            Step(root, 26.0, "restore size", () =>
            {
                Resize(_orig);
                try { if (RootWindow != null && _origMode != Window.ModeEnum.Windowed) RootWindow.Mode = _origMode; } catch { }
            }, null);
            Step(root, 26.6, "census", Census, null);
            Step(root, 27.2, "report", DumpPatches, null);
        }
        catch (Exception e)
        {
            ModEntry.Say("AUTOTEST failed: " + e);
        }
    }

    static void Resize(Vector2I size)
    {
        try
        {
            var w = RootWindow;
            if (w != null && w.Mode != Window.ModeEnum.Windowed)
            {
                ModEntry.Say("AUTOTEST leaving fullscreen: " + w.Mode);
                w.Mode = Window.ModeEnum.Windowed;
            }
            DisplayServer.WindowSetSize(size);
            if (w != null) w.Size = size;
            var vp = w?.GetViewport()?.GetVisibleRect().Size ?? Vector2.Zero;
            ModEntry.Say("AUTOTEST window -> " + size + " actual=" + DisplayServer.WindowGetSize()
                         + " mode=" + (w?.Mode.ToString() ?? "?") + " viewport=" + vp);
        }
        catch (Exception e) { ModEntry.Say("AUTOTEST resize failed: " + e.Message); }
    }

    static void Step(Node root, double at, string what, Action act, string? shot)
    {
        Later(root, at, () =>
        {
            ModEntry.Say("AUTOTEST step: " + what);
            try { act(); } catch (Exception e) { ModEntry.Say("AUTOTEST step '" + what + "' threw: " + e.Message); }
            if (shot != null) Later(root, 0.5, () => Shot(root, shot));
        });
    }

    static void Click(Node root, string name, int times = 1)
    {
        var node = FindFirst(root, name);
        if (node is BaseButton b)
        {
            for (int i = 0; i < times; i++) b.EmitSignal(BaseButton.SignalName.Pressed);
        }
        else ModEntry.Say("AUTOTEST node not found: " + name);
    }

    /// <summary>How many entries each kind really has, and whether titles repeat (sanity check on ModelDb).</summary>
    static void Census()
    {
        try
        {
            foreach (var kind in new[] { "card", "relic", "potion", "event" })
            {
                var list = Patches.Collect(kind);
                var dupTitles = list.GroupBy(e => e.Title).Where(g => g.Count() > 1)
                    .Select(g => g.Key + " x" + g.Count()).Take(6);
                ModEntry.Say("CENSUS " + kind + " uniqueIds=" + list.Count
                             + " dupTitles=[" + string.Join(",", dupTitles) + "]");
            }
            try
            {
                var dump = string.Join("\n", Patches.Collect("card")
                    .Select(e => e.Id + "\t" + e.Title));
                var path = Path.Combine(Patches.PatchDir, "census_cards.txt");
                File.WriteAllText(path, dump);
                var buckets = Patches.Collect("card")
                    .GroupBy(e => e.Id.Contains('.') ? e.Id.Substring(0, e.Id.IndexOf('.')) : "<no-dot>")
                    .OrderByDescending(g => g.Count())
                    .Select(g => g.Key + "=" + g.Count());
                ModEntry.Say("CENSUS id buckets: " + string.Join(" ", buckets) + " -> " + path);
            }
            catch (Exception ex) { ModEntry.Say("CENSUS dump failed: " + ex.Message); }

            ModEntry.Say("CENSUS raw AllCards=" + (MegaCrit.Sts2.Core.Models.ModelDb.AllCards?.Count() ?? -1)
                         + " AllRelics=" + (MegaCrit.Sts2.Core.Models.ModelDb.AllRelics?.Count() ?? -1)
                         + " AllPotions=" + (MegaCrit.Sts2.Core.Models.ModelDb.AllPotions?.Count() ?? -1)
                         + " AllEvents=" + (MegaCrit.Sts2.Core.Models.ModelDb.AllEvents?.Count() ?? -1));
        }
        catch (Exception e) { ModEntry.Say("CENSUS failed: " + e.Message); }
    }

    static void DumpPatches()
    {
        try
        {
            var txt = File.Exists(Patches.PatchPath) ? File.ReadAllText(Patches.PatchPath) : "<no patches.json>";
            ModEntry.Say("AUTOTEST patches.json: " + txt.Replace("\n", " ").Replace("\r", ""));
        }
        catch (Exception e) { ModEntry.Say("AUTOTEST read failed: " + e.Message); }
        ModEntry.Say("AUTOTEST done");
    }

    static void Later(Node root, double seconds, Action act)
    {
        try
        {
            var tree = root.GetTree();
            if (tree == null) { act(); return; }
            var t = tree.CreateTimer(seconds);
            t.Timeout += act;
        }
        catch (Exception e) { ModEntry.Say("AUTOTEST timer failed: " + e.Message); }
    }

    static Node? FindFirst(Node root, string name)
    {
        try
        {
            var hits = root.FindChildren(name, "BaseButton", true, false);
            if (hits.Count > 0) return hits[0];
            hits = root.FindChildren(name, "", true, false);
            return hits.Count > 0 ? hits[0] : null;
        }
        catch { return null; }
    }

    static void Shot(Node root, string label)
    {
        try
        {
            var img = root.GetViewport()?.GetTexture()?.GetImage();
            if (img == null) { ModEntry.Say("AUTOTEST shot " + label + " null"); return; }
            var path = Path.Combine(ShotDir, label + ".png");
            img.SavePng(path);
            ModEntry.Say("AUTOTEST shot " + path + " " + img.GetWidth() + "x" + img.GetHeight());
        }
        catch (Exception e) { ModEntry.Say("AUTOTEST shot failed: " + e.Message); }
    }
}
