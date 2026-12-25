using System;
using Godot;

namespace STS2EditorMobile;

// Presentation only: draft/export/gameplay semantics remain in the caller.
internal static class ContentUiLayout
{
    internal static float Scale => OS.HasFeature("android") ? Math.Max(1.8f, EditorUi.Scale) : EditorUi.Scale;
    internal static int Pixels(int value) => (int)MathF.Round(value * Scale);
    internal static Vector2 FieldSize => new(0, Pixels(64));

    internal static bool IsNarrow(Node anchor) => anchor.IsInsideTree() &&
        anchor.GetViewport().GetVisibleRect().Size.X <= Pixels(520);

    static StyleBoxFlat Surface(Color color, int inset = 14, bool compact = false)
    {
        if (compact) inset = Math.Min(inset, 4); // Do not indent 18px five times inside a nested option on a phone.
        return new StyleBoxFlat
        {
            BgColor = color,
            CornerRadiusTopLeft = Pixels(10),
            CornerRadiusTopRight = Pixels(10),
            CornerRadiusBottomLeft = Pixels(10),
            CornerRadiusBottomRight = Pixels(10),
            ContentMarginLeft = Pixels(inset),
            ContentMarginRight = Pixels(inset),
            ContentMarginTop = Pixels(12),
            ContentMarginBottom = Pixels(12)
        };
    }

    internal static Button ActionButton(string text, Action action)
    {
        var b = new Button
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(0, Pixels(68)),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        if (text.StartsWith("删除"))
            b.AddThemeStyleboxOverride("normal", Surface(new Color(.30f, .12f, .15f)));
        else if (text.StartsWith("保存") || text.StartsWith("应用") || text.StartsWith("导出"))
            b.AddThemeStyleboxOverride("normal", Surface(new Color(.10f, .29f, .34f)));
        b.Pressed += action;
        return b;
    }

    // Compact horizontal touch buttons for mobile reorder/delete bars without horizontal clipping.
    internal static Button CompactButton(string text, Action action)
    {
        var b = ActionButton(text, action);
        b.CustomMinimumSize = new Vector2(0, Pixels(60));
        b.AutowrapMode = TextServer.AutowrapMode.Off;
        b.ClipText = true;
        b.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        return b;
    }

    internal static void HideSoftKeyboard()
    {
        try
        {
            if (!DisplayServer.HasFeature(DisplayServer.Feature.VirtualKeyboard)) return;
            if (DisplayServer.VirtualKeyboardGetHeight() > 0)
                DisplayServer.VirtualKeyboardHide();
        }
        catch { /* Desktop or headless runtimes may not expose virtual keyboard APIs. */ }
    }

    internal static VBoxContainer Section(VBoxContainer parent, string title)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Surface(new Color(.09f, .11f, .16f), 18, IsNarrow(parent)));
        parent.AddChild(panel);
        var body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        panel.AddChild(body);
        var label = new Label { Text = title, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeFontSizeOverride("font_size", Pixels(27));
        label.AddThemeColorOverride("font_color", new Color(.63f, .85f, .94f));
        body.AddChild(label);
        return body;
    }

    // Large +/- targets supplement the SpinBox arrows; typing still works.
    internal static void AddNumber(VBoxContainer parent, SpinBox number)
    {
        bool narrow = IsNarrow(parent);
        var row = new HBoxContainer();
        if (narrow) parent.AddChild(number);
        parent.AddChild(row);
        var minus = ActionButton("−", () => number.Value -= number.Step);
        var plus = ActionButton("+", () => number.Value += number.Step);
        foreach (var b in new[] { minus, plus })
        {
            b.SizeFlagsHorizontal = Control.SizeFlags.Fill;
            b.CustomMinimumSize = new Vector2(Pixels(68), Pixels(68));
        }
        number.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(minus);
        if (!narrow) row.AddChild(number);
        row.AddChild(plus);
    }

    internal static TextEdit Narrative(VBoxContainer parent, string value)
    {
        var text = new TextEdit
        {
            Text = value,
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            CustomMinimumSize = new Vector2(0, Pixels(144)),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        parent.AddChild(text);
        return text;
    }

    internal static void Reveal(Control target)
    {
        // EnsureControlVisible on a huge VBox would scroll its bottom into view.
        var first = target.GetChildCount() > 0 ? target.GetChild(0) as Control : target;
        for (Node n = target.GetParent(); n != null; n = n.GetParent())
            if (n is ScrollContainer scroll && first != null)
            {
                Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(first) && first.IsInsideTree())
                        scroll.EnsureControlVisible(first);
                }).CallDeferred();
                break;
            }
    }

    internal static VBoxContainer CreateBody(CanvasLayer layer, string title, Action close, Label notice = null)
    {
        bool narrow = IsNarrow(layer);
        StyleBoxFlat Background(Color color) => Surface(color, 14, narrow);
        var theme = new Theme { DefaultFontSize = Pixels(24) };
        foreach (var type in new[] { "Label", "Button", "OptionButton", "CheckButton", "LineEdit", "TextEdit", "PopupMenu" })
            theme.SetFontSize("font_size", type, Pixels(24));
        foreach (var type in new[] { "VBoxContainer", "HBoxContainer" })
            theme.SetConstant("separation", type, Pixels(14));
        theme.SetConstant("v_separation", "PopupMenu", Pixels(24));
        theme.SetConstant("scrollbar_width", "VScrollBar", Pixels(24));
        theme.SetStylebox("normal", "Button", Background(new Color(.16f, .20f, .28f)));
        theme.SetStylebox("hover", "Button", Background(new Color(.23f, .33f, .43f)));
        theme.SetStylebox("pressed", "Button", Background(new Color(.08f, .36f, .44f)));
        theme.SetStylebox("disabled", "Button", Background(new Color(.12f, .13f, .16f)));
        var focus = Background(new Color(0, 0, 0, 0));
        focus.BorderColor = new Color(.45f, .82f, 1f);
        focus.SetBorderWidthAll(Pixels(2));
        theme.SetStylebox("focus", "Button", focus);
        foreach (var type in new[] { "LineEdit", "TextEdit" })
            theme.SetStylebox("normal", type, Background(new Color(.045f, .06f, .09f)));

        var frame = new MarginContainer { Theme = theme };
        layer.AddChild(frame);
        frame.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        int baseBottom = Pixels(24);
        foreach (var side in new[] { "left", "right", "top", "bottom" })
            frame.AddThemeConstantOverride("margin_" + side, Pixels(narrow && (side == "left" || side == "right") ? 8 : 24));
        var layout = new VBoxContainer();
        frame.AddChild(layout);
        layout.AddChild(new Label
        {
            Text = title,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        });
        // Give navigation its own row. Never require two fixed 180px targets plus the title.
        var header = new HBoxContainer();
        layout.AddChild(header);
        var back = ActionButton("返回", () => { HideSoftKeyboard(); close(); });
        back.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        header.AddChild(back);
        // Enter the actual form's focus chain, not the separate full-screen backdrop.
        // Without this handoff Tab cannot reach form controls after opening a dialog.
        if (layer.GetNodeOrNull<Control>("authoring_backdrop") is Control backdrop)
        {
            back.GrabFocus();
            if (back.HasFocus()) backdrop.FocusMode = Control.FocusModeEnum.None;
        }
        if (notice != null)
        {
            // A long graph diagnostic or export path must not push the entire form off a phone.
            // Keep a compact pinned summary; the complete original text opens in its own scroll area.
            var resultRow = new HBoxContainer();
            layout.AddChild(resultRow);
            notice.Name = "project_status";
            notice.MaxLinesVisible = narrow ? 1 : 2;
            notice.ClipText = true;
            notice.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            resultRow.AddChild(notice);
            var details = ActionButton("详情", () => { HideSoftKeyboard(); ContentAuthoringUi.ShowNotice(layer, notice.Text); });
            details.Name = "status_details";
            details.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
            details.CustomMinimumSize = new Vector2(0, Pixels(48));
            resultRow.AddChild(details);
        }
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            FollowFocus = true
        };
        layout.AddChild(scroll);
        var actions = ActionButton("到底部 ↓", () => { HideSoftKeyboard(); scroll.ScrollVertical = int.MaxValue; });
        actions.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        header.AddChild(actions);

        var padding = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        padding.AddThemeConstantOverride("margin_right", Pixels(narrow ? 3 : 12));
        padding.AddThemeConstantOverride("margin_bottom", Pixels(24));
        scroll.AddChild(padding);
        var body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        padding.AddChild(body);

        // Mobile soft-keyboard avoidance without Node subclassing (no Godot.SourceGenerators required).
        AttachSoftKeyboardGuard(layer, frame, scroll, baseBottom);

        return body;
    }

    private static void AttachSoftKeyboardGuard(CanvasLayer layer, MarginContainer frame, ScrollContainer scroll, int baseBottomMargin)
    {
        if (!DisplayServer.HasFeature(DisplayServer.Feature.VirtualKeyboard)) return;
        int lastKeyboardPx = -1;
        var timer = new Godot.Timer
        {
            Name = "mobile_keyboard_guard",
            WaitTime = 0.12,
            OneShot = false,
            Autostart = true
        };
        timer.Timeout += () =>
        {
            if (!GodotObject.IsInstanceValid(frame) || !GodotObject.IsInstanceValid(scroll) || !frame.IsInsideTree())
                return;
            int rawHeight;
            try { rawHeight = DisplayServer.VirtualKeyboardGetHeight(); }
            catch { return; }
            if (rawHeight == lastKeyboardPx) return;
            lastKeyboardPx = rawHeight;

            int inset = baseBottomMargin;
            if (rawHeight > 0)
            {
                var windowSize = DisplayServer.WindowGetSize();
                var visibleSize = frame.GetViewport().GetVisibleRect().Size;
                float ratio = windowSize.Y > 0 ? visibleSize.Y / windowSize.Y : 1f;
                int logicalKb = (int)MathF.Ceiling(rawHeight * ratio);
                int maxInset = Math.Max(baseBottomMargin, (int)visibleSize.Y - Pixels(180));
                inset = Math.Clamp(baseBottomMargin + logicalKb, baseBottomMargin, maxInset);
            }
            frame.AddThemeConstantOverride("margin_bottom", inset);

            if (rawHeight > 0 && frame.GetViewport()?.GuiGetFocusOwner() is Control focused &&
                GodotObject.IsInstanceValid(focused) && scroll.IsAncestorOf(focused))
            {
                Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(scroll) && GodotObject.IsInstanceValid(focused) && focused.IsInsideTree())
                        scroll.EnsureControlVisible(focused);
                }).CallDeferred();
            }
        };
        layer.AddChild(timer);
    }
}
