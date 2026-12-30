#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using ShinGetterMod.Nodes.Combat;
using ShinGetterMod.Patches;

namespace ShinGetterMod.Models.Powers;

/// <summary>
/// 分身。本回合受到的多段攻击只有第一次造成伤害，非多段攻击伤害减半。
/// </summary>
public sealed class SGP_Shade : PowerModel
{
    private sealed class Data
    {
        public AttackCommand? ActiveAttack;
        public int HitCount;
        public int OwnerHitsReceived;
        public bool HasPlayedVisualForAttack;
    }

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        Array.Empty<DynamicVar>();

    protected override object InitInternalData() => new Data();

    public override int ModifyAttackHitCount(AttackCommand attack, int hitCount)
    {
        if (attack.TargetSide == Owner.Side)
        {
            var data = GetInternalData<Data>();
            data.ActiveAttack = attack;
            data.HitCount = hitCount;
            data.OwnerHitsReceived = 0;
            data.HasPlayedVisualForAttack = false;
        }

        return hitCount;
    }

    public override decimal ModifyDamageMultiplicative(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target != Owner || !props.IsPoweredAttack())
            return 1m;

        if (ShouldDeferToOpenGet(target, amount, props, dealer))
            return 1m;

        // An intent samples the first hit, even during a live attack. Never advance its counter.
        if (ShinGetterOpenGetIntentPatch.IsCalculatingIntentDamage)
            return ShinGetterOpenGetIntentPatch.IsShadeTarget(Owner) ? 1m : 0.5m;

        var data = GetInternalData<Data>();
        if (data.ActiveAttack?.Attacker == dealer && data.HitCount > 1)
        {
            data.OwnerHitsReceived++;
            return data.OwnerHitsReceived == 1 ? 1m : 0m;
        }

        return 0.5m;
    }

    public override Task BeforeDamageReceived(
        PlayerChoiceContext choiceContext,
        Creature target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource)
    {
        if (target != Owner || !props.IsPoweredAttack() || amount <= 0m)
            return Task.CompletedTask;

        if (ShouldDeferToOpenGet(target, amount, props, dealer))
            return Task.CompletedTask;

        Data data = GetInternalData<Data>();
        if (data.HasPlayedVisualForAttack)
            return Task.CompletedTask;

        data.HasPlayedVisualForAttack = true;
        TaskHelper.RunSafely(NShinGetterStaticVisuals.PlayShadeVfx(Owner));
        return Task.CompletedTask;
    }

    internal bool WouldPreventCurrentHit(Creature? dealer)
    {
        Data data = GetInternalData<Data>();
        return data.ActiveAttack?.Attacker == dealer
            && data.HitCount > 1
            && data.OwnerHitsReceived >= 1;
    }

    internal void RecordOpenGetAvoidedHit(Creature? dealer)
    {
        Data data = GetInternalData<Data>();
        if (data.ActiveAttack?.Attacker == dealer && data.HitCount > 1)
            data.OwnerHitsReceived = Math.Max(data.OwnerHitsReceived, 1);
    }

    private bool ShouldDeferToOpenGet(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer)
    {
        SGP_OpenGet? openGet = Owner.GetPower<SGP_OpenGet>();
        return openGet?.IsAvoidingCurrentHit == true
            || openGet?.WouldAvoidAttack(target, amount, props, dealer) == true;
    }

    public override Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command)
    {
        var data = GetInternalData<Data>();
        if (data.ActiveAttack == command)
        {
            data.ActiveAttack = null;
            data.HitCount = 0;
            data.OwnerHitsReceived = 0;
            data.HasPlayedVisualForAttack = false;
        }

        return Task.CompletedTask;
    }

    public override async Task AfterEnergyReset(Player player)
    {
        if (player.Creature == Owner)
            await PowerCmd.Remove(this);
    }
}
