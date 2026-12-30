#nullable enable
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using ShinGetterMod.Audio;
using ShinGetterMod.Models.Cards;
using ShinGetterMod.Models.Characters;
using ShinGetterMod.Nodes.Combat;

namespace ShinGetterMod.Patches;

[HarmonyPatch(typeof(CardModel), nameof(CardModel.OnPlayWrapper))]
internal static class ShinGetterCardPlayVoicePatch
{
    private static void Prefix(CardModel __instance)
    {
        ShinGetterVoiceService.TryPlayCardVoiceAtCardPlayStart(__instance);

        if (__instance is ShinGetterCardBase
            || __instance is Maul
            || __instance.Owner?.Character is not ShinGetter)
            return;

        string? trigger = __instance.Type switch
        {
            CardType.Attack => "Attack",
            CardType.Skill when __instance.GainsBlock => "Block",
            CardType.Skill or CardType.Power => "Cast",
            _ => null,
        };

        if (trigger != null)
            NShinGetterStaticVisuals.TryPlayCreatureActionAnimation(__instance.Owner.Creature, trigger);
    }
}

// The live play is recorded after BeforeCardPlayed and just before OnPlay.
// This also covers cards with no OnPlay override, without animating a rejected attempt.
[HarmonyPatch(typeof(CombatHistory), nameof(CombatHistory.CardPlayStarted))]
internal static class ShinGetterOtherCardCastPatch
{
    private static void Postfix(CardPlay cardPlay)
    {
        if (!cardPlay.IsFirstInSeries
            || cardPlay.Card.Type is CardType.Attack or CardType.Skill or CardType.Power
            || cardPlay.Player.Character is not ShinGetter)
            return;

        NShinGetterStaticVisuals.TryPlayCardAction(
            cardPlay.Player.Creature, "Cast", NShinGetterSpriteAnimationStateMachine.OtherCardCast);
    }
}
