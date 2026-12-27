#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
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

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var calculate = AccessTools.DeclaredMethod(typeof(CreatureCmd), "GetDamageResults");
            var parameters = calculate.GetParameters().Select(p => p.ParameterType).ToArray();
            var before = AccessTools.DeclaredMethod(typeof(Hook), nameof(Hook.BeforeDamageReceived));
            var apply = AccessTools.DeclaredMethod(typeof(CreatureCmd), "ApplyDamageResults");
            // 115 passes None twice. Another transpiler may already wrap the first call
            // with an equivalent signature. Preserve both operands for either patch order.
            bool Snapshot(CodeInstruction i) => i.opcode == OpCodes.Call
                && i.operand is MethodInfo { IsStatic: true } m && m.ReturnType == typeof(DamageResults)
                && m.GetParameters().Select(p => p.ParameterType).SequenceEqual(parameters);

            int first = code.FindIndex(Snapshot);
            int hook = code.FindIndex(i => i.Calls(before));
            int last = code.FindLastIndex(i => i.Calls(calculate));
            if (first < 0 || first >= hook || hook >= last || last >= code.FindIndex(i => i.Calls(apply))
                || code.Count(Snapshot) != 2 || code.Count(i => i.Calls(before)) != 1 || code.Count(i => i.Calls(apply)) != 1
                || code[first + 1].opcode != OpCodes.Stfld || code[last + 1].opcode != OpCodes.Stfld
                || code[first + 1].operand is not FieldInfo result || result.FieldType != typeof(DamageResults)
                || !Equals(code[first + 1].operand, code[last + 1].operand))
                throw new InvalidOperationException("Expected 115 hit VFX, BeforeDamageReceived, settlement, then apply.");

            // An exception region needs an empty stack at both boundaries. Start after
            // the await and include the result store, never the counter hook or another await.
            var resume = AccessTools.DeclaredMethod(typeof(TaskAwaiter), nameof(TaskAwaiter.GetResult));
            int start = code.FindLastIndex(first, i => i.Calls(resume)) + 1;
            var loads = code.Skip(start).Take(first - 1 - start).ToArray();
            // The store receiver plus seven arguments come from the state machine;
            // the last argument is the original DamagePreviewTiming.None constant.
            if (start == 0 || start >= first || code[start].opcode != OpCodes.Ldarg_0
                || code[first - 1].opcode != OpCodes.Ldc_I4_0
                || loads.Any(i => i.opcode != OpCodes.Ldarg_0 && i.opcode != OpCodes.Ldfld)
                || loads.Count(i => i.opcode == OpCodes.Ldarg_0) != parameters.Length
                || code.Skip(start).Take(first + 2 - start).Any(i => i.labels.Count != 0 || i.blocks.Count != 0))
                throw new InvalidOperationException("Expected a synchronous 115 hit VFX calculation with no branch targets.");

            var previous = generator.DeclareLocal(typeof(bool));
            var begin = new CodeInstruction(code[start]);
            begin.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
            code[start] = begin;
            var restore = new CodeInstruction(OpCodes.Ldloc, previous);
            restore.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginFinallyBlock));
            var exit = CodeInstruction.Call(typeof(ShinGetterDamagePreviewPatch), nameof(Finalizer));
            exit.blocks.Add(new ExceptionBlock(ExceptionBlockType.EndExceptionBlock));
            code.InsertRange(first + 2, new[] { restore, exit });
            code.InsertRange(start, new[] { new CodeInstruction(OpCodes.Ldloca, previous),
                CodeInstruction.Call(typeof(ShinGetterDamagePreviewPatch), nameof(Prefix)) });
            return code;
        }
    }
}
