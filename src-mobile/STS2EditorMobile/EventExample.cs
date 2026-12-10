namespace STS2EditorMobile.Content;

// A complete, self-contained example; no game assets or package rewards required.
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
}
