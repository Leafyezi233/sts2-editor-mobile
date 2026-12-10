using System;
using System.Collections.Generic;
using Godot;

namespace STS2EditorMobile;

/// <summary>Original catalog shell. All game/storage actions belong to the caller.</summary>
internal static class EditorNavigationUi
{
    static readonly (string Kind, string Label)[] Tabs =
    {
        ("card", "卡牌"),
        ("relic", "遗物"),
        ("potion", "药水"),
        ("event", "事件"),
        ("character", "角色"),
    };

    internal sealed record Navigation(VBoxContainer Root, Label PatchCount, Label Status, CheckButton OnlyPatched,
        VBoxContainer List, IReadOnlyDictionary<string, Button> Tabs)
    {
        internal void SetActiveKind(string kind)
        {
            foreach (var (name, button) in Tabs) button.SetPressedNoSignal(name == kind);
        }
    }

    internal static Navigation Build(CanvasLayer layer, float scale, Action openProjects, Action syncJournal,
        Action close, Action<string> selectKind, Action<string> searchChanged, Action<bool> onlyPatchedChanged)
    {
        int S(int size) => Math.Max(1, (int)MathF.Round(size * scale));
        var backdrop = new ColorRect { Color = new Color(.06f, .06f, .09f, .97f), MouseFilter = Control.MouseFilterEnum.Stop };
        layer.AddChild(backdrop);
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var margin = new MarginContainer { Name = "catalog_margin" };
        layer.AddChild(margin);
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
            margin.AddThemeConstantOverride(side, S(10));

        var root = new VBoxContainer { Name = "catalog_root" };
        root.AddThemeConstantOverride("separation", S(7));
        margin.AddChild(root);

        Button ActionButton(string name, string text, Action onPressed, int font = 19)
        {
            var button = new Button
            {
                Name = name, Text = text, ClipText = true,
                CustomMinimumSize = new Vector2(0, S(40)),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            button.AddThemeFontSizeOverride("font_size", S(font));
            button.Pressed += () => onPressed();
            return button;
        }

        Label Line(string name, string text = "", int font = 16)
        {
            var label = new Label
            {
                Name = name, Text = text, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            label.AddThemeFontSizeOverride("font_size", S(font));
            return label;
        }

        var heading = new HBoxContainer { Name = "catalog_header" };
        heading.AddThemeConstantOverride("separation", S(7));
        heading.AddChild(Line("catalog_title", "原版目录", 25));
        var closeButton = ActionButton("close", "关闭", close);
        closeButton.CustomMinimumSize = new Vector2(S(62), S(40));
        closeButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        heading.AddChild(closeButton);
        root.AddChild(heading);

        var projects = ActionButton("content_projects", "我的内容包", openProjects, 21);
        projects.TooltipText = "编辑你自己的事件、角色、遗物或卡牌";
        root.AddChild(projects);

        var patchRow = new HBoxContainer { Name = "catalog_patch_row" };
        patchRow.AddThemeConstantOverride("separation", S(7));
        var patchCount = Line("patchcount");
        patchRow.AddChild(patchCount);
        var journal = ActionButton("journal", "记录快照", syncJournal, 17);
        journal.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        journal.CustomMinimumSize = new Vector2(S(90), S(36));
        patchRow.AddChild(journal);
        root.AddChild(patchRow);

        var tabGrid = new GridContainer { Name = "catalog_tabs", Columns = 3 };
        tabGrid.AddThemeConstantOverride("h_separation", S(5));
        tabGrid.AddThemeConstantOverride("v_separation", S(5));
        var tabs = new Dictionary<string, Button>(StringComparer.Ordinal);
        var tabGroup = new ButtonGroup();
        foreach (var (kind, caption) in Tabs)
        {
            var button = ActionButton("tab_" + kind, caption, () => selectKind(kind));
            button.ToggleMode = true;
            button.ButtonGroup = tabGroup;
            tabGrid.AddChild(button);
            tabs.Add(kind, button);
        }
        root.AddChild(tabGrid);

        var searchRow = new BoxContainer { Name = "catalog_search_row", Vertical = true };
        searchRow.AddThemeConstantOverride("separation", S(6));
        var search = new LineEdit
        {
            Name = "search", PlaceholderText = "名称或 ID", ClearButtonEnabled = true,
            CustomMinimumSize = new Vector2(0, S(40)),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        search.AddThemeFontSizeOverride("font_size", S(18));
        search.TextChanged += value => searchChanged(value);
        searchRow.AddChild(search);
        var onlyPatched = new CheckButton
        {
            Name = "onlypatched", Text = "仅有补丁",
            CustomMinimumSize = new Vector2(0, S(38)),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
        };
        onlyPatched.AddThemeFontSizeOverride("font_size", S(17));
        onlyPatched.Toggled += value => onlyPatchedChanged(value);
        searchRow.AddChild(onlyPatched);
        root.AddChild(searchRow);

        var status = Line("catalog_status");
        root.AddChild(status);
        var scroll = new ScrollContainer
        {
            Name = "catalog_scroll", SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        root.AddChild(scroll);
        var list = new VBoxContainer { Name = "catalog_list", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", S(6));
        scroll.AddChild(list);

        Viewport? viewport = null;
        void Fit()
        {
            if (viewport == null) return;
            // Use the viewport instead of the current minimum size of the navigation children.
            var narrow = viewport.GetVisibleRect().Size.X < S(350);
            tabGrid.Columns = narrow ? 3 : Tabs.Length;
            searchRow.Vertical = narrow;
        }
        layer.Ready += () =>
        {
            viewport = layer.GetViewport();
            if (viewport == null) return;
            viewport.SizeChanged += Fit;
            Fit();
        };
        layer.TreeExiting += () =>
        {
            if (viewport != null) viewport.SizeChanged -= Fit;
            viewport = null;
        };

        return new Navigation(root, patchCount, status, onlyPatched, list, tabs);
    }
}
