using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Godot;
using STS2EditorMobile;
using STS2EditorMobile.Content;

public partial class Smoke : Node
{
    private const string A = "Smoke package A", B = "Smoke package B";
    private const string EventId = "station", CharacterId = "keeper";
    private const string FirstEvent = "Smoke station", EditedEvent = "Edited station";
    private const string FirstCharacter = "星火遗迹雾中驿站守门人与旧纪元看守人极长角色姓名实验", EditedCharacter = "Edited keeper";
    private string Phase;
    private int Width;
    private SubViewport View;
    private CanvasLayer Catalog;
    private int HubOpens, CatalogCloses;
    private string DraftRoot => ProjectSettings.GlobalizePath("user://sts2-content-editor");
    private ContentDraftStore Store => new(DraftRoot);

    public override async void _Ready()
    {
        try
        {
            var args = OS.GetCmdlineUserArgs().Select(a => a.Split('=', 2)).ToDictionary(a => a[0], a => a[1]);
            Phase = args["--phase"];
            Width = int.Parse(args["--width"], CultureInfo.InvariantCulture);
            EditorUi.Scale = float.Parse(args["--scale"], CultureInfo.InvariantCulture);
            // Headless DisplayServer fixes the native window at 64 px. Size a real
            // SubViewport for Godot Control layout and viewport-local hit testing.
            View = new SubViewport { Size = new Vector2I(Width, 900), HandleInputLocally = true };
            AddChild(View);
            await Settle();
            Check(Math.Abs(View.GetVisibleRect().Size.X - Width) <= 1, "Unexpected viewport: " + View.GetVisibleRect());
            await OpenThroughCatalog();
            Check(HubOpens == 1 && Labels().Any(l => l.Text == "我的内容包"), "Catalog did not open the production hub");
            Check(CatalogButton("content_projects").FocusMode == Control.FocusModeEnum.None, "Hub leaked catalog focus");
            if (Phase == "seed") await Seed();
            else if (Phase == "reopen") await Reopen();
            else if (Phase == "phase1_mobile") await Phase1Mobile();
            else if (Phase == "phase2_events_relics") await Phase2EventsRelics();
            else if (Phase == "phase2c_productivity") await Phase2CProductivity();
            else if (Phase == "phase2b_potions") await Phase2BPotions();
            else throw new InvalidOperationException("Unexpected test phase " + Phase);
            if (Phase == "reopen") await Press("返回");
            await Press("返回");
            Check(Top() == Catalog && CatalogButton("content_projects").FocusMode == Control.FocusModeEnum.All,
                "Catalog focus did not return after closing the hub");
            await Press(CatalogButton("close"));
            Check(CatalogCloses == 1 && !GodotObject.IsInstanceValid(Catalog), "Catalog failed to close exactly once");
            GD.Print($"AUTHORING_UI_SMOKE_PASS {Phase} width={Width} scale={args["--scale"]}");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("AUTHORING_UI_SMOKE_FAIL " + Phase + " " + ex);
            GetTree().Quit(1);
        }
    }

    private Button CatalogButton(string id) => Descendants(Catalog).OfType<Button>().Single(b => b.Name == id);

    private async Task OpenThroughCatalog()
    {
        Catalog = new CanvasLayer { Layer = 120 };
        EditorNavigationUi.Navigation nav = null;
        var kinds = new List<string>();
        var searches = new List<string>();
        var filters = new List<bool>();
        int snapshots = 0;
        nav = EditorNavigationUi.Build(Catalog, EditorUi.Scale,
            () => { HubOpens++; ContentAuthoringUi.Open(Catalog); },
            () => { snapshots++; nav.PatchCount.Text = "快照：1"; },
            () => { CatalogCloses++; Catalog.QueueFree(); },
            kind => { kinds.Add(kind); nav.SetActiveKind(kind); },
            searches.Add, filters.Add);
        View.AddChild(Catalog);
        nav.SetActiveKind("card");
        await Settle();
        Check(kinds.Count == 0 && nav.Tabs["card"].ButtonPressed, "Catalog default tab was not marked silently");
        var tabOrder = new[] { "relic", "potion", "event", "character", "card" };
        foreach (var id in tabOrder.Select(t => "tab_" + t).Concat(new[] { "journal", "close", "content_projects", "onlypatched" }))
        {
            var control = CatalogButton(id);
            Check(control.IsVisibleInTree() && !control.Disabled && View.GetVisibleRect().Encloses(control.GetGlobalRect()),
                $"Catalog control {id} is clipped or hidden: {control.GetGlobalRect()}");
        }
        foreach (var kind in tabOrder)
        {
            await Press(CatalogButton("tab_" + kind));
            Check(nav.Tabs.Count(t => t.Value.ButtonPressed) == 1 && nav.Tabs[kind].ButtonPressed,
                "Catalog did not select " + kind + " exclusively");
        }
        Check(kinds.SequenceEqual(tabOrder), "Catalog tab callbacks arrived out of order");
        var search = Descendants(Catalog).OfType<LineEdit>().Single(f => f.Name == "search");
        Check(View.GetVisibleRect().Encloses(search.GetGlobalRect()), "Catalog search is clipped");
        await TypeInto(search, "starter");
        await Settle();
        Check(searches.LastOrDefault() == "starter", "Catalog did not receive native keyboard text");
        await Press(CatalogButton("onlypatched"));
        await Press(CatalogButton("onlypatched"));
        Check(filters.SequenceEqual(new[] { true, false }), "Catalog patch filter did not toggle both states");
        await Press(CatalogButton("journal"));
        Check(snapshots == 1 && nav.PatchCount.Text == "快照：1" && HubOpens == 0 && CatalogCloses == 0,
            "Catalog snapshot callback did not run in isolation");
        var tabs = Descendants(Catalog).OfType<GridContainer>().Single(g => g.Name == "catalog_tabs");
        var searchRow = Descendants(Catalog).OfType<BoxContainer>().Single(b => b.Name == "catalog_search_row");
        var original = View.Size;
        View.Size = new Vector2I(300, original.Y);
        await Settle();
        Check(tabs.Columns == 3 && searchRow.Vertical, "Catalog did not reflow at narrow width");
        View.Size = new Vector2I(1920, original.Y);
        await Settle();
        Check(tabs.Columns == 5 && !searchRow.Vertical, "Catalog did not reflow back at wide width");
        View.Size = original;
        await Settle();
        await Press(CatalogButton("content_projects"));
    }

    private async Task Seed()
    {
        Check(Store.List().Count == 0, "Seed started with existing drafts");
        await Press("新建内容包 · 事件 / 角色 / 遗物 / 卡牌");
        Field("包名").Text = A;
        await Press("新建双路线事件");
        var eventId = Field("事件 ID（保存后固定）");
        Check(eventId.Editable, "New event ID was read-only");
        eventId.Text = EventId;
        await TypeInto(Field("名称"), FirstEvent);
        var broken = Field("下一页 ID（结束时留空）", 0);
        broken.Text = "nonexistent";
        await Press("保存此事件到草稿");
        var error = Labels().Single(l => l.Text.StartsWith("失败：") && l.Text.Contains("nonexistent"));
        Check(View.GetVisibleRect().Encloses(error.GetGlobalRect()), "Validation summary outside viewport");
        Check(error.MaxLinesVisible > 0, "Long validation message can grow without limit");
        await Press("详情");
        var details = Labels().Single(l => l.Text == error.Text);
        Check(details.Text.Contains("start") && details.Text.Contains("buy_soup") &&
              details.Text.Contains("nonexistent"), "Diagnostic lost the page, option or bad target");
        Check(AncestorScroll(details) != null, "Long diagnostic is not scrollable");
        await Press("返回编辑");
        Check(Field("下一页 ID（结束时留空）", 0) == broken && broken.Text == "nonexistent",
              "Closing details did not restore the existing invalid form");
        Check(Store.List().Count == 0, "Invalid event unexpectedly changed disk");
        broken.Text = "rest";
        Narrative("正文", 0).Text = "Smoke test introduction";
        await Press("保存此事件到草稿");
        var a = Snapshot(A);
        Check(a.Events.Count == 1 && a.Events[0].Title == FirstEvent && a.Events[0].EventId == EventId &&
              a.Events[0].Pages[0].Text == "Smoke test introduction", "Event fields did not save");
        CheckRoutes(a.Events[0]);

        await Press("新建角色（复用原版模板）");
        var id = Field("角色 ID（首次保存后锁定）");
        Check(id.Editable, "New character ID was read-only");
        id.Text = CharacterId;
        Field("角色名称").Text = FirstCharacter;
        Narrative("角色介绍").Text = "First character description";
        await Press("保存此角色到草稿");
        a = Snapshot(A);
        Check(a.Events.Count == 1 && a.Characters.Single().CharacterId == CharacterId &&
              a.Characters.Single().Title == FirstCharacter, "Character fields did not save");

        await Press("编辑：" + FirstEvent + " [" + EventId + "]");
        Field("名称").Text = "Discard this change";
        await Press("新建角色（复用原版模板）");
        Check(Labels().Any(l => l.Text.Contains("表单尚未保存")), "No confirmation before discarding changes");
        var blocked = Descendants(Top().GetParent()).OfType<Button>()
            .Single(b => b.Text == "保存此事件到草稿");
        Check(blocked.FocusMode == Control.FocusModeEnum.None, "Covered form still takes keyboard focus");
        await Press("取消 · 留在这里");
        Check(blocked.FocusMode == Control.FocusModeEnum.All, "Covered form did not regain keyboard focusability");
        Check(Field("名称").Text == "Discard this change", "Cancel discarded the event");
        var project = Top();
        var blockedCard = Buttons().Single(b => b.Text == "新建卡牌");
        var blockedCharacter = Buttons().Single(b => b.Text == "新建角色（复用原版模板）");
        var blockedCatalog = CatalogButton("content_projects");
        await Press(blockedCard);
        Check(Labels().Any(l => l.Text.Contains("表单尚未保存")), "Dirty event did not ask before opening a card");
        await Press("舍弃表单并切换");
        var cardLayer = Top();
        Check(cardLayer != project && Buttons().Any(b => b.Text == "返回内容包"), "Discard did not open the card form");
        var initialFocus = View.GuiGetFocusOwner();
        Check(new[] { blockedCard, blockedCharacter, blockedCatalog }.All(b => b.FocusMode == Control.FocusModeEnum.None),
            $"Covered focus leaked: card={blockedCard.FocusMode}, character={blockedCharacter.FocusMode}, catalog={blockedCatalog.FocusMode}, owner={initialFocus?.Name}");
        Check(initialFocus != null && cardLayer.IsAncestorOf(initialFocus), "New card form did not get focus");
        var visited = new HashSet<Control>();
        for (int i = 0; i < 10; i++)
        {
            foreach (var pressed in new[] { true, false })
                View.PushInput(new InputEventKey { Keycode = Key.Tab, PhysicalKeycode = Key.Tab, ShiftPressed = i >= 5, Pressed = pressed }, true);
            await Settle();
            var focus = View.GuiGetFocusOwner();
            Check(focus != null && cardLayer.IsAncestorOf(focus), "Tab escaped the card form");
            visited.Add(focus);
        }
        Check(visited.Count > 1, "Tab or Shift+Tab never moved between visible card controls");
        await CheckLongCardOwner();
        await Press("返回内容包");
        Check(Top() == project && blockedCatalog.FocusMode == Control.FocusModeEnum.None,
            "Closing a card did not restore the project only");
        // The close callback rebuilds the project list. Assert on the current native buttons.
        var currentCard = Buttons().Single(b => b.Text == "新建卡牌");
        var currentCharacter = Buttons().Single(b => b.Text == "新建角色（复用原版模板）");
        Check(currentCard.FocusMode == Control.FocusModeEnum.All && currentCharacter.FocusMode == Control.FocusModeEnum.All,
            "Project controls did not regain focusability");
        await Press(currentCharacter);
        Check(Field("角色 ID（首次保存后锁定）").Editable, "Restored character entry was not usable");
        await Press(Buttons().Single(b => b.Text is "返回" or "返回 / 关闭").Text);
        await Press("舍弃未保存修改并返回");
        Check(Snapshot(A).Events.Single().Title == FirstEvent, "Discarded text was written to disk");

        await Press("新建内容包 · 事件 / 角色 / 遗物 / 卡牌");
        Field("包名").Text = B;
        await Press("新建双路线事件");
        Field("事件 ID（保存后固定）").Text = EventId; // Same local ID, a different package.
        Field("名称").Text = "Station in B";
        await Press("保存此事件到草稿");
        await Press(Buttons().Single(b => b.Text is "返回" or "返回 / 关闭").Text);
        var b = Snapshot(B);
        Check(b.PackageId != a.PackageId && b.Events.Single().Title == "Station in B" && b.Characters.Count == 0,
            "Package B was not isolated");
        Check(Snapshot(A).Events.Single().Title == FirstEvent, "Creating B changed package A");
        Check(Buttons().Count(p => p.Text.StartsWith("继续编辑：")) == 2, "Project list did not refresh");
    }

    private async Task CheckLongCardOwner()
    {
        var owner = Descendants(Top()).OfType<OptionButton>().Single(b => b.Name == "card_owner");
        var details = Descendants(Top()).OfType<Label>().Single(l => l.Name == "card_owner_details");
        var popup = owner.GetPopup();
        var full = FirstCharacter + " [" + CharacterId + "]";
        int custom = owner.ItemCount - 1;
        Check(custom == 6 && owner.GetItemText(custom).Length < 18 && owner.GetItemTooltip(custom).Contains(full),
            "Owner popup row was not compact or lost its tooltip");

        async Task Choose(int index)
        {
            await Press(owner);
            Check(popup.Visible, "Click did not open the real owner popup");
            Check(popup.Size.X > 0 && popup.Size.X <= Width, $"Owner popup width {popup.Size.X} exceeded {Width}");
            // No OS window focus in headless. Trigger the native popup activation path
            // using a temporary shortcut; do not set OptionButton.Selected directly.
            var key = new InputEventKey { Keycode = Key.F8, PhysicalKeycode = Key.F8, Pressed = true };
            var shortcut = new Shortcut { Events = new Godot.Collections.Array { key } };
            popup.SetItemShortcut(index, shortcut);
            Check(popup.ActivateItemByEvent(key, false), $"Popup did not activate row {index}");
            popup.SetItemShortcut(index, null);
            await Settle();
            Check(owner.Selected == index, $"Production picker did not select {index}");
            if (popup.Visible) popup.Hide();
            await Settle();
        }
        await Choose(custom);
        var scroll = AncestorScroll(details);
        scroll.EnsureControlVisible(details);
        await Settle();
        var clip = View.GetVisibleRect().Intersection(scroll.GetGlobalRect());
        Check(details.IsVisibleInTree() && details.Text.Contains(full) && clip.Encloses(details.GetGlobalRect()),
            $"Full custom owner name/ID was missing or clipped: {details.GetGlobalRect()} vs {clip}");
        await Choose(0);
        Check(!details.IsVisibleInTree(), "Preset owner still showed stale custom details");
    }

    private async Task Reopen()
    {
        var before = Snapshot(A);
        var other = Snapshot(B);
        var untouchedB = ContentAgent.Fingerprint(other);
        await PressProject(A, before.PackageId);
        await Press("编辑：" + FirstEvent + " [" + EventId + "]");
        var eventId = Field("事件 ID（已保存，不可修改）");
        Check(!eventId.Editable && eventId.Text == EventId, "Event ID not restored and locked");
        Check(Narrative("正文", 0).Text == "Smoke test introduction", "Event narrative not restored");
        Field("名称").Text = EditedEvent;
        await Press("保存此事件到草稿");
        var characterEditor = Buttons().SingleOrDefault(b => b.Name == "edit_character_" + CharacterId)
            ?? Buttons().Single(b => b.Text == "编辑：" + FirstCharacter + " [" + CharacterId + "]");
        if (characterEditor.Name == "edit_character_" + CharacterId)
            Check(characterEditor.TooltipText.Contains(FirstCharacter + " [" + CharacterId + "]"),
                "Compact character listing lost the full name or ID tooltip");
        await Press(characterEditor);
        var characterId = Field("角色 ID（首次保存后锁定）");
        Check(!characterId.Editable && characterId.Text == CharacterId, "Character ID not restored and locked");
        Check(Narrative("角色介绍").Text == "First character description", "Character narrative not restored");
        Field("角色名称").Text = EditedCharacter;
        await Press("保存当前表单并导出独立 MOD");
        Check(Labels().Any(l => l.Text.StartsWith("草稿已保存，独立 MOD 已导出：")), "No export success status: " + string.Join(" | ", Labels().Take(5).Select(l => l.Text)));
        var a = Snapshot(A);
        Check(a.PackageId == before.PackageId && a.Events.Single().EventId == EventId &&
              a.Events.Single().Title == EditedEvent && a.Characters.Single().CharacterId == CharacterId &&
              a.Characters.Single().Title == EditedCharacter, "Edit appended, re-keyed or dropped content");
        CheckRoutes(a.Events.Single());
        string zipPath = Directory.GetFiles(DraftRoot, "*.zip").Single();
        await Press("详情");
        Check(Labels().Any(l => l.Text.Contains(zipPath)), "Export details lost the exact ZIP location");
        await Press("返回编辑");
        using var zip = ZipFile.OpenRead(zipPath);
        var modId = "Sts2Content_" + a.PackageId;
        var prefix = modId + "/";
        Check(zip.GetEntry(prefix + modId + ".dll")?.Length > 0 &&
              zip.GetEntry(prefix + modId + ".json")?.Length > 0, "ZIP omitted DLL or manifest");
        using var content = zip.GetEntry(prefix + "content.json")!.Open();
        var exported = JsonSerializer.Deserialize<ContentPackage>(content)!;
        Check(ContentAgent.Fingerprint(exported) == ContentAgent.Fingerprint(a), "Export differed from saved draft");
        Check(ContentAgent.Fingerprint(Snapshot(B)) == untouchedB, "Package B changed while editing/exporting A");
        await Press(Buttons().Single(b => b.Text is "返回" or "返回 / 关闭").Text);
        await PressProject(B, other.PackageId);
        Check(Buttons().Any(p => p.Text == "编辑：Station in B [" + EventId + "]") &&
              !Buttons().Any(p => p.Text.Contains(EditedCharacter)), "Wrong content shown in B");
    }

    private static void CheckRoutes(EventDefinition ev)
    {
        var start = ev.Pages.Single(p => p.PageId == ev.InitialPageId);
        Check(start.Options.Count == 3 &&
              start.Options[0].NextPageId == "rest" && start.Options[0].RequiredGold == 15 &&
              start.Options[0].Effects.Select(e => e.Kind).SequenceEqual(new[] { "pay_gold", "heal" }) &&
              start.Options[1].NextPageId == "yard" && start.Options[1].Effects.Single().Kind == "gold" &&
              start.Options[2].EndEvent &&
              new[] { "rest", "yard" }.All(id => ev.Pages.Single(p => p.PageId == id).Options.Single().NextPageId == "road") &&
              ev.Pages.Single(p => p.PageId == "road").IsEnd, "Event routes changed");
    }

    private ContentPackage Snapshot(string name) =>
        Store.Open(Store.List().Single(row => row.Name == name && row.Error == null).Id).Snapshot();

    private static IEnumerable<Node> Descendants(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child.IsQueuedForDeletion()) continue;
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private CanvasLayer Top() => Descendants(this).OfType<CanvasLayer>().MaxBy(l => l.Layer)!;
    private IEnumerable<Label> Labels() => Descendants(Top()).OfType<Label>().Where(l => l.IsVisibleInTree());
    private IEnumerable<Button> Buttons() => Descendants(Top()).OfType<Button>().Where(b => b.IsVisibleInTree());
    private LineEdit Field(string caption, int index = 0) => After<LineEdit>(caption, index);
    private TextEdit Narrative(string caption, int index = 0) => After<TextEdit>(caption, index);

    private T After<T>(string caption, int index) where T : Control
    {
        var label = Labels().Where(l => l.Text == caption).ElementAt(index);
        return (T)label.GetParent().GetChild(label.GetIndex() + 1);
    }

    private async Task Settle()
    {
        // Let deferred focus changes, container layout, and queue-free settle.
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task TypeInto(LineEdit input, string text)
    {
        input.GrabFocus();
        input.Clear();
        await Settle();
        Check(View.GuiGetFocusOwner() == input, "LineEdit did not get keyboard focus");
        foreach (char c in text)
            View.PushInput(new InputEventKey { Pressed = true, Unicode = c }, true);
        Check(input.Text == text, "Viewport keyboard events did not reach the event title field");
    }

    private static ScrollContainer AncestorScroll(Control control)
    {
        for (Node n = control.GetParent(); n != null; n = n.GetParent())
            if (n is ScrollContainer scroll) return scroll;
        return null;
    }

    private Task PressProject(string name, string id)
    {
        var buttons = Buttons().Where(b => b.Text.StartsWith("继续编辑：")).ToArray();
        var project = buttons.SingleOrDefault(b => b.Name == "continue_" + id)
            ?? buttons.Single(b => b.Text.StartsWith("继续编辑：" + name));
        return Press(project);
    }

    private Task Press(string text) => Press(Buttons().Single(x => x.Text == text));

    private async Task Press(Button b)
    {
        string text = b.Text;
        var scroll = AncestorScroll(b);
        if (scroll != null) scroll.EnsureControlVisible(b);
        await Settle();
        var rect = b.GetGlobalRect();
        var clip = View.GetVisibleRect();
        if (scroll != null) clip = clip.Intersection(scroll.GetGlobalRect());
        if (scroll != null)
            Check(clip.Size.Y >= rect.Size.Y, $"Scroll area cannot fit button {text}; button {rect}, clip {clip}");
        Check(!b.Disabled && clip.HasPoint(rect.GetCenter()), $"Cannot click {text}; button {rect}, clip {clip}");
        if (rect.Position.X < clip.Position.X - 1 || rect.End.X > clip.End.X + 1)
        {
            var wide = Descendants(Top()).OfType<Control>().Where(c => c.IsVisibleInTree() && c is not Container)
                .OrderByDescending(c => c.GetCombinedMinimumSize().X).Take(8);
            var culprit = string.Join(" | ", wide.Select(c => $"{c.GetType().Name}({c.GetCombinedMinimumSize().X}):" +
                (c is Label lab ? lab.Text : c is BaseButton button ? (button is Button t ? t.Text : "") : "")));
            throw new InvalidOperationException($"Horizontally clipped button {text}; button {rect}, clip {clip}; widest controls: {culprit}");
        }
        var point = rect.GetCenter();
        // Exercise Godot hit-testing and pressed callbacks, not invocation of our own handlers.
        var viewport = View;
        bool emitted = false;
        void OnPressed() => emitted = true;
        b.Pressed += OnPressed;
        viewport.PushInput(new InputEventMouseMotion { Position = point, GlobalPosition = point }, true);
        viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left,
            Pressed = true, Position = point, GlobalPosition = point }, true);
        viewport.PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left,
            Pressed = false, Position = point, GlobalPosition = point }, true);
        if (GodotObject.IsInstanceValid(b)) b.Pressed -= OnPressed;
        Check(emitted, $"Godot did not emit pressed for {text} at {point}");
        await Settle();
    }

    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    private async Task Phase1Mobile()
    {
        // Prepare real valid PNG + 2 invalid files in user://sts2-content-editor/assets/
        string assetsDir = ContentAssetPickerUi.AssetsDirectory();
        var img = Godot.Image.CreateEmpty(64, 64, false, Godot.Image.Format.Rgba8);
        img.Fill(new Color(0.2f, 0.7f, 0.9f, 1.0f));
        byte[] validPng = img.SavePngToBuffer();
        string validSha = PngAssetGuard.ComputeSha256Hex(validPng);
        File.WriteAllBytes(Path.Combine(assetsDir, "smoke_sword.png"), validPng);
        File.WriteAllBytes(Path.Combine(assetsDir, "BadUpper.PNG"), validPng);
        File.WriteAllBytes(Path.Combine(assetsDir, "corrupt.png"), new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 });

        await Press("新建内容包 · 事件 / 角色 / 遗物 / 卡牌");
        Field("包名").Text = "Phase1 Mobile UI Pack";
        await Press("新建卡牌");
        Field("卡 ID（首次保存后固定）").Text = "mobile_aoe_card";
        Field("卡名").Text = "风暴斩";

        // PR-1: Live description preview exists & shows base + upgraded
        var preview = Descendants(Top()).OfType<Label>().Single(l => l.Name == "card_description_preview");
        Check(preview.Text.Contains("基础：") && preview.Text.Contains("升级后：") && preview.Text.Contains("伤害"),
            "PR-1 live preview missing base/upgraded text: " + preview.Text);

        // PR-2: Add a 2nd effect, verify 2 cards, reorder up/down, verify zero horizontal clipping
        var effectsList = Descendants(Top()).OfType<VBoxContainer>().Single(v => v.Name == "card_effects_list");
        Check(effectsList.GetChildCount() == 1, "Expected 1 initial effect card");
        await Press("添加效果");
        Check(effectsList.GetChildCount() == 2, "Adding effect did not create 2nd card");

        // Set 1st effect target = all_enemies (index 2) and 2nd effect condition = has_block (index 2)
        var card1Opts = Descendants(effectsList.GetChild(0)).OfType<OptionButton>().ToList();
        Check(card1Opts.Count == 3, "Effect card 1 should have 3 OptionButtons (kind/target/condition), got " + card1Opts.Count);
        card1Opts[1].Select(2);
        card1Opts[1].EmitSignal(OptionButton.SignalName.ItemSelected, 2);
        await Settle();
        Check(preview.Text.Contains("对所有敌人造成"), "PR-2 AOE target did not update live preview: " + preview.Text);

        var card2Opts = Descendants(effectsList.GetChild(1)).OfType<OptionButton>().ToList();
        card2Opts[0].Select(1); // block
        card2Opts[0].EmitSignal(OptionButton.SignalName.ItemSelected, 1);
        card2Opts[2].Select(2); // has_block
        card2Opts[2].EmitSignal(OptionButton.SignalName.ItemSelected, 2);
        await Settle();
        Check(preview.Text.Contains("格挡≥1时"), "PR-2 condition did not update live preview: " + preview.Text);

        // Verify all compact buttons inside effects list fit within viewport width (no horizontal overflow!)
        foreach (var btn in Descendants(effectsList).OfType<Button>())
        {
            var rect = btn.GetGlobalRect();
            Check(rect.Size.X > 0 && rect.End.X <= Width + 1, $"PR-2 effect button '{btn.Text}' overflowed width {Width}: {rect}");
        }

        // Click 下移 on effect #1 (moves AOE damage to #2, block+condition to #1)
        var moveDown1 = Descendants(effectsList.GetChild(0)).OfType<Button>().Single(b => b.Text == "下移");
        await Press(moveDown1);
        Check(preview.Text.IndexOf("格挡≥1时") < preview.Text.IndexOf("对所有敌人造成"),
            "PR-2 reorder down did not swap effect order in preview: " + preview.Text);

        // PR-1: Test 填入自动模板 -> 恢复自动生成
        await Press("填入自动模板");
        var tplEdit = Descendants(Top()).OfType<TextEdit>().Single(t => t.Name == "card_description_template");
        Check(tplEdit.Text.Contains("{eff_0:diff()}") && tplEdit.Text.Contains("{eff_1:diff()}"),
            "PR-1 auto template fill failed: " + tplEdit.Text);

        // PR-3: Open mobile PNG picker, verify valid thumbnail & skipped invalid files notice, pick smoke_sword.png
        await Press("选择本地 PNG");
        Check(Top().Name == "AssetPickerScreen", "PR-3 did not open AssetPickerScreen");
        var pickerList = Descendants(Top()).OfType<VBoxContainer>().Single(v => v.Name == "asset_picker_list");
        var thumbs = Descendants(pickerList).OfType<TextureRect>().ToList();
        Check(thumbs.Count == 1 && thumbs[0].Texture != null, "PR-3 picker should show exactly 1 valid PNG thumbnail, got " + thumbs.Count);
        Check(Labels().Any(l => l.Text.Contains("已发现 1 个可用素材") && l.Text.Contains("已跳过")),
            "PR-3 picker notice did not report 1 valid + skipped invalid files");
        await Press("选择此素材");
        var cardPreview = Descendants(Top()).OfType<TextureRect>().Single(t => t.Name == "asset_preview_card");
        Check(cardPreview.Visible && cardPreview.Texture != null, "PR-3 selected card art preview did not appear");

        // Save and export standalone Mod ZIP with embedded PNG!
        await Press("保存并导出独立 MOD ZIP");
        var exportedNotice = Labels().FirstOrDefault(l => l.Text.Contains("独立 MOD 已导出："));
        Check(exportedNotice != null, "PR-3 export did not succeed: " + string.Join(" | ", Labels().Select(l => l.Text).Take(5)));

        // Verify exported ZIP contains DLL with embedded assets/smoke_sword.png matching SHA256
        string zipPath = exportedNotice.Text.Split("独立 MOD 已导出：", 2)[1].Split('\n', 2)[0].Trim();
        Check(File.Exists(zipPath), "Exported ZIP missing at " + zipPath);
        using var zip = ZipFile.OpenRead(zipPath);
        var dllEntry = zip.Entries.Single(e => e.FullName.EndsWith(".dll"));
        using var dllMs = new MemoryStream();
        using (var s = dllEntry.Open()) s.CopyTo(dllMs);
        dllMs.Position = 0;
        using var asm = Mono.Cecil.AssemblyDefinition.ReadAssembly(dllMs);
        var pngRes = asm.MainModule.Resources.OfType<Mono.Cecil.EmbeddedResource>().Single(r => r.Name == "assets/smoke_sword.png");
        Check(PngAssetGuard.ComputeSha256Hex(pngRes.GetResourceData()) == validSha, "Exported DLL embedded PNG SHA256 mismatch!");

        // Clean return to hub
        await Press("返回内容包");
        await Press(Buttons().Single(b => b.Text is "返回" or "返回 / 关闭").Text);
    }

    private async Task Phase2EventsRelics()
    {
        await Press("新建内容包 · 事件 / 角色 / 遗物 / 卡牌");
        Field("包名").Text = "Phase 2A 移动端事件与遗物测试包";

        // 1) Create a weighted random event via new_random_event
        await Press(Buttons().Single(b => b.Name == "new_random_event"));
        var flow = Descendants(Top()).OfType<Label>().Single(l => l.Name == "event_flow_summary");
        Check(flow.Text.Contains("70%") && flow.Text.Contains("30%") && flow.Text.Contains("生命≤50%"),
            "Phase 2A event flow summary missing probabilities/condition: " + flow.Text);
        await Press("保存此事件到草稿");
        Check(Labels().Any(l => l.Text.Contains("已保存至草稿")), "Phase 2A random event save failed");

        // 2) Create an enhanced relic using one-tap preset (every 3 turns +1 energy)
        await Press(Buttons().Single(b => b.Name == "new_relic"));
        await Press(Buttons().Single(b => b.Name == "relic_preset_energy"));
        await Press("保存此遗物到草稿");
        Check(Labels().Any(l => l.Text.Contains("已保存至草稿")), "Phase 2A enhanced relic save failed");

        // 3) Export standalone Mod ZIP containing both Schema 5 random event and enhanced relic
        await Press("保存并导出独立 MOD ZIP（含当前表单）");
        var exportedNotice = Labels().FirstOrDefault(l => l.Text.Contains("独立 MOD 已导出："));
        Check(exportedNotice != null, "Phase 2A export did not succeed: " + string.Join(" | ", Labels().Select(l => l.Text).Take(5)));

        string zipPath = exportedNotice.Text.Split("独立 MOD 已导出：", 2)[1].Split('\n', 2)[0].Trim();
        Check(File.Exists(zipPath), "Phase 2A exported ZIP missing at " + zipPath);
        using var zip = ZipFile.OpenRead(zipPath);
        var dllEntry = zip.Entries.Single(e => e.FullName.EndsWith(".dll"));
        using var dllMs = new MemoryStream();
        using (var s = dllEntry.Open()) s.CopyTo(dllMs);
        dllMs.Position = 0;
        using var asm = Mono.Cecil.AssemblyDefinition.ReadAssembly(dllMs);
        var jsonRes = asm.MainModule.Resources.OfType<Mono.Cecil.EmbeddedResource>().Single(r => r.Name == "content.json");
        var pkg = JsonSerializer.Deserialize<ContentPackage>(jsonRes.GetResourceData())!;
        Check(pkg.SchemaVersion == ContentPackage.CurrentSchemaVersion && pkg.Events.Count == 1 && pkg.Events[0].Pages[0].Options[0].Outcomes.Count == 2 &&
            pkg.Relics.Count == 1 && pkg.Relics[0].Rules[0].TriggerEveryNTurns == 3,
            "Phase 2A exported content.json verification failed");

        await Press("返回我的内容包");
    }

    private async Task Phase2CProductivity()
    {
        await Press("新建内容包 · 事件 / 角色 / 遗物 / 卡牌");
        Field("包名").Text = "Phase 2C 效率增强测试包";

        // 1) Create random event, save, reopen, duplicate, save copy, then delete copy
        await Press(Buttons().Single(b => b.Name == "new_random_event"));
        await Press("保存此事件到草稿");
        var evBtn = Buttons().Single(b => b.Name.ToString().StartsWith("edit_event_"));
        await Press(evBtn);
        await Press(Buttons().Single(b => b.Name == "duplicate_event"));
        await Press("保存此事件到草稿");
        Check(Buttons().Count(b => b.Name.ToString().StartsWith("edit_event_")) == 2, "Duplicating event should result in 2 events");
        await Press(Buttons().Last(b => b.Name.ToString().StartsWith("edit_event_")));
        await Press(Buttons().Single(b => b.Name == "delete_event"));
        await Press("确认删除");
        Check(Buttons().Count(b => b.Name.ToString().StartsWith("edit_event_")) == 1, "Deleting duplicated event should leave 1 event");

        // 2) Create relic via preset, save, reopen, duplicate, save copy
        await Press(Buttons().Single(b => b.Name == "new_relic"));
        await Press(Buttons().Single(b => b.Name == "relic_preset_energy"));
        await Press("保存此遗物到草稿");
        await Press(Buttons().Single(b => b.Name.ToString().StartsWith("edit_relic_")));
        await Press(Buttons().Single(b => b.Name == "duplicate_relic"));
        await Press("保存此遗物到草稿");
        Check(Buttons().Count(b => b.Name.ToString().StartsWith("edit_relic_")) == 2, "Duplicating relic should result in 2 relics");

        // 3) Create card via one-tap preset (AOE + Vulnerable), verify preview, save, return
        await Press("新建卡牌");
        await Press(Buttons().Single(b => b.Name == "card_preset_aoe_vuln"));
        var preview = Descendants(Top()).OfType<Label>().Single(l => l.Name == "card_description_preview");
        Check(preview.Text.Contains("对所有敌人造成") && preview.Text.Contains("易伤"), "Card preset did not populate AOE + vulnerable preview: " + preview.Text);
        await Press("保存当前卡到草稿");
        await Press("返回内容包");
        Check(Buttons().Count(b => b.Name.ToString().StartsWith("edit_card_")) == 1, "Card preset save did not appear in package list");

        // 4) Run one-tap pre-check & JSON backup export
        await Press(Buttons().Single(b => b.Name == "validate_package_btn"));
        Check(Labels().Any(l => l.Text.Contains("预检通过：1 事件（1 含概率分支）· 2 遗物（2 含回合计数）")),
            "Pre-check summary mismatch: " + string.Join(" | ", Labels().Select(l => l.Text).Take(5)));

        await Press(Buttons().Single(b => b.Name == "export_json_backup_btn"));
        var backupLabel = Labels().FirstOrDefault(l => l.Text.Contains("已导出 JSON 备份："));
        Check(backupLabel != null, "JSON backup export failed");
        string jsonPath = backupLabel.Text.Split("已导出 JSON 备份：", 2)[1].Trim();
        Check(File.Exists(jsonPath), "JSON backup file missing at " + jsonPath);
        var restored = JsonSerializer.Deserialize<ContentPackage>(File.ReadAllText(jsonPath))!;
        restored.Validate();
        Check(restored.SchemaVersion == ContentPackage.CurrentSchemaVersion && restored.Events.Count == 1 && restored.Relics.Count == 2 && restored.Cards.Count == 1,
            "JSON backup roundtrip counts mismatch");

        await Press("返回我的内容包");
    }

    private async Task Phase2BPotions()
    {
        await Press("新建内容包 · 事件 / 角色 / 遗物 / 卡牌");
        Field("包名").Text = "Phase 2B 自定义药水测试包";

        // 1) Create a potion via one-tap preset (vitality_elixir: AnyTime + heal + gain_max_hp), save
        await Press(Buttons().Single(b => b.Name == "new_potion"));
        await Press(Buttons().Single(b => b.Name == "potion_preset_vitality"));
        await Press("保存此药水到草稿");
        Check(Buttons().Count(b => b.Name.ToString().StartsWith("edit_potion_")) == 1, "Potion preset did not save");

        // 2) Duplicate potion, save copy, then delete copy
        await Press(Buttons().Single(b => b.Name.ToString().StartsWith("edit_potion_")));
        await Press(Buttons().Single(b => b.Name == "duplicate_potion"));
        await Press("保存此药水到草稿");
        Check(Buttons().Count(b => b.Name.ToString().StartsWith("edit_potion_")) == 2, "Duplicating potion should result in 2 potions");
        await Press(Buttons().Last(b => b.Name.ToString().StartsWith("edit_potion_")));
        await Press(Buttons().Single(b => b.Name == "delete_potion"));
        await Press("确认删除");
        Check(Buttons().Count(b => b.Name.ToString().StartsWith("edit_potion_")) == 1, "Deleting duplicated potion should leave 1 potion");

        // 3) Export standalone Mod ZIP and verify DefinedPotion subclass + Schema 6 JSON inside DLL
        await Press("保存并导出独立 MOD ZIP（含当前表单）");
        var exportedNotice = Labels().FirstOrDefault(l => l.Text.Contains("独立 MOD 已导出："));
        Check(exportedNotice != null, "Phase 2B export failed: " + string.Join(" | ", Labels().Select(l => l.Text).Take(5)));
        string zipPath = exportedNotice.Text.Split("独立 MOD 已导出：", 2)[1].Split('\n', 2)[0].Trim();
        using var zip = ZipFile.OpenRead(zipPath);
        var dllEntry = zip.Entries.Single(e => e.FullName.EndsWith(".dll"));
        using var dllMs = new MemoryStream();
        using (var s = dllEntry.Open()) s.CopyTo(dllMs);
        dllMs.Position = 0;
        using var asm = Mono.Cecil.AssemblyDefinition.ReadAssembly(dllMs);
        Check(asm.MainModule.Types.Count(t => t.Namespace.EndsWith(".Potions")) == 1, "Exported DLL missing concrete DefinedPotion type");
        var jsonRes = asm.MainModule.Resources.OfType<Mono.Cecil.EmbeddedResource>().Single(r => r.Name == "content.json");
        var pkg = JsonSerializer.Deserialize<ContentPackage>(jsonRes.GetResourceData())!;
        Check(pkg.SchemaVersion == 6 && pkg.Potions.Count == 1 && pkg.Potions[0].Usage == "AnyTime", "Phase 2B exported Schema 6 JSON mismatch");

        await Press("返回我的内容包");
    }

}
