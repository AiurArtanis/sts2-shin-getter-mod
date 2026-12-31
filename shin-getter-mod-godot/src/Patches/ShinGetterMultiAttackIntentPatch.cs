#nullable enable
using System;
using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using ShinGetterMod.Models.Powers;

namespace ShinGetterMod.Patches;

internal static class ShinGetterMultiAttackIntentPatch
{
    internal static Creature? GetShadeTarget(MultiAttackIntent intent, IEnumerable<Creature> targets, Creature owner)
    {
        // Shade observes the incoming multi-attack before enemy Grapple reduces its repeats.
        if (intent.Repeats <= 1)
            return null;

        Creature? target = LocalContext.GetMe(targets);
        return target != null && target.IsAlive && target.Side != owner.Side && target.HasPower<SGP_Shade>()
            ? target : null;
    }

    internal static int GetDisplayedRepeats(MultiAttackIntent intent, IEnumerable<Creature> targets, Creature owner)
    {
        int repeats = GetAdjustedRepeats(intent, owner);
        return repeats > 1 && GetShadeTarget(intent, targets, owner) != null ? 1 : repeats;
    }

    internal static int GetAdjustedRepeats(MultiAttackIntent intent, Creature owner) =>
        GetAdjustedRepeats(owner, intent.Repeats);

    private static int GetAdjustedRepeats(Creature owner, int repeats)
    {
        if (repeats <= 0)
            return 0;

        var grapple = owner.GetPower<SGP_Grapple>();
        if (grapple == null)
            return repeats;

        return Math.Max(0, repeats - grapple.Amount);
    }
}

[HarmonyPatch(typeof(MultiAttackIntent), nameof(MultiAttackIntent.GetIntentLabel))]
internal static class ShinGetterMultiAttackIntentLabelPatch
{
    private static void Postfix(
        MultiAttackIntent __instance,
        IEnumerable<Creature> targets,
        Creature owner,
        ref LocString __result)
    {
        __result.Add("Repeat", ShinGetterMultiAttackIntentPatch.GetDisplayedRepeats(__instance, targets, owner));
        ShinGetterOpenGetIntentPatch.ApplyAvoidanceLabel(__instance, targets, owner, ref __result);
    }
}

[HarmonyPatch(typeof(MultiAttackIntent), nameof(MultiAttackIntent.GetTotalDamage))]
internal static class ShinGetterMultiAttackIntentTotalDamagePatch
{
    private static void Postfix(
        MultiAttackIntent __instance,
        IEnumerable<Creature> targets,
        Creature owner,
        ref int __result)
    {
        int repeats = __instance.Repeats;
        int displayedRepeats = ShinGetterMultiAttackIntentPatch.GetDisplayedRepeats(__instance, targets, owner);
        if (displayedRepeats == repeats)
            return;

        __result = __instance.GetSingleDamage(targets, owner) * displayedRepeats;
    }
}

[HarmonyPatch(typeof(AttackIntent), "GetIntentDescription")]
internal static class ShinGetterMultiAttackIntentDescriptionPatch
{
    private static void Postfix(AttackIntent __instance, IEnumerable<Creature> targets, Creature owner, LocString __result)
    {
        if (__instance is not MultiAttackIntent multiAttackIntent)
            return;

        __result.Add("Repeat", ShinGetterMultiAttackIntentPatch.GetDisplayedRepeats(multiAttackIntent, targets, owner));
    }
}
