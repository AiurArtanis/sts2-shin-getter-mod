"""Only native follow-up attacks can spend a queued accelerator."""
from pathlib import Path

src = Path(__file__).resolve().parents[1] / "src"
card = (src / "Models/Cards/ShinGetterCardBase.cs").read_text(encoding="utf-8-sig")
visuals = (src / "Nodes/Combat/NShinGetterStaticVisuals.cs").read_text(encoding="utf-8-sig")
state = (src / "Nodes/Combat/NShinGetterSpriteAnimationStateMachine.cs").read_text(encoding="utf-8-sig")

assert card.count("QueueFollowupSpeed(this, AcceleratedFollowupSpeedScale)") == 2
assert "QueueNextActionSpeed(creature, ActionAnimationSpeedScale)" in card
after = card.split("override Task AfterAttack(", 1)[1].split("\n    }", 1)[0]
assert "ReferenceEquals(command.ModelSource, this)" in after
assert "ClearFollowupSpeed(this)" in after
assert "GetCreatureNode(source.Owner.Creature)" in visuals
assert "ClearFollowupSpeed(form.Sprite, source)" in visuals
assert "ReferenceEquals(state.FollowupSource, source)" in state
assert 'cardName == null && trigger == "Attack"' in state
assert "state.FollowupSource = null;" in state
assert "state.NextActionSpeedScale = 1f;" in state
assert "state.FollowupSource" not in state.split("private static void PlayIdle(", 1)[1]
print("issue#348: follow-up acceleration scoped to source, sprite and attack")
