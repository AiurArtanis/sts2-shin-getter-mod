"""Check new-card handoff versus native follow-ups and manual sequences."""
from pathlib import Path

src = Path(__file__).resolve().parents[1] / "src"


def read(path):
    return (src / (path + ".cs")).read_text(encoding="utf-8-sig")


visuals = read("Nodes/Combat/NShinGetterStaticVisuals")
state = read("Nodes/Combat/NShinGetterSpriteAnimationStateMachine")
phase = visuals.split("Task PlayPhasedCreatureActionAnimation(", 1)[1].split(
    "Task PlayAcceleratedFollowupAnimation", 1)[0]
for path, name in (
    ("Nodes/Vfx/ShinGetterCombatVfx.Extra", "SGC_DiveStrike"),
    ("Models/Cards/SGC_StarSlash", "SGC_StarSlash"),
    ("Models/Cards/SGC_GetterFlash", "SGC_GetterFlash"),
):
    call = read(path).split("PlayPhasedCreatureActionAnimation(", 1)[1]
    assert f"cardName: nameof({name})" in call, name
assert "string cardName," in phase and "string? cardName" not in phase
assert "formAnimation.EnsureLoaded, cardName)" in phase
assert phase.index("== previousVersion") < phase.index("GetFrameCount(")
assert phase.count("if (OwnsPhase()") == 2 and "ActionVersion(sprite) == version" in phase
assert state.index("state.ActionVersion++") > state.index("ShouldKeepActiveSpecialAnimation(")
assert "cardName == null && state.CardClip" in state
assert "newCard && !manual" in state and "if (cardName != null" in state
sun = read("Models/Cards/SGC_StonerSunshine")
assert 'TryPlayCardAction(Owner.Creature, "Cast", nameof(SGC_StonerSunshine))' in sun
assert sun.count(".WithNoAttackerAnim()") == 2
print("issue#347: explicit card starts, phase ownership and manual/follow-up protection")
