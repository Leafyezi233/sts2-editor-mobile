using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace STS2EditorMobile;

// B0 生死验证（已通过）：自包含、不依赖 BaseLib。
// 卡池归属由 B0.AssignPool + B0PoolPatches 处理；描述由 B0.EnsureLocalization 注入本地化表。
public sealed class TestCard : CardModel
{
    public TestCard() : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy, false) { }

    public override string Title => "测试卡";

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var target = play.Target;
        if (target == null) { ModEntry.Say("B0 TestCard played with no target"); return; }
        ModEntry.Say("B0 TestCard playing on " + target.Name);
        await CreatureCmd.Damage(ctx, target, 12m, DamageProps.card, this, play);
        ModEntry.Say("B0 TestCard damage dealt");
    }
}
