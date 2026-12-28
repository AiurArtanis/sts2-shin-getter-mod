"""Check the cold attack path and the independent Getter Missile lead-in."""
from pathlib import Path

src = Path(__file__).resolve().parents[1] / "src"


def read(path):
    return (src / path).read_text(encoding="utf-8-sig")


sequence = read("Nodes/Combat/NShinGetterSpriteSequence.cs")
startup = sequence.split("[] StartupPreloadSources =", 1)[1].split("};", 1)[0]
assert "(GetterThreeAttackFrameDirectory, GetterThreeAttackMaxFrames)" in startup
assert "GetStartupPreloadResourcePaths()" in read("Models/Characters/ShinGetter.cs")
assert "(AttackAnimationName, GetterThreeAttackFrameDirectory, GetterThreeAttackMaxFrames, AttackFramesPerSecond)" in sequence
assert '("SGC_GetterMissile", "GetterThree") => "missile_storm"' in read("Nodes/Combat/NShinGetterSpine.cs")
assert '"missile_storm" => 1.4833f / 0.75f' in read("Nodes/Combat/NShinGetterSpriteAnimationStateMachine.cs")
assert "await PlayAcceleratedFollowupAnimation()" in read("Models/Cards/SGC_GetterMissile.cs")
print("issue#330: third form attack sheet preloaded; salvo and accelerated follow-ups retained")
