#nullable enable
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;
using ShinGetterMod.Audio;
using ShinGetterMod.Models.Characters;

namespace ShinGetterMod.Patches;

[HarmonyPatch(typeof(CombatRoom), "StartCombat", new[] { typeof(IRunState) })]
internal static class ShinGetterCombatStartVoicePatch
{
    private static readonly ConditionalWeakTable<CombatState, CombatVoiceResetState> CombatVoiceResetStates = new();

    private static void Prefix(CombatRoom __instance, IRunState runState)
    {
        if (runState is null)
            return;

        CombatState combatState = __instance.CombatState;
        CombatVoiceResetState resetState = CombatVoiceResetStates.GetOrCreateValue(combatState);
        if (resetState.HasPreparedVoiceState)
            return;

        foreach (Player player in runState.Players)
        {
            if (player.Character is not ShinGetter)
                continue;

            resetState.HasPreparedVoiceState = true;
            ShinGetterVoiceService.PrepareCombatStart(player, __instance);
            break;
        }
    }

    private sealed class CombatVoiceResetState
    {
        public bool HasPreparedVoiceState;
    }
}

[HarmonyPatch(typeof(AttackCommand), nameof(AttackCommand.Execute))]
internal static class ShinGetterIncomingAttackVoicePatch
{
    private static void Prefix(AttackCommand __instance, out AttackCommand? __state)
    {
        __state = CombatVoiceBatches.Incoming.Value;
        CombatVoiceBatches.Incoming.Value = __instance;
    }

    private static void Finalizer(AttackCommand? __state) =>
        CombatVoiceBatches.Incoming.Value = __state;
}

[HarmonyPatch(typeof(MonsterModel), nameof(MonsterModel.PerformMove))]
internal static class ShinGetterSummonVoiceBatchPatch
{
    private static void Prefix(out HashSet<ICombatState>? __state)
    {
        __state = CombatVoiceBatches.Summons.Value;
        CombatVoiceBatches.Summons.Value = new(ReferenceEqualityComparer.Instance);
    }

    private static void Finalizer(HashSet<ICombatState>? __state) =>
        CombatVoiceBatches.Summons.Value = __state;
}

// Target the one overload that iterates the results, never the preview or MoveNext.
[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.Damage), new[]
{
    typeof(PlayerChoiceContext), typeof(IEnumerable<DamageTargetData>), typeof(decimal),
    typeof(ValueProp), typeof(Creature), typeof(CardModel), typeof(CardPlay), typeof(ModifyDamageHookType)
})]
internal static class ShinGetterKillVoiceBatchPatch
{
    private static void Prefix(out HashSet<Player>? __state)
    {
        __state = CombatVoiceBatches.Kills.Value;
        CombatVoiceBatches.Kills.Value = new(ReferenceEqualityComparer.Instance);
    }

    private static void Finalizer(HashSet<Player>? __state) =>
        CombatVoiceBatches.Kills.Value = __state;
}

[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.Add), new[] { typeof(Creature) })]
internal static class ShinGetterEnemySummonVoicePatch
{
    private static void Prefix(Creature creature)
    {
        ShinGetterVoiceService.OnEnemySummoned(creature);
    }
}
