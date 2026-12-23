#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using ShinGetterMod.Audio;
using ShinGetterMod.Models.Characters;
using ShinGetterMod.Models.Powers;
using ShinGetterMod.Patches;

namespace ShinGetterMod.Models.Cards;

public sealed class SGC_DivineForm : ShinGetterEventCardBase
{
    public SGC_DivineForm() : base(3, CardType.Power, TargetType.Self) { }

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<BufferPower>(1m) };

    private bool _pending;
    private bool _autoPlaying;

    private bool Eligible => Pile?.Type == PileType.Hand && Owner.Creature.IsAlive
        && Owner.Creature.CurrentHp * 2L < Owner.Creature.MaxHp
        && CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding;

    public override Task AfterCurrentHpChanged(Creature creature, decimal delta) =>
        delta < 0 && creature == Owner.Creature ? CheckThreshold() : Task.CompletedTask;

    public override Task AfterCardChangedPilesLate(CardModel card, PileType oldPileType, AbstractModel? clonedBy)
    {
        if (!ReferenceEquals(card, this))
        {
            // Normal cards (including powers removed from combat) leave Play
            // only after every replay, late hook and EndCardOrPotionEffect.
            if (_pending && oldPileType == PileType.Play && card.Owner == Owner
                && !CombatManager.Instance.IsExecutingCardOrPotionEffect(Owner))
                return TryAutoPlay(new BlockingPlayerChoiceContext());
            return Task.CompletedTask;
        }
        _pending = false;
        if (Pile?.Type != PileType.Hand) return Task.CompletedTask;
        // Let Draw record the card before AutoPlay can remove this power.
        // Direct retrieval by another card/potion still queues on that effect.
        if (oldPileType == PileType.Draw && !CombatManager.Instance.IsExecutingCardOrPotionEffect(Owner))
            return Task.CompletedTask;
        return CheckThreshold();
    }

    public override Task AfterCardDrawn(PlayerChoiceContext choiceContext, CardModel card, bool fromHandDraw) =>
        ReferenceEquals(card, this) ? CheckThreshold(choiceContext) : Task.CompletedTask;

    private Task CheckThreshold(PlayerChoiceContext? context = null)
    {
        if (_autoPlaying || !Eligible) return Task.CompletedTask;
        // Desperation still has form rewards to settle after it changes HP. Defer
        // even if this copy first enters the hand during that very same effect.
        if (CombatManager.Instance.IsExecutingCardOrPotionEffect(Owner))
        {
            _pending = true;
            return Task.CompletedTask;
        }
        return TryAutoPlay(context ?? new BlockingPlayerChoiceContext());
    }

    public override Task AfterCardPlayedLate(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // A card that moved itself during OnPlay has no later Play exit.
        if (!_pending || cardPlay.Player != Owner || cardPlay.PlayIndex + 1 != cardPlay.PlayCount
            || PileType.Play.GetPile(Owner).Cards.Any())
            return Task.CompletedTask;
        return TryAutoPlay(choiceContext);
    }

    public override Task AfterPotionUsed(PotionModel potion, Creature? target) =>
        _pending && potion.Owner == Owner && !CombatManager.Instance.IsExecutingCardOrPotionEffect(Owner)
            ? TryAutoPlay(new BlockingPlayerChoiceContext()) : Task.CompletedTask;

    private async Task TryAutoPlay(PlayerChoiceContext context)
    {
        _pending = false;
        if (_autoPlaying || !Eligible) return;
        _autoPlaying = true;
        try { await CardCmd.AutoPlay(context, this, null); }
        finally { _autoPlaying = false; }
    }

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (ReferenceEquals(cardPlay.Card, this) && cardPlay.PlayIndex == 0 && !Owner.Creature.HasPower<SGP_DivineGetter>())
            ShinGetterVoiceService.PlayDivineTransform(Owner);
        return base.BeforeCardPlayed(cardPlay);
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var creature = Owner.Creature;
        await PowerCmd.Apply<BufferPower>(choiceContext, creature, DynamicVars["BufferPower"].BaseValue, creature, this);
        if (creature.HasPower<SGP_DivineGetter>()) return;
        if (creature.GetPower<SGP_Seal>() is { } seal)
        {
            seal.FlashBlockedTransform();
            return;
        }

        // Follow the real 2 -> 3 -> 1 cycle, including each form's entry effects.
        // A teammate can also own the event card but has no Getter form cycle.
        if (Owner.Character is ShinGetter && !creature.HasPower<SGP_ShinForm>())
        {
            for (int i = 0; i < 2 && !creature.HasPower<SGP_ShinGetterOne>(); i++)
                await Transform(choiceContext, Owner, this, playVoice: false);
            if (!creature.HasPower<SGP_ShinGetterOne>()) return;
        }

        if (creature.IsDead || CombatManager.Instance.IsOverOrEnding || creature.HasPower<SGP_Seal>()
            || creature.HasPower<SGP_DivineGetter>()) return;

        ShinGetterCardFramePatch.BeginFormTransition(ShinGetterForm.Getter1);
        try
        {
            if (creature.GetPower<SGP_ShinForm>() is { } dragon) await PowerCmd.Remove(dragon);
            if (creature.GetPower<SGP_ShinGetterOne>() is { } one) await PowerCmd.Remove(one);
            await PowerCmd.Apply<SGP_DivineGetter>(choiceContext, creature, 1m, creature, this);
        }
        finally
        {
            ShinGetterCardFramePatch.EndFormTransitionAndRefresh();
        }
    }

    protected override void OnUpgrade() => DynamicVars["BufferPower"].UpgradeValueBy(1m);
}
