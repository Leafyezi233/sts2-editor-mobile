using Godot;
using STS2EditorMobile.Content;
using Sts2ContentExport;

namespace STS2EditorMobile;

// Navigation only. Nothing here installs a mod, touches a run or hot-loads a DLL.
internal static class ContentAuthoringUi
{
    internal static Label Notice() => new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    internal static CanvasLayer Screen(Node parent, int depth)
    {
        var viewport=parent.GetViewport();
        var previous=viewport?.GuiGetFocusOwner();
        var leases=new List<(Control control, Control.FocusModeEnum mode)>();
        // ColorRect catches touch only. While a form/dialog is on top, do not leave
        // the outer menu's close buttons focusable by keyboard/controller.
        void Suspend(Node node)
        {
            if(node is Viewport nested && nested!=viewport) return;
            if(node is Control control && control.IsVisibleInTree() && control.FocusMode!=Control.FocusModeEnum.None) {
                leases.Add((control,control.FocusMode));control.FocusMode=Control.FocusModeEnum.None;
            }
            foreach(var child in node.GetChildren()) Suspend(child);
        }
        if(viewport!=null)Suspend(viewport);
        var layer = new CanvasLayer { Layer = depth }; parent.AddChild(layer);
        var bg = new ColorRect { Name="authoring_backdrop", Color = new Color(.055f,.06f,.09f,1),
            MouseFilter = Control.MouseFilterEnum.Stop, FocusMode=Control.FocusModeEnum.All };
        layer.AddChild(bg); bg.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);bg.GrabFocus();
        layer.TreeExiting+=()=>{
            foreach(var (control,mode) in leases)
                if(GodotObject.IsInstanceValid(control) && control.IsInsideTree() && !control.IsQueuedForDeletion() && control.FocusMode==Control.FocusModeEnum.None)
                    control.FocusMode=mode;
            if(previous!=null && GodotObject.IsInstanceValid(previous) && previous.IsVisibleInTree() && !previous.IsQueuedForDeletion() && previous.FocusMode!=Control.FocusModeEnum.None)
                previous.GrabFocus();
        };
        return layer;
    }

    internal static void Confirm(CanvasLayer parent, string question, string accept, Action action)
    {
        if (parent.GetNodeOrNull<Node>("AuthoringConfirmation") != null) return;
        var layer = Screen(parent, 190); layer.Name = "AuthoringConfirmation";
        void Stay() => layer.QueueFree();
        var body = ContentUiLayout.CreateBody(layer, "请确认", Stay);
        body.AddChild(new Label { Text=question, AutowrapMode=TextServer.AutowrapMode.WordSmart });
        body.AddChild(ContentUiLayout.ActionButton("取消 · 留在这里", Stay));
        bool resolved=false;
        body.AddChild(ContentUiLayout.ActionButton(accept, () =>
        {
            if(resolved)return;
            resolved=true;
            // QueueFree alone exits at the end of the frame: if action opens a new
            // screen now, this dialog would later restore focus behind that screen.
            // Detach synchronously (TreeExiting releases our lease); defer destruction.
            layer.QueueFree();
            parent.RemoveChild(layer);
            action();
        }));
    }

    internal static void ShowNotice(CanvasLayer parent,string text)
    {
        if(parent.GetNodeOrNull<Node>("AuthoringNotice")!=null)return;
        var layer=Screen(parent,190);layer.Name="AuthoringNotice";
        var body=ContentUiLayout.CreateBody(layer,"完整提示",()=>layer.QueueFree());
        body.AddChild(new Label { Text=string.IsNullOrWhiteSpace(text)?"还没有保存或验证提示。":text,
            AutowrapMode=TextServer.AutowrapMode.WordSmart });
        body.AddChild(ContentUiLayout.ActionButton("返回编辑",()=>layer.QueueFree()));
    }

    internal static byte[] BuildZip(ContentPackage snapshot)
    {
        using var input = typeof(ContentAuthoringUi).Assembly.GetManifestResourceStream("content-template.dll")
            ?? throw new InvalidDataException("缺少独立运行时模板。请重新安装完整编辑器。");
        using var template = new MemoryStream(); input.CopyTo(template);
        return PackageExporter.BuildModZip(snapshot, template.ToArray(), ContentAssetPickerUi.AssetsDirectory());
    }
    internal static string ExportNotice(string path) =>
        "草稿已保存，独立 MOD 已导出：" + path + "\n解压到启动器支持的 mods 目录，启用作品并重启；无需编辑器。此处不会安装或系统分享文件。";

    internal static void Open(Node parent)
    {
        var layer=Screen(parent,128); var notice=Notice();
        var body=ContentUiLayout.CreateBody(layer,"我的内容包",()=>layer.QueueFree(),notice);
        var store=new ContentDraftStore(ProjectSettings.GlobalizePath("user://sts2-content-editor"));
        var list=new VBoxContainer { Name="project_list" };
        var create=ContentUiLayout.ActionButton("新建内容包 · 事件 / 角色 / 遗物 / 卡牌",()=>Guard(()=>Enter(store.New())));
        create.Name="new_content_project"; body.AddChild(create);
        body.AddChild(new Label { Text="点击已有作品可继续编辑。内容包与原版数值补丁分开，保存不会修改当前游戏。",
            AutowrapMode=TextServer.AutowrapMode.WordSmart });
        body.AddChild(list);
        void Guard(Action run) { try { run(); } catch(Exception e){notice.Text="失败："+e.Message;} }
        void Enter(ContentDraftSession session) => AdditionalContentUi.Open(layer, session, ()=>Guard(Refresh));
        void Refresh()
        {
            foreach(var child in list.GetChildren()){list.RemoveChild(child);child.QueueFree();}
            var rows=store.List();
            if(rows.Count==0) list.AddChild(new Label {Text="还没有已保存作品。建包后保存第一项即可在这里看到。",AutowrapMode=TextServer.AutowrapMode.WordSmart});
            foreach(var row in rows)
            {
                var saved=row;
                if(string.IsNullOrEmpty(saved.Error))
                {
                    string shortId=saved.Id.Length<=10?saved.Id:saved.Id[^8..];
                    var characters=new System.Globalization.StringInfo(saved.Name);
                    string name=characters.LengthInTextElements<=16?saved.Name:characters.SubstringByTextElements(0,15)+"…";
                    var button=ContentUiLayout.ActionButton("继续编辑："+name+" ["+shortId+"]",()=>Guard(()=>Enter(store.Open(saved.Id))));
                    button.Name="continue_"+saved.Id; button.TooltipText=saved.Name+" ["+saved.Id+"]";
                    list.AddChild(button);
                }
                else
                {
                    list.AddChild(new Label{Text="无法读取 ["+saved.Id+"]："+saved.Error,AutowrapMode=TextServer.AutowrapMode.WordSmart});
                    if(saved.HasBackup)list.AddChild(ContentUiLayout.ActionButton("恢复上一版："+saved.Id,()=>
                        Confirm(layer,"恢复后仍保留损坏的原件。","从备份恢复",()=>Guard(()=>{store.RecoverBackup(saved.Id);Refresh();notice.Text="已恢复 "+saved.Id;}))));
                }
            }
        }
        try { var migrated=store.MigrateLegacy(); if(!string.IsNullOrEmpty(migrated))notice.Text="已保留旧草稿；对应包 ID："+migrated; }
        catch(Exception ex) {notice.Text="旧草稿未迁移，原件保留："+ex.Message;}
        Guard(Refresh);
    }
}
