#!/usr/bin/env python3
"""Guard the manual card-play detour. Optional argument: CoreCLR JIT disassembly
including *ExecuteAction*, *PlayPreparedCard* and *OnPlayWrapper* from one run.
Neither check proves in-game playback.
"""

from pathlib import Path
import re
import sys


PATCHES = Path(__file__).resolve().parents[1] / "src/Patches"


def check_source():
    source = (PATCHES / "ShinGetterAnnotationsPreparationPatch.cs").read_text(encoding="utf-8-sig")
    bridge = re.search(
        r"\[MethodImpl\(([^)]+)\)\]\s+private static Task PlayPreparedCard\(.*?\n    \}",
        source, re.S,
    )
    flags = {"MethodImplOptions.NoInlining", "MethodImplOptions.NoOptimization"}
    if not bridge or not flags.issubset(map(str.strip, bridge[1].split("|"))):
        raise AssertionError("protect both the bridge and its inner OnPlayWrapper call from inlining")

    body = bridge[0]
    if "new CodeInstruction(OpCodes.Call, PlayPrepared)" not in source:
        raise AssertionError("manual play must use the guarded bridge")
    if not (
        body.count("card.OnPlayWrapper(") == 1
        and body.index("ConsumeManualCancellation()") < body.index("return Task.CompletedTask;")
        < body.index("return card.OnPlayWrapper(")
    ):
        raise AssertionError("cancel before entering the wrapper; otherwise enter exactly once")
    if "TryPlayCardVoice" in source:
        raise AssertionError("manual play must not add a second voice trigger")


def check_jit(path):
    listings = path.read_text(encoding="utf-8-sig").split("; Assembly listing for method ")[1:]
    action = r"PlayCardAction\+<ExecuteAction>[^\s(]+MoveNext_Patch"
    bridge = r"ShinGetterAnnotationsPreparationPatch:PlayPreparedCard\("
    for caller, target in ((action, bridge), (bridge, r"CardModel:OnPlayWrapper\(")):
        matches = [s for s in listings if re.search(caller, s.partition("\n")[0])]
        if not matches:
            raise AssertionError(f"missing JIT listing for {caller}")
        for listing in matches:
            calls = [line for line in listing.splitlines() if re.search(r"\bcall\b", line)]
            if any("CardModel+<OnPlayWrapper>" in line for line in calls):
                raise AssertionError(f"{caller} starts the wrapper state machine directly")
            if sum(bool(re.search(target, line)) for line in calls) != 1:
                raise AssertionError(f"expected one call from {caller} to {target}")


if __name__ == "__main__":
    check_source()
    print("Manual card-play source check passed")
    for arg in sys.argv[1:]:
        check_jit(Path(arg))
        print("Manual card-play JIT boundary check passed")
