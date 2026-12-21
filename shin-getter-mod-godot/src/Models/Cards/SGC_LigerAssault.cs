using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using ShinGetterMod.Models.Powers;

namespace ShinGetterMod.Models.Cards;

/// <summary>
/// 狮虎突击 | 攻击 | 稀有 | X费 | 二号/攻防一体
/// 随机造成 10 伤害 X 次，每次斩杀获得 2 气力
/// 二号机：获得 1 分身和 1 缓冲
/// </summary>
public sealed class SGC_LigerAssault : ShinGetterCardBase
{
    protected override bool HasEnergyCostX => true;
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        WithContextualHoverTips(new[] { HoverTipFactory.Static(StaticHoverTip.Fatal) });
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(10m, ValueProp.Move),
        new PowerVar<SGP_Ki>(2m),
        new PowerVar<SGP_Shade>(1m),
        new PowerVar<BufferPower>(1m),
    };

    public SGC_LigerAssault()
        : base(-1, CardType.Attack, CardRarity.Rare, TargetType.RandomEnemy)
    {
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int x = ResolveEnergyXValue() + (IsUpgraded ? 1 : 0);
        if (HasForm(Owner, ShinGetterForm.Getter2))
        {
            await PowerCmd.Apply<SGP_Shade>(choiceContext, Owner.Creature, DynamicVars["SGP_Shade"].BaseValue, Owner.Creature, this);
            await PowerCmd.Apply<BufferPower>(choiceContext, Owner.Creature, DynamicVars["BufferPower"].BaseValue, Owner.Creature, this);
        }
        if (x <= 0)
            return;

        // Each BeforeDamage call precedes one Results group. Earlier hits can spawn enemies
        // or change Fatal eligibility, and death can remove powers before Execute returns.
        var eligibleByHit = new List<HashSet<Creature>>();
        var attack = await DamageCmd.Attack(DynamicVars.Damage.BaseValue).WithHitCount(x).FromCard(this, cardPlay)
            .TargetingRandomOpponents(CombatState)
            .AfterAttackerAnim(AccelerateFollowupAnimations(x))
            .BeforeDamage(() =>
            {
                eligibleByHit.Add(CombatState.GetOpponentsOf(Owner.Creature)
                    .Where(enemy => enemy.IsAlive && enemy.Powers.All(power => power.ShouldOwnerDeathTriggerFatal()))
                    .ToHashSet());
                return Task.CompletedTask;
            })
            .WithHitFx("vfx/vfx_scratch").Execute(choiceContext);
        int kills = 0;
        foreach (var (hit, eligible) in attack.Results.Zip(eligibleByHit))
            kills += hit.Count(result => result.WasTargetKilled && eligible.Remove(result.Receiver));
        if (kills > 0)
            await PowerCmd.Apply<SGP_Ki>(choiceContext, Owner.Creature, kills * DynamicVars["SGP_Ki"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
    }
}
