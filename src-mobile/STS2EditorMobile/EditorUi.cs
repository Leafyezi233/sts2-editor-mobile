using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;

namespace STS2EditorMobile;

/// <summary>
/// Entry button on the main menu + the editor panel itself.
/// Built 100% procedurally (no .pck / no Godot editor required) so it can ship as a dll-only mod.
///
/// All sizes below are authored for the game's fixed 1920x1080 logical canvas and then multiplied
/// by <see cref="Scale"/>. The game letterboxes to 16:9 whatever the window is, so a phone cannot
/// get a wider logical canvas: the only way to stay legible on a 6-7" screen is to grow the UI.
/// </summary>
public static class EditorUi
{
    const string ButtonName = "STS2EM_OpenButton";
    const string PanelName = "STS2EM_Panel";

    static readonly (string kind, string label)[] Tabs =
    {
        ("card", "卡牌 Cards"),
        ("relic", "遗物 Relics"),
        ("potion", "药水 Potions"),
        ("event", "事件 Events"),
    };

    // ---- DPI / device scaling -------------------------------------------------------------

    static float? _forced;
    static float _detected = -1f;

    /// <summary>Force a scale factor (0 or less = back to auto detection). Used by SelfTest.</summary>
    public static void ForceScale(float s)
    {
        _forced = s > 0f ? s : (float?)null;
        ModEntry.Say("UI scale forced -> " + (_forced.HasValue ? _forced.Value.ToString("F2") : "auto"));
    }

    /// <summary>1.0 on a desktop monitor, ~1.8 on a phone (measured by DPI / physical diagonal).</summary>
    public static float Scale
    {
        get
        {
            if (_forced.HasValue) return _forced.Value;
            if (_detected > 0f) return _detected;
            _detected = DetectScale();
            return _detected;
        }
    }

    static float DetectScale()
    {
        try
        {
            var overridePath = System.IO.Path.Combine(Patches.PatchDir, "ui_scale.txt");
            if (System.IO.File.Exists(overridePath))
            {
                var raw = System.IO.File.ReadAllText(overridePath).Trim();
                if (float.TryParse(raw, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var ov) && ov > 0.4f && ov < 4f)
                {
                    ModEntry.Say("UI scale from ui_scale.txt = " + ov.ToString("F2"));
                    return ov;
                }
            }

            var dpi = DisplayServer.ScreenGetDpi();
            var size = DisplayServer.ScreenGetSize();
            double diagIn = 0;
            if (dpi > 1 && size.X > 0 && size.Y > 0)
                diagIn = Math.Sqrt((double)size.X * size.X + (double)size.Y * size.Y) / dpi;

            // Phones report 300-600 dpi and 5-8 inch diagonals; desktop monitors 90-220 dpi, 13+ inch.
            var isPhone = dpi >= 220 || (diagIn > 0 && diagIn < 9.0);
            var s = isPhone ? 1.8f : 1f;
            ModEntry.Say("UI scale auto: dpi=" + dpi + " screen=" + size.X + "x" + size.Y
                         + " diag=" + diagIn.ToString("F1") + "in phone=" + isPhone + " -> " + s.ToString("F2"));
            return s;
        }
        catch (Exception e)
        {
            ModEntry.Say("UI scale detect failed: " + e.Message + " -> 1.00");
            return 1f;
        }
    }

    static int S(int px) => (int)MathF.Round(px * Scale);
    static Vector2 V(int x, int y) => new(S(x), S(y));

    static void Font(Control c, int size) => c.AddThemeFontSizeOverride("font_size", S(size));

    // ---- entry point ----------------------------------------------------------------------

    public static void AttachToMainMenu(NMainMenu menu)
    {
        try
        {
            if (menu == null) return;
            if (menu.HasNode(ButtonName)) return;

            var btn = new Button
            {
                Name = ButtonName,
                Text = "编辑 / EDIT",
                CustomMinimumSize = V(160, 64),
            };
            Font(btn, 22);
            btn.SetAnchorsPreset(Control.LayoutPreset.TopRight);
            btn.Position = new Vector2(-S(180), S(24));
            btn.Pressed += TogglePanel;
            menu.AddChild(btn);
            ModEntry.Say("main-menu button attached");
            if (SelfTest.Enabled) SelfTest.Start();
        }
        catch (Exception e)
        {
            ModEntry.Say("AttachToMainMenu failed: " + e);
        }
    }

    public static void TogglePanel()
    {
        try
        {
            var root = NGame.Instance;
            if (root == null) { ModEntry.Say("NGame.Instance is null"); return; }

            var existing = root.GetNodeOrNull<CanvasLayer>(PanelName);
            if (existing != null) { existing.QueueFree(); return; }

            var layer = BuildPanel();
            layer.Name = PanelName;
            root.AddChild(layer);
            ModEntry.Say("editor panel opened, ui scale=" + Scale.ToString("F2"));
        }
        catch (Exception e)
        {
            ModEntry.Say("TogglePanel failed: " + e);
        }
    }

    static CanvasLayer BuildPanel()
    {
        var layer = new CanvasLayer { Layer = 120 };

        var bg = new ColorRect { Color = new Color(0.06f, 0.06f, 0.09f, 0.97f) };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(bg);

        var margin = new MarginContainer();
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
            margin.AddThemeConstantOverride(side, S(20));
        layer.AddChild(margin);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", S(10));
        margin.AddChild(root);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", S(10));
        root.AddChild(header);

        var title = new Label { Text = "STS2 Editor Mobile", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Font(title, 26);
        header.AddChild(title);

        var patchCount = new Label { Name = "patchcount", Text = "" };
        Font(patchCount, 17);
        header.AddChild(patchCount);

        var journalBtn = new Button { Name = "journal", Text = "日志 / Journal", CustomMinimumSize = V(170, 56) };
        Font(journalBtn, 19);
        journalBtn.Pressed += () =>
        {
            try
            {
                int added = Journal.SyncFromPatches();
                patchCount.Text = "journal +" + added + ", cards " + Journal.Load().missingCards.Count;
                ModEntry.Say("UI journal sync +" + added);
            }
            catch (Exception e) { patchCount.Text = "同步失败：" + e.Message; ModEntry.Say("UI journal failed: " + e.Message); }
        };
        header.AddChild(journalBtn);

        var close = new Button { Name = "close", Text = "关闭 / Close", CustomMinimumSize = V(170, 56) };
        Font(close, 20);
        close.Pressed += () => layer.QueueFree();
        header.AddChild(close);

        var tabBar = new HBoxContainer();
        tabBar.AddThemeConstantOverride("separation", S(8));
        root.AddChild(tabBar);
        var contentButton = new Button { Text = "新卡 / 独立 MOD", CustomMinimumSize = V(220, 56) };
        Font(contentButton, 20);
        contentButton.Pressed += () => ContentEditorUi.Open(layer);
        root.AddChild(contentButton);

        var tabButtons = new List<Button>();

        var searchRow = new HBoxContainer();
        searchRow.AddThemeConstantOverride("separation", S(8));
        root.AddChild(searchRow);

        var search = new LineEdit
        {
            Name = "search",
            PlaceholderText = "搜索名称或 ID / search name or id",
            CustomMinimumSize = V(0, 56),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        Font(search, 20);
        searchRow.AddChild(search);

        var onlyPatched = new CheckButton { Name = "onlypatched", Text = "仅已改", CustomMinimumSize = V(150, 56) };
        Font(onlyPatched, 18);
        searchRow.AddChild(onlyPatched);

        var status = new Label { Text = "loading..." };
        Font(status, 18);
        root.AddChild(status);

        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        root.AddChild(scroll);

        var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", S(6));
        scroll.AddChild(list);

        var state = new PanelState { Kind = "card", Filter = "" };

        List<Entry> LoadEntries(string kind)
        {
            var raw = Patches.Collect(kind);
            // Some mods inject extra models that are not real content (AutoAnthony's portrait
            // catalog alone accounts for hundreds of card-shaped entries). Keep the canonical
            // <KIND>. prefix when it covers most of the set, otherwise show everything.
            var prefix = kind.ToUpperInvariant() + ".";
            var prefixed = raw.Where(e => e.Id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            var usePrefixed = prefixed.Count > 0 && prefixed.Count * 2 >= raw.Count;
            if (usePrefixed && prefixed.Count != raw.Count)
                ModEntry.Say("LIST " + kind + ": " + raw.Count + " entries, " + (raw.Count - prefixed.Count)
                             + " without the " + prefix + " prefix hidden");
            return (usePrefixed ? prefixed : raw)
                .Select(e => new Entry { Kind = e.Kind, Id = e.Id, Title = e.Title, Model = e.Model })
                .OrderBy(e => e.Id, StringComparer.Ordinal)
                .ToList();
        }

        void Rebuild()
        {
            foreach (var child in list.GetChildren()) child.QueueFree();

            PatchFile all;
            try { all = Patches.Load(); }
            catch (Exception ex) { patchCount.Text = "读取失败，文件未修改：" + ex.Message; return; }
            var patched = new HashSet<string>(
                all.cards
                    .Where(c => string.Equals(c.kind ?? "card", state.Kind, StringComparison.OrdinalIgnoreCase))
                    .Select(c => c.id ?? ""),
                StringComparer.OrdinalIgnoreCase);
            patchCount.Text = "补丁 / patches: " + all.cards.Count;

            int shown = 0;
            var f = state.Filter;
            foreach (var e in state.Entries)
            {
                var isPatched = patched.Contains(e.Id);
                if (state.OnlyPatched && !isPatched) continue;
                if (!string.IsNullOrEmpty(f) &&
                    e.Title.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.Id.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;

                var b = new Button
                {
                    Text = (isPatched ? "* " : "") + e.Title + "   " + e.Id,
                    Alignment = HorizontalAlignment.Left,
                    CustomMinimumSize = V(0, 56),
                };
                Font(b, 19);
                b.Name = state.Kind + "_" + shown;
                var captured = e;
                b.Pressed += () => ShowEditor(layer, captured);
                list.AddChild(b);
                shown++;
                if (shown >= 1200) break;
            }
            status.Text = state.Kind + ": total=" + state.Entries.Count + "  showing=" + shown
                          + (state.Entries.Count > shown ? "  (用搜索缩小范围 / search to narrow)" : "")
                          + (state.Entries.Count == 0 ? "  (ModelDb not ready?)" : "");
        }

        void SelectKind(string kind)
        {
            state.Kind = kind;
            state.Entries = LoadEntries(kind);
            for (int i = 0; i < tabButtons.Count; i++)
            {
                var active = string.Equals(Tabs[i].kind, kind, StringComparison.Ordinal);
                tabButtons[i].Modulate = active ? new Color(1f, 1f, 1f) : new Color(0.62f, 0.62f, 0.62f);
            }
            Rebuild();
        }

        foreach (var (kind, label) in Tabs)
        {
            var t = new Button
            {
                Name = "tab_" + kind,
                Text = label,
                CustomMinimumSize = V(0, 54),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            Font(t, 19);
            var k = kind;
            t.Pressed += () => SelectKind(k);
            tabBar.AddChild(t);
            tabButtons.Add(t);
        }

        search.TextChanged += txt => { state.Filter = txt ?? ""; Rebuild(); };
        onlyPatched.Toggled += on => { state.OnlyPatched = on; Rebuild(); };
        SelectKind("card");
        return layer;
    }

    sealed class PanelState
    {
        public string Kind = "card";
        public string Filter = "";
        public bool OnlyPatched;
        public List<Entry> Entries = new();
    }

    /// <summary>Full-screen editor for one entry (card / relic / potion / event).</summary>
    static void ShowEditor(CanvasLayer parent, Entry entry)
    {
        try
        {
            parent.GetNodeOrNull<Control>("detail")?.QueueFree();

            var model = entry.Model;
            if (model == null) { ModEntry.Say("ShowEditor: null model"); return; }

            var id = entry.Id;
            var kind = entry.Kind;
            var card = model as CardModel;
            var origCost = card != null ? Patches.GetCost(card) : 0;
            var origVars = Patches.VarsOf(model);
            var origRaw = Patches.RawDescOf(model);
            int curCost = origCost;
            var curVars = origVars.ToDictionary(v => v.name, v => v.value);

            var panel = new Control { Name = "detail" };
            panel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            parent.AddChild(panel);

            var opaque = new ColorRect { Color = new Color(0.05f, 0.05f, 0.08f, 1f) };
            opaque.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            panel.AddChild(opaque);

            var margin = new MarginContainer();
            margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
                margin.AddThemeConstantOverride(side, S(20));
            panel.AddChild(margin);

            var v = new VBoxContainer();
            v.AddThemeConstantOverride("separation", S(10));
            margin.AddChild(v);

            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", S(10));
            v.AddChild(head);

            var nameLabel = new Label { Text = entry.Title, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            Font(nameLabel, 26);
            head.AddChild(nameLabel);

            var back = new Button { Name = "back", Text = "返回 / Back", CustomMinimumSize = V(160, 56) };
            Font(back, 20);
            back.Pressed += () => panel.QueueFree();
            head.AddChild(back);

            var meta = new Label { Text = id + "   " + MetaOf(model) };
            Font(meta, 15);
            v.AddChild(meta);

            var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            v.AddChild(scroll);
            var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            rows.AddThemeConstantOverride("separation", S(8));
            scroll.AddChild(rows);

            var desc = new RichTextLabel
            {
                Name = "descpreview",
                BbcodeEnabled = true,
                FitContent = true,
                ScrollActive = false,
                CustomMinimumSize = V(0, 90),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            desc.AddThemeFontSizeOverride("normal_font_size", S(19));

            void RefreshDesc() => desc.Text = ToBbcode(Patches.DescOf(model));

            // Preview first: on a phone the steppers push everything else off-screen,
            // and the preview is the thing you want to watch while tapping +/-.
            rows.AddChild(desc);
            RefreshDesc();

            if (card != null)
            {
                rows.AddChild(Stepper("费用 / Cost", curCost, 1,
                    x => { curCost = (int)x; Patches.SetCost(card, curCost); RefreshDesc(); }));
            }

            foreach (var (vn, vv) in origVars)
            {
                var varName = vn;
                var start = vv;
                rows.AddChild(Stepper("数值 / " + varName, start, 1,
                    x => { curVars[varName] = x; Patches.SetVar(model, varName, x); RefreshDesc(); }));
            }

            if (origVars.Count == 0)
            {
                var none = new Label { Text = "此项没有可编辑数值 / no editable vars" };
                Font(none, 18);
                rows.AddChild(none);
            }

            // A text field inline here is unusable on a phone (the soft keyboard eats half the
            // screen and the field scrolls away), so the template gets its own full-screen page.
            var curDescRaw = origRaw;
            var descEditBtn = new Button { Name = "descedit", Text = "编辑描述文本 / Edit description", CustomMinimumSize = V(0, 56) };
            Font(descEditBtn, 19);
            descEditBtn.Pressed += () => ShowTextEditor(parent, "描述文本 / Description text", curDescRaw, txt =>
            {
                if (Patches.OverrideDescription(model, txt))
                {
                    curDescRaw = txt;
                    RefreshDesc();
                }
            });
            rows.AddChild(descEditBtn);

            var footer = new HBoxContainer();
            footer.AddThemeConstantOverride("separation", S(10));
            v.AddChild(footer);

            var saveLabel = new Label { Text = "", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            Font(saveLabel, 16);
            footer.AddChild(saveLabel);

            var save = new Button { Name = "save", Text = "保存 / Save", CustomMinimumSize = V(190, 60) };
            Font(save, 20);
            save.Pressed += () =>
            {
                try
                {
                    var pf = Patches.Load();
                    bool Matches(CardPatch p) => string.Equals(p.id, id, StringComparison.OrdinalIgnoreCase) && string.Equals(p.kind ?? "card", kind, StringComparison.OrdinalIgnoreCase);
                    var previousDescription = pf.cards.FirstOrDefault(Matches)?.description;
                    pf.cards.RemoveAll(Matches);
                    var newDesc = curDescRaw;
                    var descChanged = !string.IsNullOrWhiteSpace(newDesc) && newDesc != origRaw;
                    pf.cards.Add(new CardPatch
                    {
                        kind = kind,
                        id = id,
                        cost = card != null ? curCost : null,
                        vars = curVars.ToDictionary(k => k.Key, k => (double)k.Value),
                        description = SafeJsonFile.SavedDescription(previousDescription, origRaw, newDesc),
                    });
                    Patches.Save(pf);
                    if (descChanged) Patches.OverrideDescription(model, newDesc);
                    RefreshDesc();
                    saveLabel.Text = "已保存 / saved: " + id;
                }
                catch (Exception ex) { saveLabel.Text = "保存失败：" + ex.Message; ModEntry.Say("UI save failed: " + ex); }
            };
            footer.AddChild(save);

            var reset = new Button { Name = "reset", Text = "还原 / Reset", CustomMinimumSize = V(190, 60) };
            Font(reset, 20);
            reset.Pressed += () =>
            {
                try
                {
                    var pf = Patches.Load();
                    pf.cards.RemoveAll(c => string.Equals(c.id, id, StringComparison.OrdinalIgnoreCase) && string.Equals(c.kind ?? "card", kind, StringComparison.OrdinalIgnoreCase));
                    Patches.Save(pf);
                    if (card != null) Patches.SetCost(card, origCost);
                    foreach (var kv in origVars) Patches.SetVar(model, kv.name, kv.value);
                    panel.QueueFree();
                    ShowEditor(parent, entry);
                }
                catch (Exception ex) { saveLabel.Text = "还原失败：" + ex.Message; ModEntry.Say("UI reset failed: " + ex); }
            };
            footer.AddChild(reset);
        }
        catch (Exception e)
        {
            ModEntry.Say("ShowEditor failed: " + e);
        }
    }

    /// <summary>Full-screen text page: one big TextEdit, apply or cancel.</summary>
    static void ShowTextEditor(CanvasLayer parent, string title, string initial, Action<string> onApply)
    {
        try
        {
            parent.GetNodeOrNull<Control>("textedit_editor")?.QueueFree();

            var panel = new Control { Name = "textedit_editor" };
            panel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            parent.AddChild(panel);

            var opaque = new ColorRect { Color = new Color(0.05f, 0.05f, 0.08f, 1f) };
            opaque.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            panel.AddChild(opaque);

            var margin = new MarginContainer();
            margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
                margin.AddThemeConstantOverride(side, S(20));
            panel.AddChild(margin);

            var v = new VBoxContainer();
            v.AddThemeConstantOverride("separation", S(10));
            margin.AddChild(v);

            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", S(10));
            v.AddChild(head);

            var label = new Label { Text = title, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            Font(label, 24);
            head.AddChild(label);

            var cancel = new Button { Name = "textcancel", Text = "取消 / Cancel", CustomMinimumSize = V(150, 56) };
            Font(cancel, 20);
            cancel.Pressed += () => panel.QueueFree();
            head.AddChild(cancel);

            var hint = new Label { Text = "保留 {占位符:diff()} 与 [gold]…[/gold] 标记 / keep placeholders and tags" };
            Font(hint, 14);
            v.AddChild(hint);

            var te = new TextEdit
            {
                Name = "textedit",
                Text = initial,
                WrapMode = TextEdit.LineWrappingMode.Boundary,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            };
            Font(te, 20);
            v.AddChild(te);

            var apply = new Button { Name = "textapply", Text = "应用 / Apply", CustomMinimumSize = V(0, 60) };
            Font(apply, 22);
            apply.Pressed += () =>
            {
                try { onApply(te.Text); } catch (Exception e) { ModEntry.Say("text apply failed: " + e.Message); }
                panel.QueueFree();
            };
            v.AddChild(apply);
        }
        catch (Exception e) { ModEntry.Say("ShowTextEditor failed: " + e); }
    }

    static string MetaOf(object model)
    {
        var parts = new List<string>();
        try
        {
            var t = model.GetType();
            foreach (var name in new[] { "Type", "Rarity", "TargetType" })
            {
                var p = t.GetProperty(name);
                if (p == null) continue;
                var val = p.GetValue(model);
                if (val != null) parts.Add(name.ToLowerInvariant() + "=" + val);
            }
        }
        catch { }
        return string.Join("  ", parts);
    }

    static Control Stepper(string label, decimal start, decimal step, Action<decimal> onChange)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", S(8));

        var name = new Label { Text = label, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Font(name, 20);
        row.AddChild(name);

        var minus = new Button { Name = "minus", Text = "-", CustomMinimumSize = V(72, 56) };
        Font(minus, 24);
        row.AddChild(minus);

        var value = new Label
        {
            Text = start.ToString(),
            CustomMinimumSize = V(96, 56),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Font(value, 22);
        row.AddChild(value);

        var plus = new Button { Name = "plus", Text = "+", CustomMinimumSize = V(72, 56) };
        Font(plus, 24);
        row.AddChild(plus);

        var cur = start;
        minus.Pressed += () => { cur -= step; value.Text = cur.ToString(); onChange(cur); };
        plus.Pressed += () => { cur += step; value.Text = cur.ToString(); onChange(cur); };
        return row;
    }

    static readonly Regex Tag = new(@"\[/?(?<t>[a-zA-Z][a-zA-Z0-9_=#,\s]*)\]", RegexOptions.Compiled);

    static readonly Dictionary<string, string> Colors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gold"] = "#e8c547", ["blue"] = "#6cb6ff", ["red"] = "#ff6b6b",
        ["green"] = "#7ddc7d", ["purple"] = "#c48cff", ["orange"] = "#ffa64d",
        ["pink"] = "#ff8fc7", ["aqua"] = "#63d8d8", ["white"] = "#ffffff",
        ["gray"] = "#a0a0a0", ["grey"] = "#a0a0a0",
    };

    /// <summary>Game text uses its own [gold]...[/gold] markup; translate to Godot bbcode so it renders.</summary>
    static string ToBbcode(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return Tag.Replace(text, m =>
        {
            var raw = m.Value;
            var name = m.Groups["t"].Value;
            var closing = raw.StartsWith("[/");
            if (Colors.TryGetValue(name, out var hex))
                return closing ? "[/color]" : "[color=" + hex + "]";
            return "";
        });
    }
}