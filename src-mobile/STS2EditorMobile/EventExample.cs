#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace STS2EditorMobile.Content;

// Complete, self-contained examples; no game assets or package rewards required.
public static class EventExample
{
    public static EventDefinition Create(string eventId)
    {
        ContentPackage.RequireId(eventId);
        return new EventDefinition
        {
            EventId = eventId,
            Title = "雾里的驿站",
            InitialPageId = "start",
            Pages = new()
            {
                new()
                {
                    PageId = "start",
                    Text = "雾里有一间驿站。店主守着一锅热汤，门边的木匣上贴着一张纸：愿意帮忙搬货的人可以取走酬金。",
                    Options = new()
                    {
                        new()
                        {
                            OptionId = "buy_soup", Title = "买碗热汤",
                            Description = "支付 15 金币，恢复 8 点生命。",
                            RequiredGold = 15, EndEvent = false, NextPageId = "rest",
                            Effects = new()
                            {
                                new() { Kind = "pay_gold", Amount = 15 },
                                new() { Kind = "heal", Amount = 8 }
                            }
                        },
                        new()
                        {
                            OptionId = "help", Title = "帮忙搬货",
                            Description = "不花金币，获得 6 金币。",
                            EndEvent = false, NextPageId = "yard",
                            Effects = new() { new() { Kind = "gold", Amount = 6 } }
                        },
                        new() { OptionId = "leave", Title = "直接离开", Description = "什么也不做，继续赶路。" }
                    }
                },
                new()
                {
                    PageId = "rest", Text = "热汤下肚，寒气散了一些。店主指了指雾里逐渐看得见的路。",
                    Options = new() { new() { OptionId = "head_out", Title = "上路", EndEvent = false, NextPageId = "road" } }
                },
                new()
                {
                    PageId = "yard", Text = "你将最后一只木箱搬到门后。店主把几枚硬币塞进你手里。",
                    Options = new() { new() { OptionId = "head_out", Title = "告别店主", EndEvent = false, NextPageId = "road" } }
                },
                new() { PageId = "road", Text = "雾正一点点散开，你重新踏上山路。", IsEnd = true }
            }
        };
    }

    public static EventDefinition CreateRandom(string eventId)
    {
        ContentPackage.RequireId(eventId);
        return new EventDefinition
        {
            EventId = eventId,
            Title = "雾中神龛",
            InitialPageId = "start",
            Pages = new()
            {
                new()
                {
                    PageId = "start",
                    Text = "岔路尽头立着一座斑驳的石龛，龛前摆着两只铜碗：一只盛着雨水，一只刻满未知符文。",
                    Options = new()
                    {
                        new()
                        {
                            OptionId = "pray",
                            Title = "向神龛祈愿（70% 祝福 / 30% 反噬）",
                            Description = "支付 10 金币试探神龛的回应。",
                            RequiredGold = 10,
                            EndEvent = false,
                            NextPageId = "",
                            Effects = new() { new() { Kind = "pay_gold", Amount = 10 } },
                            Outcomes = new()
                            {
                                new()
                                {
                                    OutcomeId = "blessing",
                                    Label = "神龛赐福",
                                    Weight = 70,
                                    EndEvent = false,
                                    NextPageId = "blessed",
                                    Effects = new()
                                    {
                                        new() { Kind = "heal", Amount = 12 },
                                        new() { Kind = "gold", Amount = 25 }
                                    }
                                },
                                new()
                                {
                                    OutcomeId = "backfire",
                                    Label = "符文反噬",
                                    Weight = 30,
                                    EndEvent = false,
                                    NextPageId = "cursed",
                                    Effects = new() { new() { Kind = "lose_hp", Amount = 6 } }
                                }
                            }
                        },
                        new()
                        {
                            OptionId = "drink_rain",
                            Title = "饮下龛前雨水（半血以下可触发）",
                            Description = "仅生命 ≤ 50% 时可用，恢复 10 点生命。",
                            MaxHpPercent = 50,
                            EndEvent = false,
                            NextPageId = "blessed",
                            Effects = new() { new() { Kind = "heal", Amount = 10 } }
                        },
                        new()
                        {
                            OptionId = "leave",
                            Title = "绕路离开",
                            Description = "不冒风险，继续前行。",
                            EndEvent = true
                        }
                    }
                },
                new() { PageId = "blessed", Text = "温热的微光掠过掌心，石龛归于沉寂。", IsEnd = true },
                new() { PageId = "cursed", Text = "刺骨寒意顺着指尖袭来，你迅速抽身离去。", IsEnd = true }
            }
        };
    }

    public static string SummarizeFlow(EventDefinition ev)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"事件流总览（起始页：{ev.InitialPageId} · 共 {ev.Pages.Count} 页）");
        foreach (var page in ev.Pages)
        {
            string tag = page.IsEnd ? "[结束页]" : $"[{page.Options.Count} 选项]";
            sb.AppendLine($"• 页 {page.PageId} {tag}");
            foreach (var opt in page.Options)
            {
                var conds = new List<string>();
                if (opt.RequiredGold > 0) conds.Add($"金币≥{opt.RequiredGold}");
                if (opt.MinHp > 0) conds.Add($"生命≥{opt.MinHp}");
                if (opt.MaxHpPercent != null) conds.Add($"生命≤{opt.MaxHpPercent}%");
                if (!string.IsNullOrEmpty(opt.RequiredRelicId)) conds.Add($"遗物:{opt.RequiredRelicId}");
                string condText = conds.Count > 0 ? " [" + string.Join("，", conds) + "]" : "";
                if (opt.Outcomes != null && opt.Outcomes.Count > 0)
                {
                    int total = Math.Max(1, opt.Outcomes.Sum(o => Math.Max(0, o.Weight)));
                    sb.AppendLine($"   ↳ {opt.Title}{condText}（随机 {opt.Outcomes.Count} 分支）");
                    foreach (var oc in opt.Outcomes)
                    {
                        int pct = (int)Math.Round(oc.Weight * 100.0 / total);
                        string dest = oc.EndEvent ? "结束" : $"→ {oc.NextPageId}";
                        string label = string.IsNullOrWhiteSpace(oc.Label) ? oc.OutcomeId : oc.Label;
                        sb.AppendLine($"      · {pct}% {label} {dest}");
                    }
                }
                else
                {
                    string dest = opt.EndEvent ? "结束" : $"→ {opt.NextPageId}";
                    sb.AppendLine($"   ↳ {opt.Title}{condText} {dest}");
                }
            }
        }
        return sb.ToString().TrimEnd();
    }
}

public static class RelicExample
{
    public static readonly string[] PresetKeys =
    {
        "every_3_turns_energy",
        "combat_start_vuln_all",
        "turn_start_damage_all",
        "low_hp_shield"
    };

    public static RelicDefinition CreatePreset(string relicId, string preset)
    {
        ContentPackage.RequireId(relicId);
        return preset switch
        {
            "every_3_turns_energy" => new RelicDefinition
            {
                RelicId = relicId,
                Title = "节拍怀表",
                Description = "每 3 个回合开始时，获得 1 点能量。",
                Flavor = "指针从不为任何人停下。",
                Rarity = "Uncommon",
                AllowInShops = true,
                Rules = new()
                {
                    new()
                    {
                        Trigger = "turn_start",
                        TriggerEveryNTurns = 3,
                        Effects = new() { new() { Kind = "energy", Amount = 1 } }
                    }
                }
            },
            "combat_start_vuln_all" => new RelicDefinition
            {
                RelicId = relicId,
                Title = "裂纹弹珠",
                Description = "战斗开始时，给予所有敌人 1 层易伤。",
                Flavor = "滚进战场的瞬间便让人脚下打滑。",
                Rarity = "Common",
                AllowInShops = true,
                Rules = new()
                {
                    new()
                    {
                        Trigger = "combat_start",
                        Effects = new() { new() { Kind = "vulnerable_all", Amount = 1 } }
                    }
                }
            },
            "turn_start_damage_all" => new RelicDefinition
            {
                RelicId = relicId,
                Title = "余烬沙漏",
                Description = "你的回合开始时，对所有敌人造成 3 点伤害。",
                Flavor = "每一粒落下的灰烬都还发烫。",
                Rarity = "Uncommon",
                AllowInShops = true,
                Rules = new()
                {
                    new()
                    {
                        Trigger = "turn_start",
                        Effects = new() { new() { Kind = "damage_all", Amount = 3 } }
                    }
                }
            },
            "low_hp_shield" => new RelicDefinition
            {
                RelicId = relicId,
                Title = "背水护符",
                Description = "每场战斗一次：当你生命 ≤ 50% 时，回合开始获得 8 点格挡和 1 点力量。",
                Flavor = "越接近绝境，越发滚烫。",
                Rarity = "Rare",
                AllowInShops = true,
                Rules = new()
                {
                    new()
                    {
                        Trigger = "turn_start",
                        HealthPercentAtMost = 50,
                        OncePerCombat = true,
                        Effects = new()
                        {
                            new() { Kind = "block", Amount = 8 },
                            new() { Kind = "strength", Amount = 1 }
                        }
                    }
                }
            },
            _ => throw new ArgumentException("Unknown relic preset: " + preset)
        };
    }
}

public static class PotionExample
{
    public static readonly string[] PresetKeys =
    {
        "strength_brew",
        "fire_flask",
        "venom_mist",
        "vitality_elixir"
    };

    public static PotionDefinition CreatePreset(string potionId, string preset)
    {
        ContentPackage.RequireId(potionId);
        return preset switch
        {
            "strength_brew" => new PotionDefinition
            {
                PotionId = potionId,
                Title = "战吼合剂",
                Description = "获得 2 点力量。",
                Rarity = "Common",
                Usage = "CombatOnly",
                Target = "Self",
                Effects = new() { new() { Kind = "strength", Amount = 2 } }
            },
            "fire_flask" => new PotionDefinition
            {
                PotionId = potionId,
                Title = "烈焰烧瓶",
                Description = "对一名敌人造成 20 点伤害。",
                Rarity = "Common",
                Usage = "CombatOnly",
                Target = "AnyEnemy",
                Effects = new() { new() { Kind = "damage", Amount = 20 } }
            },
            "venom_mist" => new PotionDefinition
            {
                PotionId = potionId,
                Title = "毒雾药水",
                Description = "给予所有敌人 5 层中毒。",
                Rarity = "Uncommon",
                Usage = "CombatOnly",
                Target = "AllEnemies",
                Effects = new() { new() { Kind = "poison_all", Amount = 5 } }
            },
            "vitality_elixir" => new PotionDefinition
            {
                PotionId = potionId,
                Title = "复苏圣水",
                Description = "任意时机可用：恢复 15 点生命，并获得 3 点最大生命。",
                Rarity = "Rare",
                Usage = "AnyTime",
                Target = "Self",
                Effects = new()
                {
                    new() { Kind = "heal", Amount = 15 },
                    new() { Kind = "gain_max_hp", Amount = 3 }
                }
            },
            _ => throw new ArgumentException("Unknown potion preset: " + preset)
        };
    }
}
