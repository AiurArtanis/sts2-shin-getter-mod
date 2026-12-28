"""Check event boundaries and eligibility before claiming summon / kill voices."""
from pathlib import Path

src = Path(__file__).resolve().parents[1] / "src"
voice = (src / "Audio/ShinGetterVoiceService.cs").read_text(encoding="utf-8-sig")
patch = (src / "Patches/ShinGetterCombatStartVoicePatch.cs").read_text(encoding="utf-8-sig")
assert "nameof(MonsterModel.PerformMove)" in patch
assert "nameof(CreatureCmd.Damage)" in patch and "typeof(decimal)" in patch
assert '"MoveNext"' not in patch and "Transpiler(" not in patch
assert "typeof(IEnumerable<" in patch and "typeof(CardPlay)" in patch
for name in ("Summons", "Kills"):
    assert f"CombatVoiceBatches.{name}.Value = __state" in patch
    assert f"CombatVoiceBatches.{name}.Value = new" in patch
    assert f"CombatVoiceBatches.{name}.Value" in voice


def ordered(body, *needles):
    for needle in needles:
        body = body.split(needle, 1)[1]


summon = voice.split("void OnEnemySummoned", 1)[1].split("void OnAfterDamageGiven", 1)[0]
kill = voice.split("void OnAfterDamageGiven", 1)[1].split("void OnAfterCurrentHpChanged", 1)[0]
ordered(summon, "CombatSide.Enemy", "IsInProgress", "Contains(", "TryPlayOneTime(", "batch?.Add(")
ordered(kill, "dealer != player.Creature", "WasTargetKilled", "enemy.IsAlive", "Contains(player)",
        "TryQueueRandomOneTimeAfterCurrentVoice(player, pool)", "batch?.Add(player)")
assert "state.PendingKillVoiceLines.Clear()" in voice
assert "AsyncLocal<HashSet<ICombatState>?>" in voice and "AsyncLocal<HashSet<Player>?>" in voice
print("issue#332: per-move summons and per-settlement kills; claim only after eligibility")
