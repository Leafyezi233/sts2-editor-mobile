using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using STS2EditorMobile.Content;
using Sts2ContentExport;
namespace STS2EditorMobile;

// Separate drafts from legacy numerical patches; never installs or hot-loads exported code.
internal static class ContentEditorUi
{
    internal static void Open(Node parent,ContentDraftSession session,int initialIndex,string workingName,Action<bool> closed)
    {
        var layer=ContentAuthoringUi.Screen(parent,145);var status=ContentAuthoringUi.Notice();
        Action close=()=>{};
        var box=ContentUiLayout.CreateBody(layer, "卡牌编辑",()=>close(),status);
        void Label(string text) => box.AddChild(new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart });
        LineEdit Text(string caption, string value)
        {
            Label(caption); var field = new LineEdit { Text = value, CustomMinimumSize = ContentUiLayout.FieldSize }; box.AddChild(field); return field;
        }
        Button Button(string text, Action action)
        {
            var b = ContentUiLayout.ActionButton(text, action); box.AddChild(b); return b;
        }
        var package=session.Snapshot();
        package.Name=workingName;
        int selected=initialIndex;
        bool wrote=false;
        Label("自建卡牌 · 所属作品："+package.Name+" ["+package.PackageId+"]。普通补丁不在这个编辑器里。");
        var cardId = Text("卡 ID（首次保存后固定）", "card_"+Guid.NewGuid().ToString("N")[..8]);
        cardId.Editable=selected<0;
        var title = Text("卡名", "新卡");
        var cost = new SpinBox { MinValue = 0, MaxValue = 9, Step = 1, Value = 1, CustomMinimumSize = ContentUiLayout.FieldSize }; Label("费用"); ContentUiLayout.AddNumber(box, cost);
        OptionButton Choice(string label, string[] values)
        {
            Label(label); var choice = new OptionButton { FitToLongestItem=false, ClipText=true, CustomMinimumSize=ContentUiLayout.FieldSize };
            foreach (var value in values) choice.AddItem(value); box.AddChild(choice); return choice;
        }
        var pools = new[] { "IroncladCardPool", "SilentCardPool", "RegentCardPool", "NecrobinderCardPool", "DefectCardPool", "ColorlessCardPool" };
        var pool = Choice("所属角色（决定奖励卡池，初始卡组另设）", new[]{"铁甲战士","静默猎手","储君","死灵契约师","故障机器人","无色卡"});
        pool.Name="card_owner";
        var ownerDetails=new Label { Name="card_owner_details", AutowrapMode=TextServer.AutowrapMode.WordSmart };
        box.AddChild(ownerDetails);
        void ShowOwner()
        {
            int index=pool.Selected-pools.Length;
            ownerDetails.Visible=index>=0 && index<package.Characters.Count;
            if(ownerDetails.Visible) {
                var c=package.Characters[index];
                ownerDetails.Text="自建角色："+c.Title+" ["+c.CharacterId+"]";
            }
        }
        pool.ItemSelected+=_=>ShowOwner();
        void RefreshOwners()
        {
            pool.Clear();foreach(var name in new[]{"铁甲战士","静默猎手","储君","死灵契约师","故障机器人","无色卡"})pool.AddItem(name);
            for(int i=0;i<package.Characters.Count;i++) {
                var c=package.Characters[i];
                var text=new System.Globalization.StringInfo(c.Title);
                // The popup measures every option. Keep rows compact even if resized;
                // ordinal disambiguates identical prefixes; full ID and name appear below.
                string shortTitle=text.LengthInTextElements<=4?c.Title:text.SubstringByTextElements(0,4)+"…";
                pool.AddItem((i+1)+". "+shortTitle);
                pool.SetItemTooltip(pools.Length+i,c.Title+" ["+c.CharacterId+"]");
            }
            ShowOwner();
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
            var check = new CheckButton { Text=item.Item2,AutowrapMode=TextServer.AutowrapMode.WordSmart,CustomMinimumSize=ContentUiLayout.FieldSize }; box.AddChild(check); keywords.Add(item.Item1,check);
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
        void Guard(Action a) { try { a(); } catch(Exception e) { status.Text="失败："+e.Message; } }
        ContentPackage Capture()
        {
            var c=ContentAgent.Clone(package);
            var card = new CardDefinition { CardId=selected<0 ? cardId.Text : package.Cards[selected].CardId,Title=title.Text,Cost=(int)cost.Value,UpgradedCost=upgradeCost.Value<0 ? null : (int)upgradeCost.Value,
                Pool=pool.Selected<6?pools[pool.Selected]:"ColorlessCardPool",CharacterId=pool.Selected>=6?package.Characters[pool.Selected-6].CharacterId:null,Type=types[type.Selected],Rarity=rarities[rarity.Selected],
                Keywords=keywords.Where(k=>k.Value.ButtonPressed).Select(k=>k.Key).ToList(),Effects=rows.Select(r=>r()).ToList() };
            if(selected<0)c.Cards.Add(card);else c.Cards[selected]=card;
            return c;
        }
        void Show(int index)
        {
            selected=index;cardId.Editable=false; var c=package.Cards[index]; cardId.Text=c.CardId;title.Text=c.Title;cost.Value=c.Cost;
            RefreshOwners();pool.Select(c.CharacterId!=null ? 6+package.Characters.FindIndex(x=>x.CharacterId==c.CharacterId) : Array.IndexOf(pools,c.Pool));ShowOwner();
            upgradeCost.Value=c.UpgradedCost ?? -1;type.Select(Array.IndexOf(types,c.Type));rarity.Select(Array.IndexOf(rarities,c.Rarity));
            foreach(var item in keywords) item.Value.ButtonPressed=c.Keywords.Contains(item.Key);
            foreach(var child in effects.GetChildren()) { effects.RemoveChild(child);child.QueueFree(); } rows.Clear();
            foreach(var e in c.Effects) AddEffect(e);
        }
        if(selected>=0) Show(selected); else RefreshOwners();
        var initialForm=ContentAgent.Fingerprint(Capture());
        bool Dirty()
        {
            try {return ContentAgent.Fingerprint(Capture())!=initialForm;}
            catch {return true;}
        }
        close=()=>{
            void Leave(){layer.QueueFree();closed(wrote);}
            if(Dirty())ContentAuthoringUi.Confirm(layer,"卡牌表单有未保存修改。已保存的作品不会删除。","舍弃未保存修改并返回",Leave);
            else Leave();
        };
        void Save(bool export)
        {
            var candidate=Capture();
            string result;
            try {
                if(export)result=ContentAuthoringUi.ExportNotice(session.SaveAndExport(candidate,ContentAuthoringUi.BuildZip));
                else {session.Save(candidate);result="卡牌已经保存到作品草稿。";}
            }
            catch(DraftSavedExportException ex){result=ex.Message+" 可直接重试导出，无需重新添加此卡。";}
            package=session.Snapshot();wrote=true;Show(package.Cards.FindIndex(c=>c.CardId==cardId.Text));
            initialForm=ContentAgent.Fingerprint(Capture());status.Text=result;
        }
        Button("添加效果",()=>{ if(rows.Count<32) AddEffect(new EffectDefinition()); });
        Button("保存当前卡到草稿",()=>Guard(()=>Save(false)));
        Button("保存并导出独立 MOD ZIP",()=>Guard(()=>Save(true)));
        Button("AI 内容助手（只提案，不自动保存）",()=>Guard(()=>{
            var current=Capture();current.Validate();
            string id=selected<0 ? cardId.Text : package.Cards[selected].CardId;
            ContentAgentUi.Open(layer,()=>Capture(),updated=>{
                var next=updated.Cards.FindIndex(c=>c.CardId==id);
                if(next<0)throw new InvalidOperationException("提案不能移除正在编辑的卡牌。");
                package=updated;Show(next);
                status.Text="提案已应用于当前表单；请检查后保存。";
            });
        }));
        Button("返回内容包",()=>close());
    }
}
