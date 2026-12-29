"""Check cue lifetime across events, plus simultaneous kill eligibility."""
from pathlib import Path

src = Path(__file__).resolve().parents[1] / "src"
voice = (src / "Audio/ShinGetterVoiceService.cs").read_text(encoding="utf-8-sig")
patch = (src / "Patches/ShinGetterCombatStartVoicePatch.cs").read_text(encoding="utf-8-sig")
assert "nameof(CombatRoom.Exit)" in patch and "StopCombatEventVoices" in patch
assert "nameof(CreatureCmd.Damage)" not in patch and "ShinGetterKillVoiceBatchPatch" not in patch
assert '"MoveNext"' not in patch and "Transpiler(" not in patch
assert "CombatVoiceBatches.Kills" not in patch + voice


def ordered(body, *needles):
    for needle in needles:
        body = body.split(needle, 1)[1]


summon = voice.split("void OnEnemySummoned", 1)[1].split("void OnAfterDamageGiven", 1)[0]
kill = voice.split("void OnAfterDamageGiven", 1)[1].split("void OnAfterCurrentHpChanged", 1)[0]
ordered(summon, "CombatSide.Enemy", "IsInProgress", "IsEventVoiceBusy(", "TryPlayOneTime(")
ordered(kill, "dealer != player.Creature", "WasTargetKilled", "enemy.IsAlive", "GetKillVoicePool(player)",
        "TryQueueRandomOneTimeAfterCurrentVoice(player, pool)")
# Same Damage can await between receipts. Neither a completed 022 nor a live
# 022 followed by 023 justifies excluding the player from the rest of the batch.
assert "Contains(player)" not in kill and "batch" not in kill.lower()
assert "state.PendingKillVoiceLines.Clear()" in voice
queue = voice.split("private static bool TryQueueRandomOneTimeAfterCurrentVoice", 1)[1].split(
    "private static void TryStartNextQueuedKillVoice", 1)[0]
assert queue.count("Random.Shared.Next(") == 1 and queue.count("IsEventVoiceBusy(") == 1
ordered(queue, "VoiceLine selected", "PlaybackStates.GetOrCreateValue(player)",
        "IsEventVoiceBusy(state, cue)", "TryClaimVoiceCue(", "return false",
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
