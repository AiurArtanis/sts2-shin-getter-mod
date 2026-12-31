"""Only the Dragon's Liger Assault uses the jet-powered dash."""
import json
from pathlib import Path

root = Path(__file__).resolve().parents[1]
combat = root / "src/Nodes/Combat"
cards = (root / "src/Models/Cards/ShinGetterCardBase.cs").read_text(encoding="utf-8-sig")
spine = (combat / "NShinGetterSpine.cs").read_text(encoding="utf-8-sig")
state = (combat / "NShinGetterSpriteAnimationStateMachine.cs").read_text(encoding="utf-8-sig")
rig = root / "animations/combat/shin_getter/shin_getter_dragon/shin_getter_dragon.spjson"
jet = json.loads(rig.read_text(encoding="utf-8-sig"))["animations"]["dash_v2"]
assert [e["name"] for e in jet["events"]] == [
    "art007_lock", "art007_ignition", "art007_dash", "art007_cutoff", "art007_land"
]
for side in ("near", "far"):
    for n in range(3):
        nozzle = f"art007_fire{n}_{side}"
        assert nozzle in jet["bones"] and nozzle in jet["slots"]

special = cards.split("ShinDragonSpecialAnimationCards", 1)[1].split("};", 1)[0]
normal = cards.split("DashAnimationCards", 1)[1].split("};", 1)[0]
assert '["SGC_LigerAssault"] = "DashV2"' in special and special.count("SGC_LigerAssault") == 1
assert '"SGC_LigerAssault"' in normal and "SGC_LigerAssault" not in spine
assert '["SGC_LigerAssault"] = 1.0f' in cards
assert '"DashV2" => NShinGetterSpriteSequence.DashV2AnimationName' in state
protected = state.split("private static bool IsSpecialAnimation(", 1)[1].split(";", 1)[0]
assert "NShinGetterSpriteSequence.DashV2AnimationName" in protected
print("issue#345: Dragon dash_v2, other forms still dash, special lead preserved")
