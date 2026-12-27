// Offline only: dotnet run --project tools/DamageSnapshotProbe -p:GameDirectory=<data_dir> -- <data_dir> [<mods_dir>]
// Reads native IL and transforms copies. Does not install patches or run the game.
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using ShinGetterMod.Patches;

if (args.Length is not (1 or 2)) throw new ArgumentException("Expected game data directory and optional mods directory.");
var game = Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    string path = Path.Combine(game, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};

Assembly? saya = null;
if (args.Length == 2)
{
    // Only run the reviewed 3.0.0 transpilers, never a random installed mod.
    Assembly Load(string id, string hash)
    {
        var path = Path.GetFullPath(Path.Combine(args[1], id + ".dll"));
        using var file = File.OpenRead(path);
        if (Convert.ToHexString(SHA256.HashData(file)) != hash) throw new InvalidDataException(id + " identity mismatch.");
        return AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
    }
    Load("STS2-RitsuLib/compat/0.114.0/STS2-RitsuLib.Runtime", "FCD192D28B6B6C93320BEFA1C068ADA5FE6CBCB129F29D3C7D636DC0728013EF");
    saya = Load("figure_saya/figure_saya", "8AB65B054192E35FD2EB4B9EE29736D40F2157C6AD5265FA70AF40255976E3F8");
}

return CheckOrders(saya);

static int CheckOrders(Assembly? saya)
{
    var patch = typeof(ShinGetterDamagePreviewPatch.HitVfxPreviewPatch);
    var target = (MethodBase)AccessTools.DeclaredMethod(patch, "TargetMethod").Invoke(null, null)!;
    var transforms = new Dictionary<char, MethodInfo> { ['G'] = AccessTools.DeclaredMethod(patch, "Transpiler") };
    if (saya != null)
    {
        transforms['S'] = AccessTools.DeclaredMethod(saya.GetType("FigureSaya.Patches.SayaDamageInitialSnapshotPatch", true), "Transpiler");
        transforms['N'] = AccessTools.DeclaredMethod(saya.GetType("FigureSaya.Patches.NectaryDamageSnapshotPatch", true), "Transpiler");
    }

    int failures = 0;
    // G = Getter, S = Saya initial snapshot, N = nectary. Rebuild partial chains
    // from fresh IL too, as Harmony does during registration and rollback.
    foreach (string order in new[] { "", "G", "S", "N", "GS", "SG", "GN", "NG", "SN", "NS",
                                     "GSN", "GNS", "SGN", "SNG", "NGS", "NSG" })
    {
        if (saya == null && (order.Contains('S') || order.Contains('N'))) continue;
        try
        {
            var code = CheckEmission(target, order.Select(id => transforms[id]).ToList());

            int[] Calls(string name) => Enumerable.Range(0, code.Count)
                .Where(i => code[i].operand is MethodInfo m && m.Name == name).ToArray();
            var native = Calls("GetDamageResults");
            int first = order.Contains('S') ? Calls("CalculateInitialSnapshot").Single() : native.First();
            int hook = Calls("BeforeDamageReceived").Single();
            int modified = Calls(order.Contains('N') ? "AfterModifiersAndNectary" : "AfterModifyingDamageAmount").Single();
            if (native.Length != (order.Contains('S') ? 1 : 2) || !(modified < first && first < hook
                && hook < native.Last() && native.Last() < Calls("ApplyDamageResults").Single()))
                throw new Exception("Snapshot count or settlement order changed.");
            if (order.Contains('G'))
            {
                int enter = Calls("Prefix").Single(), exit = Calls("Finalizer").Single();
                if (!(modified < enter && enter < first && first + 3 == exit && exit < hook)
                    || code[enter - 1].opcode != OpCodes.Ldloca || code[exit - 1].opcode != OpCodes.Ldloc
                    || !Equals(code[enter - 1].operand, code[exit - 1].operand)
                    || code[enter + 1].blocks.Single().blockType != ExceptionBlockType.BeginExceptionBlock
                    || code[first + 1].opcode != OpCodes.Stfld
                    || code[exit - 1].blocks.Single().blockType != ExceptionBlockType.BeginFinallyBlock
                    || code[exit].blocks.Single().blockType != ExceptionBlockType.EndExceptionBlock)
                    throw new Exception("Preview must unwind before the counter hook.");
                if (order == "G") CheckState((MethodInfo)code[enter].operand, (MethodInfo)code[exit].operand);
            }
            Console.WriteLine($"PASS [{order}]: initial={first} hook={hook} settlement={native.Last()}");
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"FAIL {order}: {e.GetBaseException().Message}");
            failures++;
        }
    }
    if (failures == 0) CheckRejectedLayouts(target, transforms['G']);
    return failures;
}

static void CheckRejectedLayouts(MethodBase target, MethodInfo transform)
{
    foreach (string fault in new[] { "extra snapshot", "missing settlement", "branch into scope", "wrong timing" })
    {
        var code = PatchProcessor.GetOriginalInstructions(target, out var generator);
        int first = code.FindIndex(i => i.operand is MethodInfo { Name: "GetDamageResults" });
        switch (fault)
        {
            case "extra snapshot": code.Insert(first, new CodeInstruction(code[first])); break;
            case "missing settlement": code.RemoveAt(code.FindLastIndex(i => i.Calls((MethodInfo)code[first].operand))); break;
            case "branch into scope": code[first].labels.Add(generator.DefineLabel()); break;
            case "wrong timing": code[first - 1].opcode = OpCodes.Ldc_I4_1; break;
        }
        try { transform.Invoke(null, new object[] { code, generator }); }
        catch (TargetInvocationException e) when (e.InnerException is InvalidOperationException)
        {
            Console.WriteLine("PASS rejected " + fault);
            continue;
        }
        throw new Exception("Accepted malformed IL: " + fault);
    }
}

// Exercise the emitted helpers with an isolated throwing callback instead of game logic.
static void CheckState(MethodInfo enter, MethodInfo exit)
{
    var method = new DynamicMethod("SnapshotFixture", typeof(void), new[] { typeof(Action) }, true);
    var il = method.GetILGenerator();
    var previous = il.DeclareLocal(typeof(bool));
    il.Emit(OpCodes.Ldloca, previous);
    il.Emit(OpCodes.Call, enter);
    il.BeginExceptionBlock();
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Callvirt, typeof(Action).GetMethod("Invoke")!);
    il.BeginFinallyBlock();
    il.Emit(OpCodes.Ldloc, previous);
    il.Emit(OpCodes.Call, exit);
    il.EndExceptionBlock();
    il.Emit(OpCodes.Ret);
    var scope = method.CreateDelegate<Action<Action>>();
    static void Expect(bool active)
    {
        if (ShinGetterDamagePreviewPatch.IsPreview(DamagePreviewTiming.None) != active
            || !ShinGetterDamagePreviewPatch.IsPreview(DamagePreviewTiming.Immediate))
            throw new Exception("Wrong preview state.");
    }
    var fault = new Exception("snapshot fault");
    Expect(false);
    scope(() =>
    {
        Expect(true);
        scope(() => Expect(true));
        Expect(true);
    });
    Expect(false);
    try { scope(() => scope(() => throw fault)); }
    catch (Exception e) when (ReferenceEquals(e, fault))
    {
        Expect(false);
        Console.WriteLine("PASS nested preview and exception cleanup");
        return;
    }
    throw new Exception("Snapshot exception swallowed.");
}

// Use the 115 Harmony emitter without installing a detour or invoking MoveNext.
static List<CodeInstruction> CheckEmission(MethodBase target, List<MethodInfo> transpilers)
{
    var harmony = typeof(Harmony).Assembly;
    var configType = harmony.GetType("HarmonyLib.MethodCreatorConfig", true)!;
    var ctor = configType.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single();
    var config = ctor.Invoke(ctor.GetParameters().Select(p => p.Name switch
    {
        "original" => target,
        "source" => null,
        "transpilers" => transpilers,
        _ => Activator.CreateInstance(p.ParameterType)
    }).ToArray());
    var creatorType = harmony.GetType("HarmonyLib.MethodCreator", true)!;
    var creator = AccessTools.Constructor(creatorType, new[] { configType }).Invoke(new[] { config });
    var result = (ITuple)AccessTools.Method(creatorType, "CreateReplacement").Invoke(creator, null)!;
    var copy = (MethodInfo)result[0]!;
    var signature = typeof(MoveNext<>).MakeGenericType(target.DeclaringType!);
    RuntimeHelpers.PrepareDelegate(copy.CreateDelegate(signature));
    return (List<CodeInstruction>)AccessTools.Field(configType, "instructions").GetValue(config)!;
}

delegate void MoveNext<T>(ref T state);
