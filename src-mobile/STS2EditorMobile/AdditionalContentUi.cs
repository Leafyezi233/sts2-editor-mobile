using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using STS2EditorMobile.Content;
using Sts2ContentExport;

namespace STS2EditorMobile;

// All editors in a project share one optimistic, disk-backed session.
internal static class AdditionalContentUi
{
    internal static void Open(Node parent, ContentDraftSession session, Action closed)
    {
        var package=session.Snapshot();
        var layer=ContentAuthoringUi.Screen(parent,140);
        var status=ContentAuthoringUi.Notice();
        Func<ContentPackage> currentForm=null;
        string baseline=null;
        bool isNewForm=false;
        Action close=()=>{};
        var root=ContentUiLayout.CreateBody(layer,"内容包 · 事件 / 角色 / 遗物 / 卡牌",()=>close(),status);
        void Label(VBoxContainer box,string text) => box.AddChild(new Label { Text=text,AutowrapMode=TextServer.AutowrapMode.WordSmart });
        Button Button(VBoxContainer box,string text,Action action)
        {
            var b=ContentUiLayout.ActionButton(text,action); box.AddChild(b); return b;
        }
        LineEdit Text(VBoxContainer box,string caption,string value)
        {
            Label(box,caption); var field=new LineEdit { Text=value,CustomMinimumSize=ContentUiLayout.FieldSize }; box.AddChild(field); return field;
        }
        SpinBox Number(VBoxContainer box,string caption,int value,int min,int max)
        {
            Label(box,caption); var n=new SpinBox { MinValue=min,MaxValue=max,Step=1,Value=value,CustomMinimumSize=ContentUiLayout.FieldSize }; ContentUiLayout.AddNumber(box,n);return n;
        }
        CheckButton Check(VBoxContainer box,string caption,bool value)
        {
            var c=new CheckButton { Text=caption,ButtonPressed=value,AutowrapMode=TextServer.AutowrapMode.WordSmart,CustomMinimumSize=ContentUiLayout.FieldSize };box.AddChild(c);return c;
        }
        OptionButton Choice(VBoxContainer box,string caption,string value,string[] values)
        {
            Label(box,caption);var c=new OptionButton { CustomMinimumSize=ContentUiLayout.FieldSize };foreach(var v in values)c.AddItem(Display(v));c.Select(Math.Max(0,Array.IndexOf(values,value)));box.AddChild(c);return c;
        }
        string Display(string value) => value switch {
            "Ironclad" => "铁甲战士", "Silent" => "静默猎手", "Regent" => "储君", "Necrobinder" => "死灵契约师", "Defect" => "故障机器人",
            "Common" => "普通", "Uncommon" => "罕见", "Rare" => "稀有", "obtained" => "获得时", "combat_start" => "战斗开始", "turn_start" => "自己的回合开始", "victory" => "战斗胜利",
            "block" => "获得格挡", "draw" => "抽牌", "energy" => "获得能量", "strength" => "获得力量", "dexterity" => "获得敏捷",
            "damage_all" => "对所有敌人造成伤害", "weak_all" => "给予所有敌人虚弱", "vulnerable_all" => "给予所有敌人易伤", "poison_all" => "给予所有敌人中毒",
            "CombatOnly" => "仅战斗中使用", "AnyTime" => "任意时机可用", "Self" => "自身", "AnyEnemy" => "单体敌人", "AllEnemies" => "全体敌人",
            "damage" => "对单体敌人造成伤害", "weak" => "给予单体敌人虚弱", "vulnerable" => "给予单体敌人易伤", "poison" => "给予单体敌人中毒",
            "heal" => "恢复生命", "gain_max_hp" => "增加最大生命", "lose_max_hp" => "减少最大生命", "gold" => "获得金币", "pay_gold" => "支付金币", "lose_hp" => "失去生命", "grant_card" => "获得本包卡牌", "grant_relic" => "获得本包遗物", "grant_potion" => "获得本包药水", _ => value };
        TextEdit Narrative(VBoxContainer box,string caption,string value) { Label(box,caption);return ContentUiLayout.Narrative(box,value); }
        void Clear(VBoxContainer box) { foreach(var node in box.GetChildren()){box.RemoveChild(node);node.QueueFree();} }
        void Guard(Action action){try{action();}catch(Exception e){status.Text="失败："+e.Message;}}
        Label(root,"这里编辑你自己的内容包，不会改写原版事件或角色。保存后可继续编辑；导出同一份内容才会生成独立 MOD。");
        Label(root,"包 ID（固定，改包名不影响存档身份）："+package.PackageId);
        var packageName=Text(root,"包名",package.Name);
        var summary=new Label { AutowrapMode=TextServer.AutowrapMode.WordSmart };root.AddChild(summary);
        var eventList=ContentUiLayout.Section(root,"事件");
        var characterList=ContentUiLayout.Section(root,"角色");
        var relicList=ContentUiLayout.Section(root,"遗物");
        var potionList=ContentUiLayout.Section(root,"药水");
        var cardList=ContentUiLayout.Section(root,"卡牌");
        var editor=new VBoxContainer {Name="content_item_editor"};root.AddChild(editor);
        ContentPackage Candidate()
        {
            var result=session.Snapshot(); result.Name=packageName.Text;
            result.SchemaVersion=ContentPackage.CurrentSchemaVersion;
            return result;
        }
        ContentPackage Read() => currentForm==null ? Candidate() : currentForm();
        bool ItemDirty()
        {
            if(currentForm==null)return false;
            try {
                var now=currentForm(); now.Name=""; // Name is owned by the hub, not discarded by switching tabs.
                return isNewForm || ContentAgent.Fingerprint(now)!=baseline;
            } catch {return true;}
        }
        void Reset()
        {
            currentForm=null;baseline=null;isNewForm=false;Clear(editor);
        }
        T DeepCopy<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;
        void DeleteItem(string kind, string displayTitle, Action<ContentPackage> remove)
        {
            ContentAuthoringUi.Confirm(layer, $"确认删除{kind}「{displayTitle}」？若其他内容仍引用它，将自动拦截以防坏包。", "确认删除", () => Guard(() =>
            {
                var candidate = Candidate();
                remove(candidate);
                candidate.Validate();
                session.Save(candidate);
                package = session.Snapshot();
                packageName.Text = package.Name;
                Reset();
                Refresh();
                status.Text = $"已删除{kind}「{displayTitle}」。";
            }));
        }
        void ChangeItem(Action action)
        {
            if(ItemDirty())ContentAuthoringUi.Confirm(layer,"当前表单尚未保存。返回继续编辑，或舍弃该表单并切换。","舍弃表单并切换",()=>Guard(()=>{Reset();action();}));
            else Guard(()=>{Reset();action();});
        }
        close=()=>{
            void Leave(){layer.QueueFree();closed();}
            if(ItemDirty()||packageName.Text!=package.Name)
                ContentAuthoringUi.Confirm(layer,"离开会舍弃未保存的表单或包名。已保存草稿不会删除。","舍弃未保存修改并返回",Leave);
            else Leave();
        };
        void Commit(bool export)
        {
            var candidate=Read();
            string result;
            try {
                if(export)result=ContentAuthoringUi.ExportNotice(session.SaveAndExport(candidate,ContentAuthoringUi.BuildZip));
                else {session.Save(candidate);result="已保存至草稿。可从「我的内容包」重开。";}
            }
            catch(DraftSavedExportException ex){result=ex.Message+" 可在内容列表重新导出，无需再次添加。";}
            package=session.Snapshot();packageName.Text=package.Name;Reset();Refresh();status.Text=result;
        }
        void Form(string kind, bool fresh, Func<ContentPackage> capture)
        {
            currentForm=capture;isNewForm=fresh;
            var initial=capture();initial.Name="";baseline=ContentAgent.Fingerprint(initial);
            Button(editor,"保存此"+kind+"到草稿",()=>Guard(()=>Commit(false)));
            Button(editor,"保存当前表单并导出独立 MOD",()=>Guard(()=>Commit(true)));
            Button(editor,"返回内容列表",()=>ChangeItem(()=>{}));
            // Scroll the actual first field into view, after the new layout is measured.
            ContentUiLayout.Reveal(editor);
        }
        void Cards(int index)=>ChangeItem(()=>{
            var before=packageName.Text;
            ContentEditorUi.Open(layer,session,index,before,saved=>{
                package=session.Snapshot();packageName.Text=saved?package.Name:before;Refresh();
            });
        });
        // Action rows are vertical to remain usable on narrow touch screens.
        Func<List<ContentAction>> Actions(VBoxContainer box,List<ContentAction> initial,string[] kinds)
        {
            var rows=new List<Func<ContentAction>>();
            var list=new VBoxContainer();box.AddChild(list);
            void Add(ContentAction action)
            {
                var row=ContentUiLayout.Section(list,"效果");
                var kind=Choice(row,"效果",action.Kind,kinds);
                var amount=Number(row,"数值（内容奖励固定为 1）",action.Amount,1,999);
                var reference=Text(row,"奖励内容 ID（仅发卡/发遗物/发药水填写，同包）",action.Content?.ContentId ?? "");
                Func<ContentAction> read=()=>new ContentAction { Kind=kinds[kind.Selected],Amount=(int)amount.Value,Content=kinds[kind.Selected] is "grant_card" or "grant_relic" or "grant_potion" ? new ContentReference { PackageId=package.PackageId,Kind=kinds[kind.Selected]=="grant_card"?"card":kinds[kind.Selected]=="grant_relic"?"relic":"potion",ContentId=reference.Text } : null };
                rows.Add(read);Button(row,"删除效果",()=>{rows.Remove(read);row.GetParent().QueueFree();});
            }
            foreach(var a in initial)Add(a);
            Button(box,"添加效果（按添加顺序执行）",()=>{if(rows.Count<32)Add(new ContentAction { Kind=kinds[0] });});
            return ()=>rows.Select(r=>r()).ToList();
        }
        void EditCharacter(int index, CharacterDefinition cloneOverride = null)
        {
            Clear(editor);
            var original=cloneOverride ?? (index<0?new CharacterDefinition { CharacterId="character_"+Guid.NewGuid().ToString("N")[..8] }:package.Characters[index]);
            Label(editor,"这里编辑本包自建角色。选择原版模板只借用资源，不会修改游戏原有角色。");
            var id=Text(editor,"角色 ID（首次保存后锁定）",original.CharacterId);
            id.Editable=index<0;
            var title=Text(editor,"角色名称",original.Title);var description=Narrative(editor,"角色介绍",original.Description);
            var bases=ContentPackage.BuiltInCharacters;
            var template=Choice(editor,"原版模板（复用外观、动画、音效等资源）",original.BaseCharacter,bases);
            var hp=Number(editor,"初始生命",original.StartingHp,1,999);var gold=Number(editor,"初始金币",original.StartingGold,0,9999);
            var baseDeck=Check(editor,"保留模板角色初始卡组，再添加下方卡牌",original.UseBaseStartingDeck);
            var baseRelics=Check(editor,"保留模板角色初始遗物，再添加下方遗物",original.UseBaseStartingRelics);
            Label(editor,"这里设置的是开局带什么。没有专属卡时，卡牌奖励使用原版模板的卡池；给本包卡牌设置「所属角色」后，才用该角色的专属卡池。选为初始卡不更改归属。遗物仍属共享遗物池。");
            Label(editor,"本包初始卡每种 1–20 张（0 不加入），最多 64 种、合计 100 张；本包初始遗物每件只能选一次，最多 16 件。不计模板自带内容。关闭模板的任一初始项时，该项至少从本包选一件。");
            // Keep previously chosen cards and relics in their saved order. New selections follow package order.
            var cards=new List<(string Id,SpinBox Count)>();
            int DeckOrder(string cardId)
            {
                int position=original.StartingDeck.FindIndex(entry=>entry.CardId==cardId);
                return position<0?int.MaxValue:position;
            }
            foreach(var c in package.Cards.OrderBy(c=>DeckOrder(c.CardId)))
                cards.Add((c.CardId,Number(editor,"初始卡："+c.Title+" ["+c.CardId+"] 数量（0 不加入）",original.StartingDeck.FirstOrDefault(x=>x.CardId==c.CardId)?.Count??0,0,20)));
            var relics=new List<(string Id,CheckButton Check)>();
            int RelicOrder(string relicId)
            {
                int position=original.StartingRelics.IndexOf(relicId);
                return position<0?int.MaxValue:position;
            }
            foreach(var r in package.Relics.OrderBy(r=>RelicOrder(r.RelicId)))
                relics.Add((r.RelicId,Check(editor,"初始遗物："+r.Title+" ["+r.RelicId+"]",original.StartingRelics.Contains(r.RelicId))));
            Form("角色",index<0,()=>{
                var candidate=Candidate();var character=new CharacterDefinition { CharacterId=index<0?id.Text:original.CharacterId,Title=title.Text,Description=description.Text,BaseCharacter=bases[template.Selected],StartingHp=(int)hp.Value,StartingGold=(int)gold.Value,UseBaseStartingDeck=baseDeck.ButtonPressed,UseBaseStartingRelics=baseRelics.ButtonPressed,
                    StartingDeck=cards.Where(x=>x.Count.Value>0).Select(x=>new StartingCardDefinition { CardId=x.Id,Count=(int)x.Count.Value }).ToList(),StartingRelics=relics.Where(x=>x.Check.ButtonPressed).Select(x=>x.Id).ToList() };
                if(index<0)candidate.Characters.Add(character);else candidate.Characters[index]=character;
                return candidate;
            });
            if(index>=0)
            {
                Button(editor,"复制此角色为新角色",()=>{var copy=DeepCopy(original);copy.CharacterId="character_"+Guid.NewGuid().ToString("N")[..8];copy.Title=original.Title+"（副本）";EditCharacter(-1,copy);}).Name="duplicate_character";
                Button(editor,"删除此角色",()=>DeleteItem("角色",original.Title,p=>p.Characters.RemoveAt(index))).Name="delete_character";
            }
        }
        void EditRelic(int index, RelicDefinition presetOverride = null)
        {
            Clear(editor);
            var original=presetOverride ?? (index<0?new RelicDefinition { RelicId="relic_"+Guid.NewGuid().ToString("N")[..8],Title="新遗物",Rules=new(){ new() { Trigger="combat_start", Effects=new(){ new() { Kind="block", Amount=6 } } } } }:package.Relics[index]);
            if(index<0)
            {
                var presetBox=ContentUiLayout.Section(editor,"快捷遗物预设（一键套用后可自由微调）");
                Button(presetBox,"预设：每 3 回合 +1 能量（带计数）",()=>EditRelic(-1,RelicExample.CreatePreset(original.RelicId,"every_3_turns_energy"))).Name="relic_preset_energy";
                Button(presetBox,"预设：战斗开始全敌 1 易伤",()=>EditRelic(-1,RelicExample.CreatePreset(original.RelicId,"combat_start_vuln_all")));
                Button(presetBox,"预设：每回合全敌 3 伤害",()=>EditRelic(-1,RelicExample.CreatePreset(original.RelicId,"turn_start_damage_all")));
                Button(presetBox,"预设：半血以下格挡 + 力量",()=>EditRelic(-1,RelicExample.CreatePreset(original.RelicId,"low_hp_shield")));
            }
            var id=Text(editor,"遗物 ID（首次保存后固定）",original.RelicId);id.Editable=index<0;var title=Text(editor,"名称",original.Title);
            var desc=Narrative(editor,"描述（请与规则保持一致）",original.Description);var flavor=Narrative(editor,"风味文字",original.Flavor);
            string[] rarities={"Common","Uncommon","Rare"};var rarity=Choice(editor,"稀有度",original.Rarity,rarities);
            var shops=Check(editor,"可在商店出现",original.AllowInShops);
            var relicArt=ContentAssetPickerUi.AddPickerSection(layer,editor,"自定义遗物图标（可选 PNG）","relic",original.CustomArtAssetId,package.Assets);
            var rules=new List<Func<RelicRuleDefinition>>();var rulesBox=new VBoxContainer();editor.AddChild(rulesBox);
            string[] relicActionKinds={"block","draw","energy","strength","dexterity","damage_all","weak_all","vulnerable_all","poison_all","heal","gain_max_hp","lose_max_hp","gold","lose_hp","grant_card","grant_relic","grant_potion"};
            void Rule(RelicRuleDefinition definition)
            {
                var row=ContentUiLayout.Section(rulesBox,"触发规则");
                string[] triggers={"obtained","combat_start","turn_start","victory"};var trigger=Choice(row,"触发：获得 / 战斗开始 / 自己回合开始 / 胜利",definition.Trigger,triggers);
                var thresholdMax=Number(row,"生命百分比上限（0 表示无条件）",definition.HealthPercentAtMost??0,0,100);
                var thresholdMin=Number(row,"生命百分比下限（0 表示无条件）",definition.HealthPercentAtLeast??0,0,100);
                var everyN=Number(row,"每 N 回合触发（0 不限，仅自己回合开始，填 2–20）",definition.TriggerEveryNTurns??0,0,20);
                var maxTriggers=Number(row,"每战最多触发次数（0 不限，仅战斗触发）",definition.MaxTriggersPerCombat??0,0,99);
                var once=Check(row,"每场战斗最多一次（仅战斗触发）",definition.OncePerCombat);
                Label(row,"战斗触发支持：格挡/抽牌/能量/力量/敏捷/全敌伤害/全敌虚弱/全敌易伤/全敌中毒；获得与胜利支持：回血/金币/扣血/发卡/发遗物。");
                var actions=Actions(row,definition.Effects,relicActionKinds);
                Func<RelicRuleDefinition> read=()=>new RelicRuleDefinition {
                    Trigger=triggers[trigger.Selected],
                    HealthPercentAtMost=thresholdMax.Value==0?null:(int)thresholdMax.Value,
                    HealthPercentAtLeast=thresholdMin.Value==0?null:(int)thresholdMin.Value,
                    TriggerEveryNTurns=everyN.Value==0?null:(int)everyN.Value,
                    MaxTriggersPerCombat=maxTriggers.Value==0?null:(int)maxTriggers.Value,
                    OncePerCombat=once.ButtonPressed,
                    Effects=actions()
                };
                rules.Add(read);Button(row,"删除规则",()=>{rules.Remove(read);row.GetParent().QueueFree();});
            }
            foreach(var r in original.Rules)Rule(r);
            Button(editor,"添加规则",()=>{if(rules.Count<16)Rule(new RelicRuleDefinition());});
            Form("遗物",index<0,()=>{
                var candidate=Candidate();var relic=new RelicDefinition { RelicId=index<0?id.Text:original.RelicId,Title=title.Text,Description=desc.Text,Flavor=flavor.Text,Rarity=rarities[rarity.Selected],AllowInShops=shops.ButtonPressed,Rules=rules.Select(r=>r()).ToList(),CustomArtAssetId=relicArt.AssetId };
                if(index<0)candidate.Relics.Add(relic);else candidate.Relics[index]=relic;
                ContentAssetPickerUi.ApplyToPackage(candidate,relicArt);
                return candidate;
            });
            if(index>=0)
            {
                Button(editor,"复制此遗物为新遗物",()=>{var copy=DeepCopy(original);copy.RelicId="relic_"+Guid.NewGuid().ToString("N")[..8];copy.Title=original.Title+"（副本）";EditRelic(-1,copy);}).Name="duplicate_relic";
                Button(editor,"删除此遗物",()=>DeleteItem("遗物",original.Title,p=>p.Relics.RemoveAt(index))).Name="delete_relic";
            }
        }
        void EditPotion(int index, PotionDefinition presetOverride = null)
        {
            Clear(editor);
            var original=presetOverride ?? (index<0?new PotionDefinition { PotionId="potion_"+Guid.NewGuid().ToString("N")[..8],Title="新药水",Description="获得 2 点力量。",Effects=new(){ new() { Kind="strength", Amount=2 } } }:package.Potions[index]);
            if(index<0)
            {
                var presetBox=ContentUiLayout.Section(editor,"快捷药水预设（一键套用后可自由微调）");
                Button(presetBox,"预设：战吼合剂（自身 +2 力量）",()=>EditPotion(-1,PotionExample.CreatePreset(original.PotionId,"strength_brew"))).Name="potion_preset_strength";
                Button(presetBox,"预设：烈焰烧瓶（单体 20 伤害）",()=>EditPotion(-1,PotionExample.CreatePreset(original.PotionId,"fire_flask")));
                Button(presetBox,"预设：毒雾药水（全敌 5 中毒）",()=>EditPotion(-1,PotionExample.CreatePreset(original.PotionId,"venom_mist")));
                Button(presetBox,"预设：复苏圣水（任意时机回 15 血 +3 上限）",()=>EditPotion(-1,PotionExample.CreatePreset(original.PotionId,"vitality_elixir"))).Name="potion_preset_vitality";
            }
            var id=Text(editor,"药水 ID（首次保存后固定）",original.PotionId);id.Editable=index<0;
            var title=Text(editor,"名称",original.Title);
            var desc=Narrative(editor,"描述（请与效果保持一致）",original.Description);
            string[] rarities={"Common","Uncommon","Rare"};var rarity=Choice(editor,"稀有度",original.Rarity,rarities);
            string[] usages={"CombatOnly","AnyTime"};var usage=Choice(editor,"使用时机",original.Usage,usages);
            string[] targets={"Self","AnyEnemy","AllEnemies"};var target=Choice(editor,"目标类型（任意时机药水须选自身）",original.Target,targets);
            var potionArt=ContentAssetPickerUi.AddPickerSection(layer,editor,"自定义药水图标（可选 PNG）","potion",original.CustomArtAssetId,package.Assets);
            Label(editor,"自身：格挡/抽牌/能量/力量/敏捷/回血/加最大生命；单体敌人：单体伤害/虚弱/易伤/中毒；全体敌人：全敌伤害/虚弱/易伤/中毒；任意时机：回血/金币/加最大生命。");
            string[] potionActionKinds={"block","draw","energy","strength","dexterity","damage","weak","vulnerable","poison","damage_all","weak_all","vulnerable_all","poison_all","heal","gain_max_hp","gold"};
            var actions=Actions(editor,original.Effects,potionActionKinds);
            Form("药水",index<0,()=>{
                var candidate=Candidate();
                var potion=new PotionDefinition {
                    PotionId=index<0?id.Text:original.PotionId,
                    Title=title.Text,Description=desc.Text,
                    Rarity=rarities[rarity.Selected],Usage=usages[usage.Selected],Target=targets[target.Selected],
                    Effects=actions(),CustomArtAssetId=potionArt.AssetId
                };
                if(index<0)candidate.Potions.Add(potion);else candidate.Potions[index]=potion;
                ContentAssetPickerUi.ApplyToPackage(candidate,potionArt);
                return candidate;
            });
            if(index>=0)
            {
                Button(editor,"复制此药水为新药水",()=>{var copy=DeepCopy(original);copy.PotionId="potion_"+Guid.NewGuid().ToString("N")[..8];copy.Title=original.Title+"（副本）";EditPotion(-1,copy);}).Name="duplicate_potion";
                Button(editor,"删除此药水",()=>DeleteItem("药水",original.Title,p=>p.Potions.RemoveAt(index))).Name="delete_potion";
            }
        }
        void EditEvent(int index, bool randomExample = false, EventDefinition cloneOverride = null)
        {
            Clear(editor);
            var original=cloneOverride ?? (index<0
                ? (randomExample
                    ? EventExample.CreateRandom("event_"+Guid.NewGuid().ToString("N")[..8])
                    : EventExample.Create("event_"+Guid.NewGuid().ToString("N")[..8]))
                : package.Events[index]);
            var id=Text(editor,index<0?"事件 ID（保存后固定）":"事件 ID（已保存，不可修改）",original.EventId);
            id.Editable=index<0;
            var title=Text(editor,"名称",original.Title);
            var eventArt=ContentAssetPickerUi.AddPickerSection(layer,editor,"自定义事件插图（可选 PNG）","event",original.CustomArtAssetId,package.Assets);
            var flowBox=ContentUiLayout.Section(editor,"事件流总览（竖屏快速核对概率与跳转）");
            var flowSummary=new Label { Name="event_flow_summary", Text=EventExample.SummarizeFlow(original), AutowrapMode=TextServer.AutowrapMode.WordSmart };
            flowBox.AddChild(flowSummary);
            Label(editor,index<0?(randomExample?"已填入随机概率分支示例，可直接保存或逐项改写。":"已填入双路线示例，可直接保存或逐项改写。"):"编辑已保存事件；修改页面 ID 时，也要更新起始页和指向它的跳转。");
            var start=Text(editor,"起始页面 ID",original.InitialPageId);
            var acts=Enumerable.Range(1,3).Select(a=>Check(editor,"允许章节 "+a,original.Acts.Contains(a))).ToArray();
            var pages=new List<Func<EventPageDefinition>>();var pagesBox=new VBoxContainer();editor.AddChild(pagesBox);
            string[] eventActionKinds={"gold","pay_gold","heal","lose_hp","gain_max_hp","lose_max_hp","grant_card","grant_relic","grant_potion"};
            void Page(EventPageDefinition definition)
            {
                var row=ContentUiLayout.Section(pagesBox,"事件页面");
                var pageId=Text(row,"页面 ID",definition.PageId);var text=Narrative(row,"正文",definition.Text);var end=Check(row,"结束页（必须删除所有选项）",definition.IsEnd);
                var options=new List<Func<EventOptionDefinition>>();var optionsBox=new VBoxContainer();row.AddChild(optionsBox);
                void Option(EventOptionDefinition d)
                {
                    var opt=ContentUiLayout.Section(optionsBox,"事件选项");
                    var optionId=Text(opt,"选项 ID",d.OptionId);var caption=Text(opt,"选项标题",d.Title);var description=Narrative(opt,"选项说明",d.Description);
                    var gold=Number(opt,"所需金币（至少覆盖所有可能支付）",d.RequiredGold,0,9999);
                    var minHp=Number(opt,"最低生命要求（0 不限）",d.MinHp,0,999);
                    var maxHpPct=Number(opt,"生命百分比上限（0 不限，如 50 表示半血以下可用）",d.MaxHpPercent??0,0,100);
                    var reqRelic=Text(opt,"需持有本包遗物 ID（可选，留空不限）",d.RequiredRelicId ?? "");
                    var finish=Check(opt,"选后结束事件（无概率分支时有效）",d.EndEvent);var next=Text(opt,"下一页 ID（结束时留空）",d.NextPageId);
                    var actions=Actions(opt,d.Effects,eventActionKinds);
                    var outcomeReaders=new List<Func<EventOutcomeDefinition>>();
                    var outcomesSection=ContentUiLayout.Section(opt,"概率分支（可选；配置后按权重随机抽一条执行）");
                    var outcomesBox=new VBoxContainer();outcomesSection.AddChild(outcomesBox);
                    void Outcome(EventOutcomeDefinition oc)
                    {
                        var ocRow=ContentUiLayout.Section(outcomesBox,"概率分支");
                        var ocId=Text(ocRow,"分支 ID",oc.OutcomeId);
                        var ocLabel=Text(ocRow,"分支说明",oc.Label);
                        var ocWeight=Number(ocRow,"权重（1–1000）",oc.Weight,1,1000);
                        var ocEnd=Check(ocRow,"此分支结束事件",oc.EndEvent);
                        var ocNext=Text(ocRow,"此分支下一页 ID（结束时留空）",oc.NextPageId);
                        var ocActions=Actions(ocRow,oc.Effects,eventActionKinds);
                        Func<EventOutcomeDefinition> readOc=()=>new EventOutcomeDefinition {
                            OutcomeId=ocId.Text,Label=ocLabel.Text,Weight=(int)ocWeight.Value,
                            EndEvent=ocEnd.ButtonPressed,NextPageId=ocNext.Text,Effects=ocActions()
                        };
                        outcomeReaders.Add(readOc);
                        Button(ocRow,"删除概率分支",()=>{outcomeReaders.Remove(readOc);ocRow.GetParent().QueueFree();});
                    }
                    foreach(var oc in d.Outcomes ?? new List<EventOutcomeDefinition>())Outcome(oc);
                    Button(outcomesSection,"添加概率分支",()=>{if(outcomeReaders.Count<8)Outcome(new EventOutcomeDefinition { OutcomeId="outcome_"+Guid.NewGuid().ToString("N")[..5], Label="随机结果", Weight=50, EndEvent=true });});
                    Func<EventOptionDefinition> read=()=>new EventOptionDefinition {
                        OptionId=optionId.Text,Title=caption.Text,Description=description.Text,
                        RequiredGold=(int)gold.Value,MinHp=(int)minHp.Value,
                        MaxHpPercent=maxHpPct.Value==0?null:(int)maxHpPct.Value,
                        RequiredRelicId=string.IsNullOrWhiteSpace(reqRelic.Text)?null:reqRelic.Text.Trim(),
                        EndEvent=finish.ButtonPressed,NextPageId=next.Text,
                        Effects=actions(),Outcomes=outcomeReaders.Select(r=>r()).ToList()
                    };
                    options.Add(read);Button(opt,"删除选项",()=>{options.Remove(read);opt.GetParent().QueueFree();});
                }
                foreach(var option in definition.Options)Option(option);
                Button(row,"添加选项",()=>{if(options.Count<6)Option(new EventOptionDefinition { OptionId="option_"+Guid.NewGuid().ToString("N")[..6] });});
                Func<EventPageDefinition> read=()=>new EventPageDefinition { PageId=pageId.Text,Text=text.Text,IsEnd=end.ButtonPressed,Options=options.Select(o=>o()).ToList() };
                pages.Add(read);Button(row,"删除页面",()=>{pages.Remove(read);row.GetParent().QueueFree();});
            }
            foreach(var p in original.Pages)Page(p);
            Button(editor,"添加页面",()=>{if(pages.Count<32)Page(new EventPageDefinition { PageId="page_"+Guid.NewGuid().ToString("N")[..6] });});
            EventDefinition CaptureEvent()=>new EventDefinition { EventId=index<0?id.Text:original.EventId,Title=title.Text,InitialPageId=start.Text,Acts=Enumerable.Range(1,3).Where(a=>acts[a-1].ButtonPressed).ToList(),Pages=pages.Select(p=>p()).ToList(),CustomArtAssetId=eventArt.AssetId };
            Button(flowBox,"刷新事件流总览",()=>Guard(()=>{flowSummary.Text=EventExample.SummarizeFlow(CaptureEvent());}));
            Form("事件",index<0,()=>{
                var candidate=Candidate();var ev=CaptureEvent();
                if(index<0)candidate.Events.Add(ev);else candidate.Events[index]=ev;
                ContentAssetPickerUi.ApplyToPackage(candidate,eventArt);
                return candidate;
            });
            if(index>=0)
            {
                Button(editor,"复制此事件为新事件",()=>{var copy=DeepCopy(CaptureEvent());copy.EventId="event_"+Guid.NewGuid().ToString("N")[..8];copy.Title=copy.Title+"（副本）";EditEvent(-1,false,copy);}).Name="duplicate_event";
                Button(editor,"删除此事件",()=>DeleteItem("事件",original.Title,p=>p.Events.RemoveAt(index))).Name="delete_event";
            }
        }
        void ItemButton(VBoxContainer list,string kind,string title,string id,Action open)
        {
            var text=new System.Globalization.StringInfo(title);
            string displayTitle=text.LengthInTextElements<=18?title:text.SubstringByTextElements(0,8)+"…";
            string shortId=id.Length<=12?id:id[..4]+"…"+id[^5..];
            var row=Button(list,"编辑："+displayTitle+" ["+shortId+"]",open);
            row.Name="edit_"+kind+"_"+id;
            row.TooltipText=title+" ["+id+"]";
            // No legal title or ID may consume a whole phone viewport. The editor
            // itself always shows the full, unmodified identity and editable title.
            row.AutowrapMode=TextServer.AutowrapMode.Off;
            row.ClipText=true;
            row.TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis;
        }
        void Refresh()
        {
            summary.Text=$"已存：{package.Events.Count} 事件 · {package.Characters.Count} 角色 · {package.Relics.Count} 遗物 · {package.Potions.Count} 药水 · {package.Cards.Count} 卡牌 · {package.Assets.Count} 素材";
            Clear(characterList);Clear(relicList);Clear(potionList);Clear(eventList);Clear(cardList);
            Button(eventList,"新建随机事件（含概率分支）",()=>ChangeItem(()=>EditEvent(-1,true))).Name="new_random_event";
            Button(eventList,"新建双路线事件",()=>ChangeItem(()=>EditEvent(-1,false))).Name="new_event";
            for(int i=0;i<package.Events.Count;i++){int n=i;var e=package.Events[n];ItemButton(eventList,"event",e.Title,e.EventId,()=>ChangeItem(()=>EditEvent(n)));}
            Button(characterList,"新建角色（复用原版模板）",()=>ChangeItem(()=>EditCharacter(-1))).Name="new_character";
            for(int i=0;i<package.Characters.Count;i++){int n=i;var c=package.Characters[n];ItemButton(characterList,"character",c.Title,c.CharacterId,()=>ChangeItem(()=>EditCharacter(n)));}
            Button(relicList,"新建遗物",()=>ChangeItem(()=>EditRelic(-1))).Name="new_relic";
            for(int i=0;i<package.Relics.Count;i++){int n=i;var r=package.Relics[n];ItemButton(relicList,"relic",r.Title,r.RelicId,()=>ChangeItem(()=>EditRelic(n)));}
            Button(potionList,"新建药水",()=>ChangeItem(()=>EditPotion(-1))).Name="new_potion";
            for(int i=0;i<package.Potions.Count;i++){int n=i;var p=package.Potions[n];ItemButton(potionList,"potion",p.Title,p.PotionId,()=>ChangeItem(()=>EditPotion(n)));}
            Button(cardList,"新建卡牌",()=>Cards(-1));
            for(int i=0;i<package.Cards.Count;i++){int n=i;var c=package.Cards[n];ItemButton(cardList,"card",c.Title,c.CardId,()=>Cards(n));}
        }
        Button(root,"保存草稿（含当前表单）",()=>Guard(()=>Commit(false)));
        Button(root,"保存并导出独立 MOD ZIP（含当前表单）",()=>Guard(()=>Commit(true)));
        Button(root,"一键预检全包",()=>Guard(()=>{
            var c=Read(); c.Validate();
            int rndEvents=c.Events.Count(e=>e.Pages.Any(p=>p.Options.Any(o=>o.Outcomes!=null&&o.Outcomes.Count>0)));
            int cntRelics=c.Relics.Count(r=>r.Rules.Any(ru=>ru.TriggerEveryNTurns!=null));
            status.Text=$"预检通过：{c.Events.Count} 事件（{rndEvents} 含概率分支）· {c.Relics.Count} 遗物（{cntRelics} 含回合计数）· {c.Potions.Count} 药水 · {c.Characters.Count} 角色 · {c.Cards.Count} 卡牌 · {c.Assets.Count} 素材。";
        })).Name="validate_package_btn";
        Button(root,"导出草稿 JSON 备份",()=>Guard(()=>{
            var c=Read(); c.Validate();
            string dir=ProjectSettings.GlobalizePath("user://sts2-content-editor/backups");
            Directory.CreateDirectory(dir);
            string path=Path.Combine(dir,c.PackageId+".json");
            var opts=new JsonSerializerOptions { WriteIndented=true, Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            File.WriteAllText(path,JsonSerializer.Serialize(c,opts));
            status.Text="已导出 JSON 备份："+path;
        })).Name="export_json_backup_btn";
        Button(root,"返回我的内容包",()=>close());
        Refresh();
    }
}
