"""Guard the actual-result voice path and non-interrupting hit reaction."""
from pathlib import Path

src = Path(__file__).resolve().parents[1] / "src"


def read(path):
    return (src / path).read_text(encoding="utf-8-sig")


voice = read("Audio/ShinGetterVoiceService.cs")
patch = read("Patches/ShinGetterCombatStartVoicePatch.cs")
assert "nameof(AttackCommand.Execute)" in patch and "Incoming.Value = __state" in patch
assert "SGP_Ki" not in voice
for relic in ("SGR_GetterFurnace", "SGR_EmperorsFragment"):
    assert "OnAfterAttack(Owner, command)" in read(f"Models/Relics/{relic}.cs")
scope = voice.split("void OnAfterAttack(", 1)[1].split("private static bool TryHandleLowHp", 1)[0]
assert "command.Results" in scope and "result.Receiver != player.Creature" in scope
assert scope.index("result.UnblockedDamage > 0") < scope.index("PlayNoHpLoss(player)")
assert "StopNoHpLoss(state)" in voice and "GetNoHpLossVoiceCue(player)" in voice
assert "ValueProp.SkipHurtAnim" in voice
state = read("Nodes/Combat/NShinGetterSpriteAnimationStateMachine.cs")
assert "IsKeepingAttack(sprite)" in state and "PendingHit" in state
assert 'TryPlay(sprite, "Hit",' in state and "sprite.IsVisibleInTree()" in state
print("issue#328: receiver-bound real results, per-attack zero-loss response and protected hit")
