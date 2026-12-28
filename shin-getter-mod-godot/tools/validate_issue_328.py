"""Guard the actual-result voice path and non-interrupting hit reaction."""
from pathlib import Path
import json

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
visuals = read("Nodes/Combat/NShinGetterStaticVisuals.cs")
assert "ReactToDamage(target)" in voice and "ReactToDamage(form.Sprite" in visuals
reaction = state.split("void ReactToDamage(", 1)[1].split("internal static bool IsKeepingAttack", 1)[0]
assert "state.NativeHitStarted" in reaction and "state.NativeHitStarted = false" in reaction
assert 'TryPlay(sprite, "Hit", ensureLoaded, fromDamageResult: true)' in reaction
assert 'if (cardName != null || trigger == "Hit") sprite.SetFrameAndProgress(0, 0f);' in state
assert 'state.NativeHitStarted = trigger == "Hit" && !fromDamageResult' in state
assert state.index("var pending =") < state.index("ensureIdle?.Invoke(sprite)")
assert 'TryPlay(sprite, "Hit", pending, fromDamageResult: true)' in state
assert '"Hit" => NShinGetterSpriteSequence.BlockAnimationName' in state
assert "NShinGetterSpine.Begin(sprite)" in state
for actor in ("getter_one", "getter_two", "getter_three", "shin_getter_dragon"):
    path = src.parent / "animations/combat/shin_getter" / actor / (actor + ".spjson")
    assert json.loads(path.read_text(encoding="utf-8-sig"))["animations"]["block"]["bones"]
print("issue#328: receiver-bound real results, per-attack zero-loss response and protected hit")
