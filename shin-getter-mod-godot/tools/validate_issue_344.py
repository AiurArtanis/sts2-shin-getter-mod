"""Tornado Drill must use each host's own drill, including its fallback clock."""
import json
from pathlib import Path

root = Path(__file__).resolve().parents[1]
combat = root / "src/Nodes/Combat"
spine = (combat / "NShinGetterSpine.cs").read_text(encoding="utf-8-sig")
state = (combat / "NShinGetterSpriteAnimationStateMachine.cs").read_text(encoding="utf-8-sig")
cards = (root / "src/Models/Cards/ShinGetterCardBase.cs").read_text(encoding="utf-8-sig")


def animation(actor, clip):
    path = root / "animations/combat/shin_getter" / actor / (actor + ".spjson")
    return json.loads(path.read_text(encoding="utf-8-sig"))["animations"][clip]


two = animation("getter_two", "attack")
assert {"drill", "drill_slide"} <= two["bones"].keys()
assert {"attack_hit", "attack_retract"} <= {event["name"] for event in two["events"]}
dragon = animation("shin_getter_dragon", "drill_attack")
assert {"art007_spin", "art007_hit"} <= {event["name"] for event in dragon["events"]}
assert '["SGC_TornadoDrill"] = "DrillAttack"' in cards
assert '["SGC_TornadoDrill"] = 1.0f' in cards
assert '"DrillAttack" => NShinGetterSpriteSequence.DrillAttackAnimationName' in state
assert '("SGC_TornadoDrill", "GetterTwo") => "attack"' in spine
assert spine.count('"SGC_TornadoDrill"') == 1
assert '("SGC_HurricaneStrike" or "SGC_TripleCyclone", "GetterTwo") => "plasma_drill_hurricane"' in spine
assert '"SGC_TornadoDrill"' not in state
assert 'return clip is null or "attack" or "cast" or "cyclone" ? clip' in spine
assert 'if (clip is null or "attack" or "cast" or "cyclone") ensureLoaded' in state
assert "state.CardClip = clip != null" in state and "cardName == null && state.CardClip" in state
print("issue#344: GetterTwo attack and Dragon drill_attack, no hurricane override")
