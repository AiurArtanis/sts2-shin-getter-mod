#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using ShinGetterMod.Nodes.Combat;

namespace ShinGetterMod.Models.Powers;

public sealed class SGP_DivineGetter : PowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;
    protected override IEnumerable<DynamicVar> CanonicalVars => System.Array.Empty<DynamicVar>();

    internal static bool CountsAsOne(Creature creature) =>
        creature.HasPower<SGP_ShinGetterOne>() || creature.HasPower<SGP_DivineGetter>();

    private sealed class Data
    {
        internal readonly HashSet<CardModel> Playing = new(ReferenceEqualityComparer.Instance);
        internal int InfinitePlays;
    }

    protected override object InitInternalData() => new Data();

    public override Task AfterApplied(Creature? applier, CardModel? cardSource) =>
        NShinGetterStaticVisuals.PlayDivineForm(Owner);

    public override Task AfterRemoved(Creature owner)
    {
        NShinGetterStaticVisuals.ClearDivineForm(owner);
        return Task.CompletedTask;
    }

    public override async Task AfterCardDrawnEarly(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw)
    {
        if (card.Owner.Creature != Owner || !SGP_GetterRayOverflow.IsGetterCard(card)
            || card.Pile?.Type != PileType.Hand || Owner.IsDead || Owner.CombatState is not { } combat
            || CombatManager.Instance.IsOverOrEnding) return;

        var data = GetInternalData<Data>();
        if (!data.Playing.Add(card)) return;
        try
        {
            // Match Hellraiser's per-turn safeguard against infinite-HP targets.
            if (combat.HittableEnemies.All(enemy => enemy.HpDisplay.IsInfinite()))
            {
                if (data.InfinitePlays >= 9) return;
                data.InfinitePlays++;
            }
            else data.InfinitePlays = 0;
            Flash();
            await CardCmd.AutoPlay(choiceContext, card, null);
        }
        finally { data.Playing.Remove(card); }
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner)) GetInternalData<Data>().InfinitePlays = 0;
        return Task.CompletedTask;
    }

    public override async Task AfterPowerAmountChanged(PlayerChoiceContext choiceContext, PowerModel power,
        decimal amount, Creature? applier, CardModel? cardSource)
    {
        if (power is not SGP_Evolution || power.Owner != Owner || amount <= 0m || Owner.IsDead) return;
        Flash();
        await PowerCmd.Apply<StrengthPower>(choiceContext, Owner, amount, Owner, cardSource);
    }
}
