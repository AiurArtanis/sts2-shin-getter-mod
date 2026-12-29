"""Liger Assault: let the ordinary dash launch before the first native attack."""
import json
from pathlib import Path

root = Path(__file__).resolve().parents[1]
cards = root / "src/Models/Cards"
base = (cards / "ShinGetterCardBase.cs").read_text(encoding="utf-8-sig")
liger = (cards / "SGC_LigerAssault.cs").read_text(encoding="utf-8-sig")
lead = float(base.split("float DashChargeDelaySeconds = ", 1)[1].split("f;", 1)[0])
assert '"Dash" => DashChargeDelaySeconds' in base
for host, event in (("getter_one", "launch"), ("getter_two", "dash_start"), ("getter_three", "dash_start")):
    rig = root / "animations/combat/shin_getter" / host / (host + ".spjson")
    events = json.loads(rig.read_text(encoding="utf-8-sig"))["animations"]["dash"]["events"]
    assert next(e["time"] for e in events if e["name"] == event) < lead

assert 'x > 0 && cardPlay.PlayIndex == 0 && GetActionAnimationTrigger() == "Dash"' in liger
steps = ["ResolveEnergyXValue()", "WaitForDashCharge()", "Apply<SGP_Shade>",
         "Apply<BufferPower>", "if (x <= 0)", "await dashCharge;", "DamageCmd.Attack(",
         "WithHitCount(x)", "AfterAttackerAnim(AccelerateFollowupAnimations(x))"]
positions = [liger.index(step) for step in steps]
assert positions == sorted(positions) and liger.count("WaitForDashCharge()") == 1
assert "WithNoAttackerAnim" not in liger and "PlayMovementVfx" not in liger
assert '["SGC_LigerAssault"] = 1.0f' in base
print("issue#349: normal dash launch, no extra Dragon/replay/zero-hit lead, native pursuit intact")
