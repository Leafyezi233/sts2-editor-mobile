using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using STS2EditorMobile.Content;
using Sts2ContentExport;
namespace STS2EditorMobile;

// Separate drafts from legacy numerical patches; never installs or hot-loads exported code.
public static class ContentEditorUi
{
    static string DirectoryPath => ProjectSettings.GlobalizePath("user://sts2-content-editor");
    public static void Open(Node parent)
    {
        var layer = new CanvasLayer { Layer = 130 };
        parent.AddChild(layer);
        var bg = new ColorRect { Color = new Color(.06f,.06f,.09f,.99f) };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect); layer.AddChild(bg);
        var box = ContentUiLayout.CreateBody(layer, "内容包 · 卡牌编辑", () => layer.QueueFree());
        void Label(string text) => box.AddChild(new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart });
        LineEdit Text(string caption, string value)
        {
            Label(caption); var field = new LineEdit { Text = value, CustomMinimumSize = ContentUiLayout.FieldSize }; box.AddChild(field); return field;
        }
        Button Button(string text, Action action)
        {
            var b = ContentUiLayout.ActionButton(text, action); box.AddChild(b); return b;
        }
        Label("内容包 · 卡牌 / 遗物 / 事件 / 角色 · 实验版 v0.111 / 单人。保存草稿不会修改当前游戏。ID 导出后不要更改。");
        var package = new ContentPackage { PackageId = "pack_" + Guid.NewGuid().ToString("N")[..12], Name = "我的新卡包" };
        var packageId = Text("包 ID（小写英文/数字/下划线）", package.PackageId);
        var packageName = Text("包名称", package.Name);
        var selector = new OptionButton { CustomMinimumSize = ContentUiLayout.FieldSize }; box.AddChild(selector);
        var cardId = Text("卡 ID", "card_one");
        var title = Text("卡名", "新卡");
        var cost = new SpinBox { MinValue = 0, MaxValue = 9, Step = 1, Value = 1, CustomMinimumSize = ContentUiLayout.FieldSize }; Label("费用"); ContentUiLayout.AddNumber(box, cost);
        OptionButton Choice(string label, string[] values)
        {
            Label(label); var choice = new OptionButton { CustomMinimumSize = ContentUiLayout.FieldSize };
            foreach (var value in values) choice.AddItem(value); box.AddChild(choice); return choice;
        }
        var pools = new[] { "IroncladCardPool", "SilentCardPool", "RegentCardPool", "NecrobinderCardPool", "DefectCardPool", "ColorlessCardPool" };
        var pool = Choice("所属角色（决定奖励卡池，初始卡组另设）", new[]{"铁甲战士","静默猎手","储君","死灵契约师","故障机器人","无色卡"});
        void RefreshOwners()
        {
            pool.Clear();foreach(var name in new[]{"铁甲战士","静默猎手","储君","死灵契约师","故障机器人","无色卡"})pool.AddItem(name);
            foreach(var c in package.Characters)pool.AddItem("自建："+c.Title+" ["+c.CharacterId+"]");
        }
        var types = new[] { "Auto", "Attack", "Skill" };
        var rarities = new[] { "Common", "Uncommon", "Rare" };
        var type = Choice("卡牌类型", new[]{"自动判断","攻击","技能"});
        var rarity = Choice("稀有度", new[]{"普通","罕见","稀有"});
        Label("升级费用（-1 表示保持原费用）");
        var upgradeCost = new SpinBox { MinValue=-1,MaxValue=9,Step=1,Value=-1,CustomMinimumSize=ContentUiLayout.FieldSize }; ContentUiLayout.AddNumber(box, upgradeCost);
        var keywords = new System.Collections.Generic.Dictionary<string,CheckButton>();
        foreach (var item in new[] { ("Exhaust","消耗"),("Ethereal","虚无"),("Innate","固有"),("Retain","保留") })
        {
            var check = new CheckButton { Text=item.Item2,CustomMinimumSize=ContentUiLayout.FieldSize }; box.AddChild(check); keywords.Add(item.Item1,check);
        }
        Label("效果按添加顺序执行；含伤害、虚弱或易伤则目标为敌人，否则为自身。Auto 自动选择攻击或技能。");
        var effects = new VBoxContainer(); box.AddChild(effects);
        var rows = new System.Collections.Generic.List<Func<EffectDefinition>>();
        void AddEffect(EffectDefinition e)
        {
            var row = ContentUiLayout.Section(effects, "卡牌效果");
            row.AddChild(new Label { Text="效果 / 基础值 / 升级值", AutowrapMode=TextServer.AutowrapMode.WordSmart });
            var kind = new OptionButton { CustomMinimumSize = ContentUiLayout.FieldSize };
            string[] keys = { "damage", "block", "draw", "energy", "strength", "weak", "vulnerable" };
            foreach(var name in new[]{"伤害","格挡","抽牌","能量","自身力量","敌人虚弱","敌人易伤"}) kind.AddItem(name);
            kind.Select(Array.IndexOf(keys,e.Kind)); row.AddChild(kind);
            var amount = new SpinBox { MinValue=0,MaxValue=999,Step=1,Value=e.Amount,CustomMinimumSize=ContentUiLayout.FieldSize }; row.AddChild(new Label { Text="基础数值" }); ContentUiLayout.AddNumber(row, amount);
            var upgraded = new SpinBox { MinValue=0,MaxValue=999,Step=1,Value=e.UpgradedAmount,CustomMinimumSize=ContentUiLayout.FieldSize }; row.AddChild(new Label { Text="升级后数值" }); ContentUiLayout.AddNumber(row, upgraded);
            Func<EffectDefinition> read = () => new EffectDefinition { Kind=keys[kind.Selected],Amount=(int)amount.Value,UpgradedAmount=(int)upgraded.Value };
            rows.Add(read);
            var remove = ContentUiLayout.ActionButton("删除此效果", () => { }); row.AddChild(remove);
            remove.Pressed += () => { rows.Remove(read); row.GetParent().QueueFree(); };
        }
        Label("每行：效果 / 基础值 / 升级值");
        AddEffect(new EffectDefinition());
        var status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart }; box.AddChild(status);
        void Guard(Action a) { try { a(); } catch(Exception e) { status.Text="失败："+e.Message; } }
        int selected = -1;
        bool cardFormActive = true;
        void Refresh()
        {
            selector.Clear(); foreach(var c in package.Cards) selector.AddItem(c.CardId+" · "+c.Title);
            if(selected>=0) selector.Select(selected);
        }
        void Store()
        {
            if(!cardFormActive) { package.PackageId=packageId.Text;package.Name=packageName.Text;package.Validate();return; }
            var card = new CardDefinition { CardId=cardId.Text,Title=title.Text,Cost=(int)cost.Value,UpgradedCost=upgradeCost.Value<0 ? null : (int)upgradeCost.Value,Pool=pool.Selected<6?pools[pool.Selected]:"ColorlessCardPool",CharacterId=pool.Selected>=6?package.Characters[pool.Selected-6].CharacterId:null,Type=types[type.Selected],Rarity=rarities[rarity.Selected],Keywords=keywords.Where(k=>k.Value.ButtonPressed).Select(k=>k.Key).ToList(),Effects=rows.Select(r=>r()).ToList() };
            // Validate a candidate before replacing the working draft.
            var candidate = new ContentPackage { SchemaVersion=3,PackageId=packageId.Text,Name=packageName.Text,Cards=package.Cards.ToList(),Relics=package.Relics.ToList(),Events=package.Events.ToList(),Characters=package.Characters.ToList() };
            if(selected<0) candidate.Cards.Add(card); else candidate.Cards[selected]=card;
            candidate.Validate(); package=candidate; if(selected<0) selected=package.Cards.Count-1; Refresh();
        }
        void Show(int index)
        {
            cardFormActive=true;selected=index; var c=package.Cards[index]; cardId.Text=c.CardId;title.Text=c.Title;cost.Value=c.Cost;
            RefreshOwners();pool.Select(c.CharacterId!=null ? 6+package.Characters.FindIndex(x=>x.CharacterId==c.CharacterId) : Array.IndexOf(pools,c.Pool));
            upgradeCost.Value=c.UpgradedCost ?? -1;type.Select(Array.IndexOf(types,c.Type));rarity.Select(Array.IndexOf(rarities,c.Rarity));
            foreach(var item in keywords) item.Value.ButtonPressed=c.Keywords.Contains(item.Key);
            foreach(var child in effects.GetChildren()) { effects.RemoveChild(child);child.QueueFree(); } rows.Clear();
            foreach(var e in c.Effects) AddEffect(e); Refresh();
        }
        selector.ItemSelected += i => Guard(()=>{ int next=(int)i; Store();Show(next); });
        Button("添加效果",()=>{ if(rows.Count<32) AddEffect(new EffectDefinition()); });
        Button("保存当前卡",()=>Guard(()=>{ Store(); status.Text="当前卡已保存到内存；保存草稿可写入磁盘。"; }));
        Button("添加下一张（复制当前效果）",()=>Guard(()=>{ if(cardFormActive) Store(); cardFormActive=true;selected=-1; cardId.Text="card_"+Guid.NewGuid().ToString("N")[..8]; title.Text="新卡"; status.Text="正在编辑新卡，保存后加入包。"; }));
        Button("保存草稿",()=>Guard(()=>{
            Store(); System.IO.Directory.CreateDirectory(DirectoryPath);
            var path=Path.Combine(DirectoryPath,"draft.json"); var temp=path+".tmp";
            File.WriteAllText(temp,JsonSerializer.Serialize(package,new JsonSerializerOptions { WriteIndented=true })); File.Move(temp,path,true);
            status.Text="草稿已保存："+path;
        }));
        Button("读取已保存草稿（替换未保存编辑）",()=>Guard(()=>{
            var loaded=JsonSerializer.Deserialize<ContentPackage>(File.ReadAllText(Path.Combine(DirectoryPath,"draft.json"))) ?? throw new InvalidDataException("Empty draft");
            loaded.UpgradeToCurrent(); package=loaded;packageId.Text=package.PackageId;packageName.Text=package.Name; if(package.Cards.Count>0) Show(0); else { selected=-1;cardFormActive=false;RefreshOwners();Refresh(); } status.Text="草稿已读取。无卡牌时不会自动提交卡表单；点添加下一张可开始新卡。";
        }));
        Button("导出独立 MOD ZIP",()=>Guard(()=>{
            Store(); using var stream=typeof(ContentEditorUi).Assembly.GetManifestResourceStream("content-template.dll") ?? throw new InvalidDataException("Missing template");
            using var data=new MemoryStream();stream.CopyTo(data);
            var bytes=PackageExporter.BuildModZip(package,data.ToArray()); System.IO.Directory.CreateDirectory(DirectoryPath);
            var path=Path.Combine(DirectoryPath,package.PackageId+"_"+Guid.NewGuid().ToString("N")[..8]+".zip"); File.WriteAllBytes(path,bytes);
            status.Text="已导出："+path+"\n请解压到启动器的 mods 目录，启用后重启；无需编辑器。Android 文件分享/安装尚未接入。";
        }));
        Button("管理角色 / 遗物 / 事件（先保存当前卡；此按钮不自动提交）",()=>Guard(()=>{
            var candidate = new ContentPackage { SchemaVersion=3,PackageId=packageId.Text,Name=packageName.Text,Cards=package.Cards.ToList(),Relics=package.Relics.ToList(),Events=package.Events.ToList(),Characters=package.Characters.ToList() };
            AdditionalContentUi.Open(parent,candidate,updated=>{ var previousId=selected>=0?package.Cards[selected].CardId:null;package=updated;packageId.Text=package.PackageId;packageName.Text=package.Name;
                RefreshOwners();int next=package.Cards.FindIndex(c=>c.CardId==previousId);if(next>=0)Show(next);else if(package.Cards.Count>0)Show(0);else{selected=-1;cardFormActive=false;Refresh();}
                status.Text="内容包已更新，角色选择已刷新。未保存的新卡表单未加入包。"; });
        }));
        Button("AI 内容助手（先将当前卡保存到内存，不写磁盘）",()=>Guard(()=>{
            Store();
            ContentAgentUi.Open(layer,()=>ContentAgent.Clone(package),updated=>{
                var previousId=selected>=0?package.Cards[selected].CardId:null;
                package=updated;packageId.Text=package.PackageId;packageName.Text=package.Name;RefreshOwners();
                int next=package.Cards.FindIndex(c=>c.CardId==previousId);
                if(next>=0)Show(next);else if(package.Cards.Count>0)Show(0);else{selected=-1;cardFormActive=false;Refresh();}
                status.Text="AI 内容已更新到内存；请检查后保存草稿或导出。";
            });
        }));
        Button("关闭（未保存编辑将丢失）",()=>layer.QueueFree());
    }
}
