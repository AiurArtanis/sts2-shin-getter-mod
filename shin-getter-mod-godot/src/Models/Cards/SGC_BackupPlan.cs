using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.ValueProps;
using ShinGetterMod.Models.Powers;

namespace ShinGetterMod.Models.Cards;

/// <summary>
/// 备用方案 | 盖塔 Arc 事件技能牌。按消耗的手牌类型抽牌，随后结算形态加成。
/// </summary>
public sealed class SGC_BackupPlan : ShinGetterEventCardBase
{
    public override bool GainsBlock => true;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(5m, ValueProp.Move),
        new PowerVar<SGP_Ki>(1m),
        new EnergyVar(1),
        new PowerVar<SGP_Indomitable>(1m),
    };

    public SGC_BackupPlan()
        : base(2, CardType.Skill, TargetType.Self)
    {
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);

        var hand = PileType.Hand.GetPile(Owner).Cards.Where(card => card != this).ToList();
        if (hand.Count > 0)
        {
            var selected = (await CardSelectCmd.FromHand(choiceContext, Owner,
                new CardSelectorPrefs(SelectionScreenPrompt, 0, hand.Count),
                card => card != this, this)).ToList();
            int distinctTypes = selected.Select(card => card.Type).Distinct().Count();
            foreach (var card in selected)
                await CardCmd.Exhaust(choiceContext, card);
            if (distinctTypes > 0)
                await CardPileCmd.Draw(choiceContext, distinctTypes, Owner);
        }

        if (HasForm(Owner, ShinGetterForm.Getter1))
            await PowerCmd.Apply<SGP_Ki>(choiceContext, Owner.Creature, DynamicVars["SGP_Ki"].BaseValue, Owner.Creature, this);
        if (HasForm(Owner, ShinGetterForm.Getter2))
            await PlayerCmd.GainEnergy(DynamicVars.Energy.BaseValue, Owner);
        if (HasForm(Owner, ShinGetterForm.Getter3))
            await PowerCmd.Apply<SGP_Indomitable>(choiceContext, Owner.Creature, DynamicVars["SGP_Indomitable"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        EnergyCost.UpgradeBy(-1);
    }
}
