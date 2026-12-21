using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using ShinGetterMod.Models.Powers;

namespace ShinGetterMod.Models.Cards;

/// <summary>
/// 不进化体 | 铁盖塔事件能力牌。先获得进化，再封印敌我全体。
/// </summary>
public sealed class SGC_AntiEvolution : ShinGetterEventCardBase
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Ethereal };

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<SGP_Evolution>(1m),
        new PowerVar<SGP_Seal>(1m),
    };

    public SGC_AntiEvolution()
        : base(1, CardType.Power, TargetType.Self)
    {
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<SGP_Evolution>(choiceContext, Owner.Creature, DynamicVars["SGP_Evolution"].BaseValue, Owner.Creature, this);
        foreach (var creature in CombatState.Creatures.Where(creature => creature.IsAlive).ToArray())
            await PowerCmd.Apply<SGP_Seal>(choiceContext, creature, DynamicVars["SGP_Seal"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["SGP_Evolution"].UpgradeValueBy(1m);
        DynamicVars["SGP_Seal"].UpgradeValueBy(1m);
    }
}
