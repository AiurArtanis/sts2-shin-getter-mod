using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using ShinGetterMod.Models.Powers;
using ShinGetterMod.Nodes.Vfx;

namespace ShinGetterMod.Models.Cards;

/// <summary>
/// 盖塔飞斧 | 攻击 | 普通 | 1费 | 一号/过渡
/// 造成 7 伤害，下回合开始时额外打出 1 次
/// 一号机：获得 2 活力
/// </summary>
public sealed class SGC_GetterTomahawk : ShinGetterCardBase
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(7m, ValueProp.Move) };

    public SGC_GetterTomahawk()
        : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy)
    {
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target, "cardPlay.Target");
        await DamageCmd.Attack(base.DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target)
            .WithAttackerAnim("Attack", HasForm(Owner, ShinGetterForm.Getter1) ? 0.52f : 0f)
            .BeforeDamage(() => ShinGetterCombatVfx.PlayTomahawk(Owner.Creature, cardPlay.Target))
            .WithHitFx("vfx/vfx_flying_slash").Execute(choiceContext);

        if (!cardPlay.IsAutoPlay)
        {
            var tomahawkPower = await PowerCmd.Apply<SGP_Tomahawk>(
                choiceContext,
                Owner.Creature,
                1m,
                Owner.Creature,
                this);
            tomahawkPower?.QueueReplay(this);
        }

        if (HasForm(Owner, ShinGetterForm.Getter1))
            await PowerCmd.Apply<VigorPower>(choiceContext, Owner.Creature, 2m, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        base.DynamicVars.Damage.UpgradeValueBy(3m);
    }
}
