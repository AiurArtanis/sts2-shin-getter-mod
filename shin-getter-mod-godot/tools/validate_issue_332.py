"""Check cue lifetime across events, plus simultaneous kill eligibility."""
from pathlib import Path

src = Path(__file__).resolve().parents[1] / "src"
voice = (src / "Audio/ShinGetterVoiceService.cs").read_text(encoding="utf-8-sig")
patch = (src / "Patches/ShinGetterCombatStartVoicePatch.cs").read_text(encoding="utf-8-sig")
assert "nameof(CombatRoom.Exit)" in patch and "StopCombatEventVoices" in patch
assert "nameof(CreatureCmd.Damage)" in patch and "typeof(decimal)" in patch
assert '"MoveNext"' not in patch and "Transpiler(" not in patch
assert "typeof(IEnumerable<" in patch and "typeof(CardPlay)" in patch
assert "CombatVoiceBatches.Kills.Value = __state" in patch
assert "CombatVoiceBatches.Kills.Value = new" in patch
assert "CombatVoiceBatches.Kills.Value" in voice


def ordered(body, *needles):
    for needle in needles:
        body = body.split(needle, 1)[1]


summon = voice.split("void OnEnemySummoned", 1)[1].split("void OnAfterDamageGiven", 1)[0]
kill = voice.split("void OnAfterDamageGiven", 1)[1].split("void OnAfterCurrentHpChanged", 1)[0]
ordered(summon, "CombatSide.Enemy", "IsInProgress", "IsEventVoiceBusy(", "TryPlayOneTime(")
ordered(kill, "dealer != player.Creature", "WasTargetKilled", "enemy.IsAlive", "Contains(player)",
        "TryQueueRandomOneTimeAfterCurrentVoice(player, pool)", "batch?.Add(player)")
assert "state.PendingKillVoiceLines.Clear()" in voice
assert "AsyncLocal<HashSet<Player>?>" in voice
queue = voice.split("private static bool TryQueueRandomOneTimeAfterCurrentVoice", 1)[1]
ordered(queue, "VoiceLine selected", "IsEventVoiceBusy(state, cue)", "TryClaimVoiceCue(",
        "PendingKillVoiceLines.Enqueue(selected)")
busy = voice.split("private static bool IsEventVoiceBusy(", 1)[1].split("\n    }", 1)[0]
assert "state.EventCue == cue" in busy and ".Playing" in busy
assert "PendingKillVoiceLines.Any" in busy and "line.Cue == cue" in busy
audio = voice.split("private static bool TryPlayVoiceAudio(", 1)[1].split("private static bool HasActiveDamage", 1)[0]
ordered(audio, "state.EventPlayer = audioPlayer", "audioPlayer.TreeExiting +=", "ReleaseEventPlayer(",
        "audioPlayer.Finished +=", "ReleaseEventPlayer(", "TryStartNextQueuedKillVoice(")
assert "state.EventPlayer != audioPlayer" in voice
assert "state.EventPlayer = null;" in voice.split("private static void StopAllVoiceAudio(", 1)[1].split("private static void PlaySubtitle", 1)[0]
assert "CombatVoiceBatches.Summons" not in voice
print("issue#332: suppress live or queued duplicates by owner and cue; release on finish/stop/exit")
