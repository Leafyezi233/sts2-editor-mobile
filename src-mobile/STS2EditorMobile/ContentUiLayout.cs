using System;
using Godot;

namespace STS2EditorMobile;

// Presentation only: draft/export/gameplay semantics remain in the caller.
internal static class ContentUiLayout
{
    internal static float Scale => OS.HasFeature("android") ? Math.Max(1.8f, EditorUi.Scale) : EditorUi.Scale;
    internal static int Pixels(int value) => (int)MathF.Round(value * Scale);
    internal static Vector2 FieldSize => new(0, Pixels(64));

    static StyleBoxFlat Surface(Color color, int inset = 14)
    {
        return new StyleBoxFlat {
            BgColor = color, CornerRadiusTopLeft = Pixels(10), CornerRadiusTopRight = Pixels(10),
            CornerRadiusBottomLeft = Pixels(10), CornerRadiusBottomRight = Pixels(10),
            ContentMarginLeft = Pixels(inset), ContentMarginRight = Pixels(inset),
            ContentMarginTop = Pixels(12), ContentMarginBottom = Pixels(12)
        };
    }

    internal static Button ActionButton(string text, Action action)
    {
        var b = new Button { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(0, Pixels(68)), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        if (text.StartsWith("删除"))
            b.AddThemeStyleboxOverride("normal", Surface(new Color(.30f,.12f,.15f)));
        else if (text.StartsWith("保存") || text.StartsWith("应用") || text.StartsWith("导出"))
            b.AddThemeStyleboxOverride("normal", Surface(new Color(.10f,.29f,.34f)));
        b.Pressed += action;
        return b;
    }

    internal static VBoxContainer Section(VBoxContainer parent, string title)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Surface(new Color(.09f,.11f,.16f), 18));
        parent.AddChild(panel);
        var body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        panel.AddChild(body);
        var label = new Label { Text = title, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeFontSizeOverride("font_size", Pixels(27));
        label.AddThemeColorOverride("font_color", new Color(.63f,.85f,.94f));
        body.AddChild(label);
        return body;
    }

    // Large +/- targets supplement the SpinBox arrows; typing still works.
    internal static void AddNumber(VBoxContainer parent, SpinBox number)
    {
        var row = new HBoxContainer(); parent.AddChild(row);
        var minus = ActionButton("−", () => number.Value -= number.Step);
        var plus = ActionButton("+", () => number.Value += number.Step);
        foreach (var b in new[] { minus, plus }) {
            b.SizeFlagsHorizontal = Control.SizeFlags.Fill;
            b.CustomMinimumSize = new Vector2(Pixels(68), Pixels(68));
        }
        number.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(minus); row.AddChild(number); row.AddChild(plus);
    }

    internal static TextEdit Narrative(VBoxContainer parent, string value)
    {
        var text = new TextEdit { Text = value, WrapMode = TextEdit.LineWrappingMode.Boundary,
            CustomMinimumSize = new Vector2(0, Pixels(144)), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        parent.AddChild(text);
        return text;
    }

    internal static void Reveal(Control target)
    {
        // EnsureControlVisible on a huge VBox would scroll its bottom into view.
        var first=target.GetChildCount()>0?target.GetChild(0) as Control:target;
        for(Node n=target.GetParent();n!=null;n=n.GetParent())
            if(n is ScrollContainer scroll && first!=null) {
                Callable.From(()=>{ if(GodotObject.IsInstanceValid(first) && first.IsInsideTree()) scroll.EnsureControlVisible(first); }).CallDeferred();
                break;
            }
    }

    internal static VBoxContainer CreateBody(CanvasLayer layer, string title, Action close, Label notice=null)
    {
        var theme = new Theme { DefaultFontSize = Pixels(24) };
        foreach (var type in new[] { "Label", "Button", "OptionButton", "CheckButton", "LineEdit", "TextEdit", "PopupMenu" })
            theme.SetFontSize("font_size", type, Pixels(24));
        foreach (var type in new[] { "VBoxContainer", "HBoxContainer" })
            theme.SetConstant("separation", type, Pixels(14));
        theme.SetConstant("v_separation", "PopupMenu", Pixels(24));
        theme.SetConstant("scrollbar_width", "VScrollBar", Pixels(24));
        theme.SetStylebox("normal", "Button", Surface(new Color(.16f,.20f,.28f)));
        theme.SetStylebox("hover", "Button", Surface(new Color(.23f,.33f,.43f)));
        theme.SetStylebox("pressed", "Button", Surface(new Color(.08f,.36f,.44f)));
        theme.SetStylebox("disabled", "Button", Surface(new Color(.12f,.13f,.16f)));
        var focus = Surface(new Color(0,0,0,0));
        focus.BorderColor = new Color(.45f,.82f,1f);
        focus.SetBorderWidthAll(Pixels(2));
        theme.SetStylebox("focus", "Button", focus);
        foreach (var type in new[] { "LineEdit", "TextEdit" })
            theme.SetStylebox("normal", type, Surface(new Color(.045f,.06f,.09f)));

        var frame = new MarginContainer { Theme = theme };
        layer.AddChild(frame);
        frame.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right", "top", "bottom" })
            frame.AddThemeConstantOverride("margin_" + side, Pixels(24));
        var layout = new VBoxContainer(); frame.AddChild(layout);
        var header = new HBoxContainer(); layout.AddChild(header);
        header.AddChild(new Label { Text = title, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var back = ActionButton("返回 / 关闭", close);
        back.SizeFlagsHorizontal = Control.SizeFlags.Fill;
        back.CustomMinimumSize = new Vector2(Pixels(180), Pixels(68));
        header.AddChild(back);
        if(notice != null) layout.AddChild(notice); // Keep validation and save results visible while the form scrolls.
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, FollowFocus = true };
        layout.AddChild(scroll);
        var actions = ActionButton("底部操作 ↓", () => scroll.ScrollVertical = int.MaxValue);
        actions.SizeFlagsHorizontal = Control.SizeFlags.Fill;
        actions.CustomMinimumSize = new Vector2(Pixels(180), Pixels(68));
        header.AddChild(actions);
        header.MoveChild(actions, 1);
        var padding = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        padding.AddThemeConstantOverride("margin_right", Pixels(12));
        padding.AddThemeConstantOverride("margin_bottom", Pixels(24));
        scroll.AddChild(padding);
        var body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        padding.AddChild(body);
        return body;
    }
}
