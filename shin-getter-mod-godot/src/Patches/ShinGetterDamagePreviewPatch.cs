#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.ValueProps;

namespace ShinGetterMod.Patches;

[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.GetDamageResultsPreview))]
internal static class ShinGetterDamagePreviewPatch
{
    // The native preview is synchronous but calls the same HP-loss listeners as actual damage.
    [ThreadStatic]
    private static bool _active;

    internal static bool IsPreview(DamagePreviewTiming timing) => _active || timing != DamagePreviewTiming.None;

    [HarmonyPrefix]
    private static void Prefix(out bool __state)
    {
        __state = _active;
        _active = true;
    }

    [HarmonyFinalizer]
    private static void Finalizer(bool __state) => _active = __state;

    // 115 passes None to both calculations. Keep native timing intact for other listeners.
    private delegate DamageResults Calculate(IRunState runState, ICombatState? combatState,
        Creature target, decimal damage, ValueProp props, Creature? dealer, CardModel? cardSource,
        DamagePreviewTiming timing);
    private static readonly Calculate NativeCalculate =
        AccessTools.DeclaredMethod(typeof(CreatureCmd), "GetDamageResults").CreateDelegate<Calculate>();

    private static DamageResults PreviewHitVfx(IRunState runState, ICombatState? combatState,
        Creature target, decimal damage, ValueProp props, Creature? dealer, CardModel? cardSource,
        DamagePreviewTiming timing)
    {
        bool previous = _active;
        _active = true;
        try
        {
            return NativeCalculate(runState, combatState, target, damage, props, dealer, cardSource, timing);
        }
        finally
        {
            _active = previous;
        }
    }

    [HarmonyPatch]
    internal static class HitVfxPreviewPatch
    {
        private static MethodBase TargetMethod()
        {
            var damage = AccessTools.DeclaredMethod(typeof(CreatureCmd), nameof(CreatureCmd.Damage),
                new[] { typeof(PlayerChoiceContext), typeof(IEnumerable<DamageTargetData>), typeof(decimal),
                    typeof(ValueProp), typeof(Creature), typeof(CardModel), typeof(CardPlay), typeof(ModifyDamageHookType) });
            var machine = damage?.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType
                ?? throw new MissingMemberException("CreatureCmd.Damage async state machine");
            return AccessTools.DeclaredMethod(machine, "MoveNext");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var before = AccessTools.DeclaredMethod(typeof(Hook), nameof(Hook.BeforeDamageReceived));
            var apply = AccessTools.DeclaredMethod(typeof(CreatureCmd), "ApplyDamageResults");
            int first = code.FindIndex(i => i.Calls(NativeCalculate.Method));
            int hook = code.FindIndex(i => i.Calls(before));
            int last = code.FindLastIndex(i => i.Calls(NativeCalculate.Method));
            if (first < 0 || first >= hook || hook >= last || last >= code.FindIndex(i => i.Calls(apply))
                || code.Count(i => i.Calls(NativeCalculate.Method)) != 2)
                throw new InvalidOperationException("Expected 115 hit VFX, BeforeDamageReceived, settlement, then apply.");

            code[first] = new CodeInstruction(code[first])
            {
                operand = AccessTools.DeclaredMethod(typeof(ShinGetterDamagePreviewPatch), nameof(PreviewHitVfx))
            };
            return code;
        }
    }
}
