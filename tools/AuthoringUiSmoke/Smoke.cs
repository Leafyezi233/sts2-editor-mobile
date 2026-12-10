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
    private const string FirstCharacter = "Smoke keeper", EditedCharacter = "Edited keeper";
    private string Phase;
    private int Width;
    private SubViewport View;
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
            ContentAuthoringUi.Open(View);
            await Settle();
            if (Phase == "seed") await Seed();
            else if (Phase == "reopen") await Reopen();
            else throw new InvalidOperationException("Unexpected test phase " + Phase);
            GD.Print($"AUTHORING_UI_SMOKE_PASS {Phase} width={Width} scale={args["--scale"]}");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("AUTHORING_UI_SMOKE_FAIL " + Phase + " " + ex);
            GetTree().Quit(1);
        }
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
        await Press("新建角色（复用原版模板）");
        await Press("舍弃表单并切换");
        Check(Field("角色 ID（首次保存后锁定）").Editable, "Discard did not open requested new form");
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
        await Press("编辑：" + FirstCharacter + " [" + CharacterId + "]");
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
}
