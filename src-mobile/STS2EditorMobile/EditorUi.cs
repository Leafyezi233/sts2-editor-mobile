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
        ("card", "卡牌"),
        ("relic", "遗物"),
        ("potion", "药水"),
        ("event", "事件"),
        ("character", "角色"),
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
            btn.Pressed += TogglePanel;
            menu.AddChild(btn);
            // Offsets are relative to the menu; Position is in the parent's coordinates.
            btn.SetAnchorsPreset(Control.LayoutPreset.TopRight);
            btn.OffsetLeft = -S(180);
            btn.OffsetTop = S(24);
            btn.OffsetRight = -S(20);
            btn.OffsetBottom = S(88);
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

        var journalBtn = new Button { Name = "journal", Text = "记录快照", CustomMinimumSize = V(170, 56) };
        Font(journalBtn, 19);
        journalBtn.Pressed += () =>
        {
            try
            {
                int added = Journal.SyncFromPatches();
                patchCount.Text = "新增快照 " + added + "，历史 " + Journal.Load().missingCards.Count;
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
        var contentButton = new Button { Name = "content_projects", Text = "我的内容包 · 编辑事件 / 角色 / 遗物 / 卡牌", CustomMinimumSize = V(220, 56) };
        Font(contentButton, 20);
        contentButton.Pressed += () => ContentAuthoringUi.Open(layer);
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

        var onlyPatched = new CheckButton { Name = "onlypatched", Text = "仅有补丁", CustomMinimumSize = V(150, 56) };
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
            // catalog alone accounts for hundreds of card-shaped entries). Rank original
            // models first without hiding third-party models from search.
            var prefix = kind.ToUpperInvariant() + ".";
            return raw.OrderByDescending(e => e.IsOriginal)
                .ThenByDescending(e => e.Id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .ThenBy(e => e.Id, StringComparer.Ordinal)
                .ToList();
        }

        void Rebuild()
        {
            foreach (var child in list.GetChildren()) child.QueueFree();

            var all = new PatchFile();
            try { all = Patches.Load(); patchCount.Text = "已存补丁: " + all.cards.Count; }
            catch (Exception ex) { patchCount.Text = "读取失败，文件未修改：" + ex.Message; }
            var patched = new HashSet<string>(
                all.cards
                    .Where(c => LegacyPatchPolicy.KindOf(c) == state.Kind)
                    .Select(c => c.id ?? ""),
                StringComparer.OrdinalIgnoreCase);
            int shown = 0;
            var f = state.Filter;
            foreach (var e in state.Entries)
            {
                var isPatched = e.IsOriginal && LegacyPatchPolicy.EditableKind(e.Kind) && patched.Contains(e.Id);
                if (state.OnlyPatched && !isPatched) continue;
                if (!string.IsNullOrEmpty(f) &&
                    e.Title.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.Id.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0) continue;

                var b = new Button
                {
                    Text = (e.ConflictingId ? "[ID 冲突·只读] " : !e.IsOriginal ? "[第三方·只读] " : isPatched ? "* " : "") + e.Title + "   " + e.Id,
                    Alignment = HorizontalAlignment.Left,
                    CustomMinimumSize = V(0, 56),
                };
                Font(b, 19);
                b.Name = state.Kind + "_" + shown;
                var captured = e;
                b.Pressed += () => ShowEditor(layer, captured, Rebuild);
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
            onlyPatched.Disabled = !LegacyPatchPolicy.EditableKind(kind);
            if (onlyPatched.Disabled)
            {
                onlyPatched.SetPressedNoSignal(false);
                state.OnlyPatched = false;
            }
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
    static void ShowEditor(CanvasLayer parent, Entry entry, Action onBack)
    {
        try
        {
            parent.GetNodeOrNull<Control>("detail")?.QueueFree();

            var model = entry.Model;
            if (model == null) { ModEntry.Say("ShowEditor: null model"); return; }

            var id = entry.Id;
            var kind = entry.Kind;
            var fields = Patches.EditableFields(kind, model);
            bool readOnly = entry.ConflictingId || !entry.IsOriginal || !LegacyPatchPolicy.EditableKind(kind) ||
                (kind is "character" or "event" or "potion" && fields.Vars.Count == 0);
            var originalText = Patches.RawDescOf(model);
            CardPatch? previous = null;
            LegacyPatchPolicy.Diagnosis? diagnosis = null;
            string? loadError = null;
            CardPatch[] records = Array.Empty<CardPatch>();
            try
            {
                records = Patches.Load().cards.Where(p => LegacyPatchPolicy.Matches(p, kind, id)).ToArray();
                if (records.Length > 1) throw new System.IO.InvalidDataException("同一 ID 有重复补丁，不会合并或回放。");
                if (records.Length == 1 && entry.IsOriginal && !entry.ConflictingId)
                {
                    diagnosis = LegacyPatchPolicy.Diagnose(records[0], fields);
                    if (diagnosis.Issues.Count == 0) previous = records[0];
                }
            }
            catch (Exception e) { loadError = e.Message; }

            int? changedCost = null;
            var changedVars = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            var previewVars = fields.Vars.ToDictionary(x => x.Key, x => x.Value.Before, StringComparer.OrdinalIgnoreCase);
            if (previous != null)
                foreach (var (name, value) in previous.vars) previewVars[name] = (decimal)value;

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
            back.Pressed += () => { panel.QueueFree(); onBack(); };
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

            void RefreshDesc() => desc.Text = ToBbcode(Patches.Preview(model, originalText, previewVars));

            rows.AddChild(desc);
            RefreshDesc();

            string scope = entry.ConflictingId ? "不同模型占用同一 ID，因此此项只读。" : !entry.IsOriginal ? "第三方模型只读；自建内容请回独立创作入口编辑。" : kind switch
            {
                "character" when !readOnly => "仅改铁甲战士新开局的生命上限、满血起始生命和金币；不改进行中的存档，其他角色只读。",
                "character" => "这个原版角色只读；当前仅特定版本的铁甲战士支持两个开局数值。",
                "event" when !readOnly => "仅开放已核对的原版事件数值；描述、选项、分支、奖励脚本和事件池只读。",
                "event" => "这个原版事件没有通过当前版本白名单验证的可写字段。",
                "potion" when !readOnly => "仅开放已核对的原版药水数值；不能新建药水或修改行为脚本。",
                "potion" => "这瓶原版药水没有通过当前版本白名单验证的可写字段。",
                _ => "只修改此模型当前可访问的现有字段；不修改行为脚本。"
            };
            var scopeLabel = new Label { Text = scope, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            Font(scopeLabel, 16);
            rows.AddChild(scopeLabel);
            var patchHint = new Label
            {
                Text = "预览不修改游戏。保存或移除后需重启游戏；本地补丁不会随独立包导出。",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            Font(patchHint, 16);
            rows.AddChild(patchHint);

            void Note(string text)
            {
                var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
                Font(label, 16);
                rows.AddChild(label);
            }

            if (loadError != null) Note("现有补丁无法使用：" + loadError);
            if (readOnly && records.Length > 0)
                Note("发现这个 ID 的旧补丁。此版不回放这些补丁，原文仍在 patches.json；可以显式归档，不会删除旧数据。");
            if (records.Any(record => record.description != null))
            {
                var shared = Patches.KnownSharedDescriptionModels(entry);
                if (shared.Length > 0) Note("发现共用描述键的其他模型：" + string.Join("、", shared));
                Note("旧描述没有语言标记且可能涉及共享键或格式；原文会保留，不会在当前语言覆盖游戏文本。");
            }

            bool needsMigration = diagnosis is { Issues.Count: > 0 };
            if (needsMigration && diagnosis != null)
            {
                Note("以下字段不支持，原记录不会回放：" + string.Join("；", diagnosis.Issues));
                Note(diagnosis.Kept.Count == 0 ? "没有可迁移字段。" : "可恢复字段：" + string.Join("；", diagnosis.Kept));
            }
            if (!readOnly && loadError == null && !needsMigration)
            {
                if (fields.Cost is { Before: >= 0 } cost)
                    rows.AddChild(Stepper("费用 / Cost", previous?.cost ?? cost.Before, 1,
                        x => changedCost = (int)x, 0, int.MaxValue));
                else if (kind == "card")
                    Note("基础费用不可编辑（特殊费用或当前版本没有可写字段）。");

                foreach (var name in fields.Vars.Keys)
                {
                    var field = fields.Vars[name];
                    var label = name switch
                    {
                        StockPatchCapabilities.StartingHp => "开局生命上限与当前生命",
                        StockPatchCapabilities.StartingGold => "开局金币",
                        _ => "数值 / " + name
                    };
                    rows.AddChild(Stepper(label, previewVars[name], 1,
                        x => { changedVars[name] = x; previewVars[name] = x; RefreshDesc(); },
                        field.Min ?? decimal.MinValue, field.Max ?? decimal.MaxValue));
                }
                if (fields.Vars.Count == 0) Note("此项没有可写数值。");
                Note("描述只读；当前没有可核实的独占本地化键和格式支持。");
            }
            if (readOnly && records.Length == 0) return;

            var saveLabel = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            Font(saveLabel, 16);
            rows.AddChild(saveLabel);

            var footer = new HBoxContainer();
            footer.AddThemeConstantOverride("separation", S(10));
            v.AddChild(footer);

            var reset = new Button { Name = "reset", Text = "归档并停用补丁", CustomMinimumSize = V(190, 60), Disabled = records.Length == 0 };
            Font(reset, 18);
            bool finishedArchive = false;
            void Archive(CardPatch? replacement, string success)
            {
                if (finishedArchive) return;
                try
                {
                    if (replacement != null) LegacyPatchPolicy.Plan(replacement, Patches.EditableFields(kind, model));
                    var pf = Patches.Load();
                    LegacyPatchPolicy.ArchiveAndReplace(pf, kind, id, records, replacement);
                    Patches.Save(pf);
                    finishedArchive = true;
                    reset.Disabled = true;
                    saveLabel.Text = success + "。原记录已保留于 patches.json 的 archivedPatches；返回后可继续编辑。";
                }
                catch (Exception ex) { saveLabel.Text = "操作失败：" + ex.Message; ModEntry.Say("UI archive failed: " + ex); }
            }

            if (!readOnly && needsMigration && diagnosis is { Kept.Count: > 0 } migratable)
            {
                Note("仅在你选择下方迁移时，才保存可恢复字段；完整旧记录会同时归档。");
                var migrate = new Button { Name = "migrate", Text = "仅迁移可恢复字段", CustomMinimumSize = V(190, 60) };
                Font(migrate, 18);
                migrate.Pressed += () =>
                {
                    Archive(migratable.Recoverable, "可恢复字段已保存，重启时应用");
                    if (finishedArchive) migrate.Disabled = true;
                };
                footer.AddChild(migrate);
            }
            else if (!readOnly && loadError == null && !needsMigration)
            {
                var save = new Button { Name = "save", Text = "保存 / Save", CustomMinimumSize = V(190, 60),
                    Disabled = fields.Cost is not { Before: >= 0 } && fields.Vars.Count == 0 };
                Font(save, 20);
                save.Pressed += () =>
                {
                    if (finishedArchive) { saveLabel.Text = "补丁已归档，请返回后再编辑。"; return; }
                    try
                    {
                        if (changedCost == null && changedVars.Count == 0)
                        {
                            saveLabel.Text = "没有修改。";
                            return;
                        }
                        var draft = LegacyPatchPolicy.Draft(previous, kind, id, changedCost, changedVars);
                        LegacyPatchPolicy.Plan(draft, Patches.EditableFields(kind, model));
                        var pf = Patches.Load();
                        LegacyPatchPolicy.RequireUnchanged(pf, kind, id, records);
                        LegacyPatchPolicy.Replace(pf, kind, id, draft);
                        Patches.Save(pf);
                        previous = draft;
                        records = new[] { draft };
                        changedCost = null;
                        changedVars.Clear();
                        reset.Disabled = false;
                        saveLabel.Text = "已保存；重启时应用。";
                    }
                    catch (Exception ex) { saveLabel.Text = "保存失败：" + ex.Message; ModEntry.Say("UI save failed: " + ex); }
                };
                footer.AddChild(save);
            }

            reset.Pressed += () => Archive(null, "已归档，重启后不再应用此补丁");
            if (records.Length > 0 || (!readOnly && loadError == null && !needsMigration)) footer.AddChild(reset);
        }
        catch (Exception e)
        {
            ModEntry.Say("ShowEditor failed: " + e);
        }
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

    static Control Stepper(string label, decimal start, decimal step, Action<decimal> onChange,
        decimal lower = decimal.MinValue, decimal upper = decimal.MaxValue)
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
        void UpdateButtons()
        {
            minus.Disabled = cur <= lower;
            plus.Disabled = cur >= upper;
        }
        void Move(decimal delta)
        {
            decimal next;
            try { next = Math.Clamp(cur + delta, lower, upper); }
            catch (OverflowException) { next = delta > 0 ? upper : lower; }
            if (next == cur) return;
            cur = next;
            value.Text = cur.ToString();
            onChange(cur);
            UpdateButtons();
        }
        UpdateButtons();
        minus.Pressed += () => Move(-step);
        plus.Pressed += () => Move(step);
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