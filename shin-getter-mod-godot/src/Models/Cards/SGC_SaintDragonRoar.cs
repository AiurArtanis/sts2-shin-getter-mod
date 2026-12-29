#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using ShinGetterMod.Audio;
using ShinGetterMod.Nodes.Combat;
using ShinGetterMod.Nodes.Vfx;

namespace ShinGetterMod.Models.Cards;

public sealed class SGC_SaintDragonRoar : ShinGetterCardBase
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust, CardKeyword.Eternal };

    public override string PortraitPath =>
        ImageHelper.GetImagePath("packed/card_single/shin_getter/s_g_c_saint_dragon_roar_card.png");

    public override string BetaPortraitPath => PortraitPath;

    public override IEnumerable<string> AllPortraitPaths => new[]
    {
        PortraitPath,
        ImageHelper.GetImagePath("packed/card_portraits/shin_getter/s_g_c_saint_dragon_roar.png"),
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        WithContextualHoverTips(new IHoverTip[] { StunIntent.GetStaticHoverTip() });

    protected override IEnumerable<DynamicVar> CanonicalVars =>
        new DynamicVar[]
        {
            new DamageVar(20m, ValueProp.Move),
            new IntVar("BurnDamage", 5m),
        };

    public SGC_SaintDragonRoar()
        : base(3, CardType.Attack, CardRarity.Ancient, TargetType.AllEnemies)
    {
    }

    public override Task OnEnqueuePlayVfx(Creature? target) => Task.CompletedTask;

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var combatState = CombatState
            ?? throw new InvalidOperationException("Saint Dragon Roar requires an active combat state.");

        List<CardModel> getterCards = new[] { PileType.Draw, PileType.Hand, PileType.Discard }
            .SelectMany(pileType => pileType.GetPile(Owner).Cards)
            .Where(card => card != this
                && card.GetType().Name.Contains("Getter", StringComparison.Ordinal))
            .ToList();
        NShinGetterSpine.RayPlayback? rays = null;
        bool custom = HasForm(Owner, ShinGetterForm.Getter1);
        void StartRoar()
        {
            ShinGetterVoiceService.TryPlayCardVoiceAtCustomTiming(this, out _);
            if (custom) rays = NShinGetterSpine.PlayRayCard(this);
        }
        if (getterCards.Count < 3)
            StartRoar();

        for (int index = 0; index < getterCards.Count; index++)
        {
            if (getterCards.Count >= 3 && index == getterCards.Count - 3)
                StartRoar();

            await CardCmd.Exhaust(choiceContext, getterCards[index]);
        }

        if (!custom)
            NShinGetterStaticVisuals.TryPlayCardAction(Owner.Creature, "Cast", nameof(SGC_SaintDragonRoar));
        if (rays != null) await rays.WaitForImpact();
        if (!ReferenceEquals(Owner.Creature.CombatState, combatState)) return;
        decimal totalDamage = DynamicVars.Damage.BaseValue
            + getterCards.Count * DynamicVars["BurnDamage"].BaseValue;
        await DamageCmd.Attack(totalDamage).FromCard(this, cardPlay)
            .TargetingAllOpponents(combatState)
            .WithNoAttackerAnim()
            .BeforeDamage(() => rays == null
                ? ShinGetterCombatVfx.PlaySaintDragonRoarAtScreenCenter(Owner.Creature) : Task.CompletedTask)
            .WithHitFx("vfx/vfx_starry_impact")
            .Execute(choiceContext);

        foreach (var enemy in combatState.GetOpponentsOf(Owner.Creature).Where(enemy => enemy.IsAlive))
            await CreatureCmd.Stun(enemy);

        if (rays != null) await rays.WaitForEnd();
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(8m);
        DynamicVars["BurnDamage"].UpgradeValueBy(3m);
    }

}
