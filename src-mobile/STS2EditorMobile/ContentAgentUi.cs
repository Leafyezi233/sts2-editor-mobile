using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using STS2EditorMobile.Content;

namespace STS2EditorMobile;

internal static class ContentAgentUi
{
    // Session memory only. No key is written to disk or attached to a package.
    static string SessionKey = "";
    sealed record Settings(string Endpoint, string Model);
    internal static void Open(Node parent, Func<ContentPackage> readCurrent, Action<ContentPackage> apply)
    {
        var layer=new CanvasLayer { Layer=150 }; parent.AddChild(layer);
        bool alive=true,busy=false; CancellationTokenSource cancellation=null;
        void Cancel() { try { cancellation?.Cancel(); } catch(ObjectDisposedException) { } }
        void Close() { alive=false;Cancel();layer.QueueFree(); }
        layer.TreeExiting += () => { alive=false;Cancel(); };
        var bg=new ColorRect{Color=new Color(.04f,.06f,.09f,1)};bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);layer.AddChild(bg);
        var body=ContentUiLayout.CreateBody(layer,"AI 内容助手 · 提案模式",Close);
        void Label(string text) => body.AddChild(new Label{Text=text,AutowrapMode=TextServer.AutowrapMode.WordSmart});
        LineEdit Field(string caption,string value) { Label(caption);var f=new LineEdit{Text=value,CustomMinimumSize=ContentUiLayout.FieldSize};body.AddChild(f);return f; }
        Button Button(string text,Action action) { var b=ContentUiLayout.ActionButton(text,action);body.AddChild(b);return b; }
        Label("AI 只能读取内容定义和暂存修改；不会运行代码、操作游戏或自动应用。请求会把需求和工具读取的内容发送给你指定的服务。请勿输入隐私或密钥到需求/内容中。使用支持工具调用的 OpenAI 兼容接口。费用由服务商收取。");
        var path=ProjectSettings.GlobalizePath("user://sts2-content-editor/agent-settings.json");
        Settings settings=null;
        try { if(File.Exists(path)) settings=JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)); } catch { /* Invalid optional preferences do not block editor. */ }
        var endpoint=Field("完整 HTTPS 接口地址（包含 /v1/chat/completions；不会自动拼接）",settings?.Endpoint??"");
        var model=Field("模型 ID",settings?.Model??"");
        var key=Field("API Key（仅当前游戏进程内存；关闭游戏后清除）",SessionKey);key.Secret=true;
        Button("清除会话密钥",()=>{ SessionKey="";key.Text=""; });
        var consent=new CheckButton{Text="我同意将需求和相关内容发送到上述服务",CustomMinimumSize=ContentUiLayout.FieldSize};body.AddChild(consent);
        Label("写下需求（最多 6000 字符）；快捷任务仅填入文本，不会自动发送。");
        var prompt=ContentUiLayout.Narrative(body,"");
        Button("快捷：设计一张新卡",()=>prompt.Text="先查看现有内容，新增一张与现有卡不同的平衡卡牌，使用支持的效果，保留其他内容不变。");
        Button("快捷：调整现有卡牌",()=>prompt.Text="查看现有卡牌，把明显过强的数值适度下调，保持 ID、角色归属、机制不变，并解释理由。");
        Button("快捷：设计一个事件",()=>prompt.Text="新增一个简短的第一幕事件，包含有代价的收益选项和免费离开选项，只用支持的事件效果。");
        var status=new Label{Text="尚未发送。每轮最多 6 次请求、24 次工具调用、2 次错误修正，总超时 3 分钟。",AutowrapMode=TextServer.AutowrapMode.WordSmart};body.AddChild(status);
        void Guard(Action action) { try{action();}catch(Exception ex){status.Text="失败："+ex.Message;} }
        Button("保存接口设置（不含密钥）",()=>Guard(()=>{
            ContentAgent.Endpoint(endpoint.Text); if(string.IsNullOrWhiteSpace(model.Text))throw new ArgumentException("请填写模型 ID。");
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);var temp=path+".tmp";
            File.WriteAllText(temp,JsonSerializer.Serialize(new Settings(endpoint.Text.Trim(),model.Text.Trim())));File.Move(temp,path,true);status.Text="已保存地址和模型；密钥不落盘。";
        }));
        Label("变更预览（本地生成；模型解释不是实际变更依据）");
        var preview=ContentUiLayout.Narrative(body,"尚无候选。每项显示新增/修改及字段的前后值。");preview.Editable=false;preview.CustomMinimumSize=new Vector2(0,ContentUiLayout.Pixels(300));
        ContentAgent.Result proposal=null;ContentPackage undo=null;string appliedHash=null;
        Button send=null,accept=null,undoButton=null;
        void Post(Action action) { Callable.From(()=>{ if(alive && GodotObject.IsInstanceValid(layer))action(); }).CallDeferred(); }
        send=Button("生成提案 / 重试（发送到服务）",()=>Guard(()=>{
            if(busy)return;if(!consent.ButtonPressed)throw new ArgumentException("请先确认发送授权。");
            var config=new ContentAgent.Connection(endpoint.Text.Trim(),model.Text.Trim(),key.Text);
            ContentAgent.Endpoint(config.Endpoint); SessionKey=key.Text;
            var snapshot=ContentAgent.Clone(readCurrent());snapshot.Validate();var request=prompt.Text;
            if(string.IsNullOrWhiteSpace(request)||request.Length>6000)throw new ArgumentException("请输入 1–6000 字符需求。");
            cancellation=new CancellationTokenSource();var runCancellation=cancellation;busy=true;send.Disabled=true;accept.Disabled=true;undoButton.Disabled=true;proposal=null;preview.Text="生成中，尚未修改内容。";
            _=Task.Run(async()=>{
                try {
                    var result=await new ContentAgent().Run(config,snapshot,request,text=>Post(()=>status.Text=text),runCancellation.Token);
                    var diff=Describe(snapshot,result.Candidate);
                    Post(()=>{if(runCancellation.IsCancellationRequested){status.Text="已停止；候选已丢弃。";return;}proposal=result;preview.Text=diff;status.Text="候选通过本地结构校验（不代表游戏兼容或平衡）。\n模型说明："+result.Message;accept.Disabled=ContentAgent.Fingerprint(snapshot)==ContentAgent.Fingerprint(result.Candidate);});
                } catch(OperationCanceledException) { Post(()=>status.Text=runCancellation.IsCancellationRequested?"已停止；未应用提案。":"请求超时；未应用提案。"); }
                catch(Exception ex) { Post(()=>status.Text=ex is InvalidOperationException or ArgumentException ? "失败："+ex.Message : "请求/响应处理失败。请检查联网、证书和工具调用兼容性；未应用修改。"); }
                finally { runCancellation.Dispose(); Post(()=>{busy=false;send.Disabled=false;undoButton.Disabled=undo==null;if(ReferenceEquals(cancellation,runCancellation))cancellation=null;}); }
            });
        }));
        Button("停止当前请求",()=>{if(busy)Cancel();});
        accept=Button("应用已预览提案（仅内存，仍需保存草稿）",()=>Guard(()=>{
            if(busy||proposal==null)return;
            var current=readCurrent();if(ContentAgent.Fingerprint(current)!=proposal.BaseHash)throw new InvalidOperationException("原内容已变化，请重新生成，不能覆盖新编辑。");
            var candidate=ContentAgent.Clone(proposal.Candidate);candidate.Validate();var previous=ContentAgent.Clone(current);
            apply(candidate);undo=previous;appliedHash=ContentAgent.Fingerprint(candidate);proposal=null;accept.Disabled=true;undoButton.Disabled=false;
            status.Text="已应用到编辑器内存；没有自动保存/导出。可以撤销本次应用。";
        }));accept.Disabled=true;
        undoButton=Button("撤销上一次 AI 应用（仅本窗口会话）",()=>Guard(()=>{
            if(busy||undo==null)return;
            if(ContentAgent.Fingerprint(readCurrent())!=appliedHash)throw new InvalidOperationException("应用后内容已变化，禁止撤销覆盖，请手动检查。");
            apply(ContentAgent.Clone(undo));undo=null;proposal=null;accept.Disabled=true;undoButton.Disabled=true;preview.Text="已撤销。";status.Text="已恢复应用前的内存内容；没有写磁盘。";
        }));undoButton.Disabled=true;
        Button("丢弃候选（不改变内容）",()=>{ if(busy)return;proposal=null;preview.Text="候选已丢弃。";accept.Disabled=true; });
    }

    internal static string Describe(ContentPackage before,ContentPackage after)
    {
        var output=new System.Text.StringBuilder();int count=0;
        void Group<T>(string label,IEnumerable<T> oldItems,IEnumerable<T> newItems,Func<T,string> id)
        {
            var old=oldItems.ToDictionary(id);
            foreach(var item in newItems)
            {
                var b=JsonSerializer.SerializeToNode(item,ContentAgent.Json)!;
                string key=id(item);
                if(!old.TryGetValue(key,out var previous)) { count++;output.AppendLine("【新增"+label+"】"+key);output.AppendLine(b.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));continue; }
                var a=JsonSerializer.SerializeToNode(previous,ContentAgent.Json)!;
                if(JsonNode.DeepEquals(a,b))continue;count++;output.AppendLine("【修改"+label+"】"+key);
                foreach(var field in b.AsObject()) if(!JsonNode.DeepEquals(a[field.Key],field.Value))
                    output.AppendLine(field.Key+"\n  修改前："+(a[field.Key]?.ToJsonString()??"null")+"\n  修改后："+(field.Value?.ToJsonString()??"null"));
            }
        }
        Group("卡牌",before.Cards,after.Cards,x=>x.CardId);Group("遗物",before.Relics,after.Relics,x=>x.RelicId);
        Group("事件",before.Events,after.Events,x=>x.EventId);Group("角色",before.Characters,after.Characters,x=>x.CharacterId);
        return count==0?"没有内容变更。":"共 "+count+" 项变更；请检查数值、引用及完整效果列表。\n"+output;
    }
}
