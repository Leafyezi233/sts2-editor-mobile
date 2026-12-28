using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using STS2EditorMobile.Content;

namespace STS2EditorMobile;

// Separate drafts from legacy numerical patches; never installs or hot-loads exported code.
internal static class ContentEditorUi
{
    private static readonly string[] EffectKeys = { "damage", "block", "draw", "energy", "strength", "weak", "vulnerable" };
    private static readonly string[] EffectLabels = { "伤害", "格挡", "抽牌", "能量", "自身力量", "敌人虚弱", "敌人易伤" };

    private static readonly string[] TargetKeys = { "auto", "single_enemy", "all_enemies", "self" };
    private static readonly string[] TargetLabels = { "自动目标", "单体敌人", "全体敌人", "自身" };

    private static readonly string[] ConditionKeys = { "always", "hp_percent_at_most", "has_block", "hand_count_at_least", "is_upgraded" };
    private static readonly string[] ConditionLabels = { "无条件", "生命百分比上限（≤%）", "当前格挡不低于", "手牌数不少于", "仅升级后触发" };

    internal static void Open(Node parent, ContentDraftSession session, int initialIndex, string workingName, Action<bool> closed)
    {
        var layer = ContentAuthoringUi.Screen(parent, 145);
        var status = ContentAuthoringUi.Notice();
        Action close = () => { };
        var box = ContentUiLayout.CreateBody(layer, "卡牌编辑", () => close(), status);

        void Label(string text) => box.AddChild(new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart });
        LineEdit Text(string caption, string value)
        {
            Label(caption);
            var field = new LineEdit { Text = value, CustomMinimumSize = ContentUiLayout.FieldSize };
            box.AddChild(field);
            return field;
        }
        Button Button(string text, Action action)
        {
            var b = ContentUiLayout.ActionButton(text, action);
            box.AddChild(b);
            return b;
        }
        OptionButton Choice(string label, string[] values)
        {
            Label(label);
            var choice = new OptionButton { FitToLongestItem = false, ClipText = true, CustomMinimumSize = ContentUiLayout.FieldSize };
            foreach (var value in values) choice.AddItem(value);
            box.AddChild(choice);
            return choice;
        }

        var package = session.Snapshot();
        package.Name = workingName;
        int selected = initialIndex;
        bool wrote = false;

        Label("自建卡牌 · 所属作品：" + package.Name + " [" + package.PackageId + "]。普通补丁不在这个编辑器里。");
        VBoxContainer presetSection = null;
        if (selected < 0)
        {
            presetSection = ContentUiLayout.Section(box, "快捷卡牌预设（一键套用后可自由微调）");
        }
        var cardId = Text("卡 ID（首次保存后固定）", "card_" + Guid.NewGuid().ToString("N")[..8]);
        cardId.Editable = selected < 0;
        var title = Text("卡名", "新卡");
        var cost = new SpinBox { MinValue = 0, MaxValue = 9, Step = 1, Value = 1, CustomMinimumSize = ContentUiLayout.FieldSize };
        Label("费用");
        ContentUiLayout.AddNumber(box, cost);

        var pools = new[] { "IroncladCardPool", "SilentCardPool", "RegentCardPool", "NecrobinderCardPool", "DefectCardPool", "ColorlessCardPool" };
        var pool = Choice("所属角色（决定奖励卡池，初始卡组另设）", new[] { "铁甲战士", "静默猎手", "储君", "死灵契约师", "故障机器人", "无色卡" });
        pool.Name = "card_owner";
        var ownerDetails = new Label { Name = "card_owner_details", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(ownerDetails);

        void ShowOwner()
        {
            int index = pool.Selected - pools.Length;
            ownerDetails.Visible = index >= 0 && index < package.Characters.Count;
            if (ownerDetails.Visible)
            {
                var c = package.Characters[index];
                ownerDetails.Text = "自建角色：" + c.Title + " [" + c.CharacterId + "]";
            }
        }
        pool.ItemSelected += _ => ShowOwner();

        void RefreshOwners()
        {
            pool.Clear();
            foreach (var name in new[] { "铁甲战士", "静默猎手", "储君", "死灵契约师", "故障机器人", "无色卡" }) pool.AddItem(name);
            for (int i = 0; i < package.Characters.Count; i++)
            {
                var c = package.Characters[i];
                var text = new System.Globalization.StringInfo(c.Title);
                // The popup measures every option. Keep rows compact even if resized;
                // ordinal disambiguates identical prefixes; full ID and name appear below.
                string shortTitle = text.LengthInTextElements <= 4 ? c.Title : text.SubstringByTextElements(0, 4) + "…";
                pool.AddItem((i + 1) + ". " + shortTitle);
                pool.SetItemTooltip(pools.Length + i, c.Title + " [" + c.CharacterId + "]");
            }
            ShowOwner();
        }

        var types = new[] { "Auto", "Attack", "Skill" };
        var rarities = new[] { "Common", "Uncommon", "Rare" };
        var type = Choice("卡牌类型", new[] { "自动判断", "攻击", "技能" });
        var rarity = Choice("稀有度", new[] { "普通", "罕见", "稀有" });

        Label("升级费用（-1 表示保持原费用）");
        var upgradeCost = new SpinBox { MinValue = -1, MaxValue = 9, Step = 1, Value = -1, CustomMinimumSize = ContentUiLayout.FieldSize };
        ContentUiLayout.AddNumber(box, upgradeCost);

        var keywords = new Dictionary<string, CheckButton>();
        foreach (var item in new[] { ("Exhaust", "消耗"), ("Ethereal", "虚无"), ("Innate", "固有"), ("Retain", "保留") })
        {
            var check = new CheckButton { Text = item.Item2, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = ContentUiLayout.FieldSize };
            box.AddChild(check);
            keywords.Add(item.Item1, check);
        }

        // ---- Mobile local PNG custom card art picker (PR-3) ----
        var cardArt = ContentAssetPickerUi.AddPickerSection(layer, box, "自定义卡图（可选 PNG）", "card", null, package.Assets);

        // ---- Mobile ordered building-block action list (PR-2) ----
        Label("效果按卡片顺序执行。单张效果可设置目标（含全体敌人）与触发条件；支持触屏上移/下移排序。");
        var effectsContainer = new VBoxContainer { Name = "card_effects_list" };
        box.AddChild(effectsContainer);
        var effectModels = new List<EffectDefinition>();

        // ---- Mobile live dynamic description preview + optional custom template (PR-1) ----
        var previewBox = ContentUiLayout.Section(box, "卡面描述实时预览（动态数值）");
        var previewLabel = new Label { Name = "card_description_preview", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        previewBox.AddChild(previewLabel);
        var templateLabel = new Label { Text = "自定义描述模板（留空则自动生成；支持 {eff_0:diff()}）", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        previewBox.AddChild(templateLabel);
        var descriptionTemplate = ContentUiLayout.Narrative(previewBox, "");
        descriptionTemplate.Name = "card_description_template";

        void RefreshPreview()
        {
            try
            {
                if (effectModels.Count == 0)
                {
                    previewLabel.Text = "请至少保留 1 条卡牌效果。";
                    return;
                }
                var probe = new CardDefinition
                {
                    Effects = effectModels,
                    DescriptionTemplate = string.IsNullOrWhiteSpace(descriptionTemplate.Text) ? null : descriptionTemplate.Text
                };
                string baseText = CardDescriptionHelper.RenderStaticPreview(probe, false);
                string upgText = CardDescriptionHelper.RenderStaticPreview(probe, true);
                previewLabel.Text = "基础：\n" + baseText + "\n\n升级后：\n" + upgText;
            }
            catch (Exception ex)
            {
                previewLabel.Text = "模板预览错误：" + ex.Message;
            }
        }

        descriptionTemplate.TextChanged += RefreshPreview;
        var templateRow = new HBoxContainer();
        previewBox.AddChild(templateRow);
        templateRow.AddChild(ContentUiLayout.CompactButton("填入自动模板", () =>
        {
            if (effectModels.Count == 0) return;
            var probe = new CardDefinition { Effects = effectModels };
            descriptionTemplate.Text = CardDescriptionHelper.BuildDefaultTemplate(probe);
            RefreshPreview();
        }));
        templateRow.AddChild(ContentUiLayout.CompactButton("恢复自动生成", () =>
        {
            descriptionTemplate.Text = "";
            RefreshPreview();
        }));

        static string SummarizeEffect(int index, EffectDefinition e)
        {
            int k = Math.Max(0, Array.IndexOf(EffectKeys, e.Kind));
            int t = Math.Max(0, Array.IndexOf(TargetKeys, e.Target ?? "auto"));
            string cond = e.Condition == null || e.Condition.Kind == "always"
                ? ""
                : " · " + e.Condition.Kind switch
                {
                    "hp_percent_at_most" => $"生命≤{e.Condition.Value}%",
                    "has_block" => $"格挡≥{e.Condition.Value}",
                    "hand_count_at_least" => $"手牌≥{e.Condition.Value}",
                    "is_upgraded" => "仅升级后",
                    _ => e.Condition.Kind
                };
            string targetTag = t == 0 ? "" : " · " + TargetLabels[t];
            return $"#{index + 1} {EffectLabels[k]} {e.Amount}→{e.UpgradedAmount}{targetTag}{cond}";
        }

        void RebuildEffects()
        {
            foreach (var child in effectsContainer.GetChildren())
            {
                effectsContainer.RemoveChild(child);
                child.QueueFree();
            }
            for (int i = 0; i < effectModels.Count; i++)
            {
                int idx = i;
                var model = effectModels[idx];
                var row = ContentUiLayout.Section(effectsContainer, SummarizeEffect(idx, model));
                var headerLabel = (Label)row.GetChild(0);

                void UpdateSummary()
                {
                    headerLabel.Text = SummarizeEffect(idx, model);
                    RefreshPreview();
                }

                var kind = new OptionButton { FitToLongestItem = false, ClipText = true, CustomMinimumSize = ContentUiLayout.FieldSize };
                foreach (var name in EffectLabels) kind.AddItem(name);
                kind.Select(Math.Max(0, Array.IndexOf(EffectKeys, model.Kind)));
                kind.ItemSelected += sel => { model.Kind = EffectKeys[(int)sel]; UpdateSummary(); };
                row.AddChild(kind);

                row.AddChild(new Label { Text = "基础数值（变量 " + CardDescriptionHelper.VarName(idx) + "）", AutowrapMode = TextServer.AutowrapMode.WordSmart });
                var amount = new SpinBox { MinValue = 0, MaxValue = 999, Step = 1, Value = model.Amount, CustomMinimumSize = ContentUiLayout.FieldSize };
                amount.ValueChanged += v => { model.Amount = (int)v; UpdateSummary(); };
                ContentUiLayout.AddNumber(row, amount);

                row.AddChild(new Label { Text = "升级后数值", AutowrapMode = TextServer.AutowrapMode.WordSmart });
                var upgraded = new SpinBox { MinValue = 0, MaxValue = 999, Step = 1, Value = model.UpgradedAmount, CustomMinimumSize = ContentUiLayout.FieldSize };
                upgraded.ValueChanged += v => { model.UpgradedAmount = (int)v; UpdateSummary(); };
                ContentUiLayout.AddNumber(row, upgraded);

                row.AddChild(new Label { Text = "生效目标", AutowrapMode = TextServer.AutowrapMode.WordSmart });
                var target = new OptionButton { FitToLongestItem = false, ClipText = true, CustomMinimumSize = ContentUiLayout.FieldSize };
                foreach (var name in TargetLabels) target.AddItem(name);
                target.Select(Math.Max(0, Array.IndexOf(TargetKeys, model.Target ?? "auto")));
                target.ItemSelected += sel => { model.Target = TargetKeys[(int)sel]; UpdateSummary(); };
                row.AddChild(target);

                row.AddChild(new Label { Text = "触发条件", AutowrapMode = TextServer.AutowrapMode.WordSmart });
                var condSelect = new OptionButton { FitToLongestItem = false, ClipText = true, CustomMinimumSize = ContentUiLayout.FieldSize };
                foreach (var name in ConditionLabels) condSelect.AddItem(name);
                string currentCondKind = model.Condition?.Kind ?? "always";
                condSelect.Select(Math.Max(0, Array.IndexOf(ConditionKeys, currentCondKind)));
                row.AddChild(condSelect);

                var condValueBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                row.AddChild(condValueBox);
                var condValueLabel = new Label { Text = "条件阈值", AutowrapMode = TextServer.AutowrapMode.WordSmart };
                condValueBox.AddChild(condValueLabel);
                var condValue = new SpinBox { MinValue = 1, MaxValue = 999, Step = 1, Value = Math.Max(1, model.Condition?.Value ?? 1), CustomMinimumSize = ContentUiLayout.FieldSize };
                ContentUiLayout.AddNumber(condValueBox, condValue);

                void SyncConditionVisibility(string ck)
                {
                    bool needsValue = ck is "hp_percent_at_most" or "has_block" or "hand_count_at_least";
                    condValueBox.Visible = needsValue;
                    if (!needsValue) return;
                    condValue.MinValue = 1;
                    condValue.MaxValue = ck switch
                    {
                        "hp_percent_at_most" => 100,
                        "hand_count_at_least" => 10,
                        _ => 999
                    };
                    if (condValue.Value > condValue.MaxValue) condValue.Value = condValue.MaxValue;
                }
                SyncConditionVisibility(currentCondKind);

                condSelect.ItemSelected += sel =>
                {
                    string ck = ConditionKeys[(int)sel];
                    SyncConditionVisibility(ck);
                    model.Condition = ck == "always"
                        ? null
                        : new EffectCondition
                        {
                            Kind = ck,
                            Value = ck == "is_upgraded" ? 0 : (int)condValue.Value
                        };
                    UpdateSummary();
                };
                condValue.ValueChanged += v =>
                {
                    if (model.Condition != null && model.Condition.Kind is not ("always" or "is_upgraded"))
                    {
                        model.Condition.Value = (int)v;
                        UpdateSummary();
                    }
                };

                var controls = new HBoxContainer();
                row.AddChild(controls);
                var up = ContentUiLayout.CompactButton("上移", () =>
                {
                    if (idx <= 0) return;
                    (effectModels[idx - 1], effectModels[idx]) = (effectModels[idx], effectModels[idx - 1]);
                    RebuildEffects();
                });
                up.Disabled = idx == 0;
                controls.AddChild(up);

                var down = ContentUiLayout.CompactButton("下移", () =>
                {
                    if (idx >= effectModels.Count - 1) return;
                    (effectModels[idx + 1], effectModels[idx]) = (effectModels[idx], effectModels[idx + 1]);
                    RebuildEffects();
                });
                down.Disabled = idx == effectModels.Count - 1;
                controls.AddChild(down);

                var remove = ContentUiLayout.CompactButton("删除此效果", () =>
                {
                    effectModels.RemoveAt(idx);
                    RebuildEffects();
                });
                controls.AddChild(remove);
            }
            RefreshPreview();
        }

        effectModels.Add(new EffectDefinition());
        RebuildEffects();

        void Guard(Action a) { try { a(); } catch (Exception e) { status.Text = "失败：" + e.Message; } }

        ContentPackage Capture()
        {
            var c = ContentAgent.Clone(package);
            c.SchemaVersion = ContentPackage.CurrentSchemaVersion;
            var card = new CardDefinition
            {
                CardId = selected < 0 ? cardId.Text : package.Cards[selected].CardId,
                Title = title.Text,
                Cost = (int)cost.Value,
                UpgradedCost = upgradeCost.Value < 0 ? null : (int)upgradeCost.Value,
                Pool = pool.Selected < 6 ? pools[pool.Selected] : "ColorlessCardPool",
                CharacterId = pool.Selected >= 6 ? package.Characters[pool.Selected - 6].CharacterId : null,
                Type = types[type.Selected],
                Rarity = rarities[rarity.Selected],
                Keywords = keywords.Where(k => k.Value.ButtonPressed).Select(k => k.Key).ToList(),
                Effects = effectModels.Select(e => new EffectDefinition
                {
                    Kind = e.Kind,
                    Amount = e.Amount,
                    UpgradedAmount = e.UpgradedAmount,
                    Target = e.Target ?? "auto",
                    Condition = e.Condition == null || e.Condition.Kind == "always"
                        ? null
                        : new EffectCondition { Kind = e.Condition.Kind, Value = e.Condition.Value }
                }).ToList(),
                DescriptionTemplate = string.IsNullOrWhiteSpace(descriptionTemplate.Text) ? null : descriptionTemplate.Text.Trim(),
                CustomArtAssetId = cardArt.AssetId
            };
            if (selected < 0) c.Cards.Add(card); else c.Cards[selected] = card;
            ContentAssetPickerUi.ApplyToPackage(c, cardArt);
            return c;
        }

        void Show(int index)
        {
            selected = index;
            cardId.Editable = false;
            var c = package.Cards[index];
            cardId.Text = c.CardId;
            title.Text = c.Title;
            cost.Value = c.Cost;
            RefreshOwners();
            pool.Select(c.CharacterId != null ? 6 + package.Characters.FindIndex(x => x.CharacterId == c.CharacterId) : Array.IndexOf(pools, c.Pool));
            ShowOwner();
            upgradeCost.Value = c.UpgradedCost ?? -1;
            type.Select(Array.IndexOf(types, c.Type));
            rarity.Select(Array.IndexOf(rarities, c.Rarity));
            foreach (var item in keywords) item.Value.ButtonPressed = c.Keywords.Contains(item.Key);
            descriptionTemplate.Text = c.DescriptionTemplate ?? "";
            cardArt.Set(c.CustomArtAssetId, package.Assets);
            effectModels.Clear();
            foreach (var e in c.Effects)
            {
                effectModels.Add(new EffectDefinition
                {
                    Kind = e.Kind,
                    Amount = e.Amount,
                    UpgradedAmount = e.UpgradedAmount,
                    Target = e.Target ?? "auto",
                    Condition = e.Condition == null ? null : new EffectCondition { Kind = e.Condition.Kind, Value = e.Condition.Value }
                });
            }
            RebuildEffects();
        }

        if (selected >= 0) Show(selected); else RefreshOwners();
        void ApplyPreset(string presetTitle, int baseCost, int? upgCost, string cardType, string cardRarity, List<EffectDefinition> effects)
        {
            title.Text = presetTitle;
            cost.Value = baseCost;
            upgradeCost.Value = upgCost ?? -1;
            type.Select(Math.Max(0, Array.IndexOf(types, cardType)));
            rarity.Select(Math.Max(0, Array.IndexOf(rarities, cardRarity)));
            descriptionTemplate.Text = "";
            effectModels.Clear();
            effectModels.AddRange(effects);
            RebuildEffects();
        }
        if (presetSection != null)
        {
            var b1 = ContentUiLayout.ActionButton("预设：群攻 + 全体易伤（2费）", () => ApplyPreset("震荡横扫", 2, 2, "Attack", "Uncommon", new() {
                new() { Kind = "damage", Amount = 10, UpgradedAmount = 14, Target = "all_enemies" },
                new() { Kind = "vulnerable", Amount = 2, UpgradedAmount = 3, Target = "all_enemies" }
            }));
            b1.Name = "card_preset_aoe_vuln";
            presetSection.AddChild(b1);

            var b2 = ContentUiLayout.ActionButton("预设：格挡 + 抽牌（1费）", () => ApplyPreset("稳健步伐", 1, 1, "Skill", "Common", new() {
                new() { Kind = "block", Amount = 8, UpgradedAmount = 11, Target = "self" },
                new() { Kind = "draw", Amount = 1, UpgradedAmount = 2, Target = "self" }
            }));
            b2.Name = "card_preset_block_draw";
            presetSection.AddChild(b2);

            var b3 = ContentUiLayout.ActionButton("预设：残血爆发（1费，半血加伤）", () => ApplyPreset("背水一击", 1, 1, "Attack", "Rare", new() {
                new() { Kind = "damage", Amount = 8, UpgradedAmount = 12, Target = "single_enemy" },
                new() { Kind = "damage", Amount = 10, UpgradedAmount = 14, Target = "single_enemy", Condition = new EffectCondition { Kind = "hp_percent_at_most", Value = 50 } }
            }));
            b3.Name = "card_preset_low_hp";
            presetSection.AddChild(b3);
        }
        var initialForm = ContentAgent.Fingerprint(Capture());
        bool Dirty()
        {
            try { return ContentAgent.Fingerprint(Capture()) != initialForm; }
            catch { return true; }
        }
        close = () =>
        {
            void Leave() { ContentUiLayout.HideSoftKeyboard(); layer.QueueFree(); closed(wrote); }
            if (Dirty()) ContentAuthoringUi.Confirm(layer, "卡牌表单有未保存修改。已保存的作品不会删除。", "舍弃未保存修改并返回", Leave);
            else Leave();
        };

        void Save(bool export)
        {
            ContentUiLayout.HideSoftKeyboard();
            var candidate = Capture();
            string result;
            try
            {
                if (export) result = ContentAuthoringUi.ExportNotice(session.SaveAndExport(candidate, ContentAuthoringUi.BuildZip));
                else { session.Save(candidate); result = "卡牌已经保存到作品草稿。"; }
            }
            catch (DraftSavedExportException ex) { result = ex.Message + " 可直接重试导出，无需重新添加此卡。"; }
            package = session.Snapshot();
            wrote = true;
            Show(package.Cards.FindIndex(c => c.CardId == cardId.Text));
            initialForm = ContentAgent.Fingerprint(Capture());
            status.Text = result;
        }

        Button("添加效果", () => { if (effectModels.Count < 32) { effectModels.Add(new EffectDefinition()); RebuildEffects(); } });
        Button("保存当前卡到草稿", () => Guard(() => Save(false)));
        Button("保存并导出独立 MOD ZIP", () => Guard(() => Save(true)));
        Button("AI 内容助手（只提案，不自动保存）", () => Guard(() =>
        {
            var current = Capture();
            current.Validate();
            string id = selected < 0 ? cardId.Text : package.Cards[selected].CardId;
            ContentAgentUi.Open(layer, () => Capture(), updated =>
            {
                var next = updated.Cards.FindIndex(c => c.CardId == id);
                if (next < 0) throw new InvalidOperationException("提案不能移除正在编辑的卡牌。");
                package = updated;
                Show(next);
                status.Text = "提案已应用于当前表单；请检查后保存。";
            });
        }));
        if (selected >= 0)
        {
            var dupBtn = Button("复制此卡牌为新卡", () => Guard(() =>
            {
                selected = -1;
                cardId.Editable = true;
                cardId.Text = "card_" + Guid.NewGuid().ToString("N")[..8];
                title.Text = title.Text + "（副本）";
                status.Text = "已生成卡牌副本，修改后点击保存即可新增。";
            }));
            dupBtn.Name = "duplicate_card";
            var delBtn = Button("删除此卡牌", () =>
            {
                string targetTitle = title.Text;
                ContentAuthoringUi.Confirm(layer, $"确认删除卡牌「{targetTitle}」？若角色初始卡组或事件奖励仍引用它，将自动拦截。", "确认删除", () => Guard(() =>
                {
                    var candidate = ContentAgent.Clone(package);
                    candidate.SchemaVersion = ContentPackage.CurrentSchemaVersion;
                    candidate.Cards.RemoveAt(selected);
                    candidate.Validate();
                    session.Save(candidate);
                    wrote = true;
                    ContentUiLayout.HideSoftKeyboard();
                    layer.QueueFree();
                    closed(true);
                }));
            });
            delBtn.Name = "delete_card";
        }
        Button("返回内容包", () => close());
    }
}
