"""Offline checks for Dragon Shining (018) and Spark (019), independent of 017."""
from pathlib import Path
from validate_b130_core import block, ordered, read
from validate_b130_feedback import subtitle_contract
from validate_b130_subtitle_pause import source_contract as pause_contract

ROOT = Path(__file__).resolve().parents[1] / "src"
VOICE = read(ROOT / "Audio/ShinGetterVoiceService.cs")
FOLLOW = read(ROOT / "Nodes/Vfx/NShinGetterSparkSubtitleFollower.cs")
LAYOUT = read(ROOT / "Nodes/Vfx/ShinGetterDragonSparkLayout.cs")


def check(voice, follower, layout):
    intro = block(voice, "internal static async Task PlayShiningSparkIntro(")
    release = block(voice, "internal static async Task PlayShiningSparkFollowUp(")
    bind = "NShinGetterSparkSubtitleFollower.BindDragonCast("
    assert voice.count(bind) == 2
    ordered(intro, ["if (!TryPlayOneTime(player, Lines[ShinGetterVoiceCue.ShiningSpark]",
                    "return;", bind + "state.CurrentSubtitle, player.Creature, release: false);",
                    "await Cmd.Wait(durationSeconds);"], "Bind only the actual Shining bubble")
    ordered(release, ["if (!state.ShouldPlayShiningSparkFollowUp)", "var fading = state.CurrentSubtitle;",
                      "if (TryPlayLine(player, Lines[ShinGetterVoiceCue.SparkFollowUp]",
                      bind + "state.CurrentSubtitle, player.Creature, release: true, fading);",
                      "await Cmd.Wait(durationSeconds);"], "Spark takes the new bubble and avoids Shining")
    ordered(block(voice, "private static void PlaySubtitle("),
            ["StopCurrentSubtitle(state);", "TalkCmd.Play(", "if (subtitle == null)",
             'localizationKey is "SHIN_GETTER.voice.shining" or "SHIN_GETTER.voice.spark"',
             "NShinGetterSparkSubtitleFollower.Attach(", 'enlarge: localizationKey == "SHIN_GETTER.voice.spark"',
             "state.CurrentSubtitle = subtitle;"], "Native replacement and per-player voice timing")
    for item in ("!owner.HasPower<SGP_ShinForm>()", "speaker?.Entity != owner",
                 'follower._sprite.Name != "ShinDragon"', "follower._owner != owner",
                 "dragonIntro: true", "old._sprite == follower._sprite && old._owner == owner",
                 "!_dragon.Owns(_owner)", "_fading._drawn", "PointCompact(", "DragonEntry()"):
        assert item in follower, item
    for item in ("IsCurrentRoom(room)", "GetCreatureNode(owner)", '("Visuals/ShinDragon") == actor',
                 "NShinGetterSpine.SunshineSpeaker(actor)", "^ actor.FlipH", "SparkBounds(",
                 "rect.Grow(16f).Intersects(_occupied)", "ShinGetterSubtitleLayout.Fits(",
                 "_shadow.FlipH = _bubble.FlipH", "_shadow.FlipV = _bubble.FlipV",
                 "NShinGetterSunshineSubtitle.TailAngle(", "Fits(after, body, view, gap)",
                 "start + direction * 15f"):
        assert item in layout, item
    for item in ("actor.Position =", "actor.Frame =", "root.Scale =", "text.Rotation =",
                 "Cmd.Wait(", "AnimOut(", "CreateTween(", "TalkCmd.Play("):
        assert item not in layout, item
    subtitle_contract(follower)
    pause_contract(follower)


if __name__ == "__main__":
    check(VOICE, FOLLOW, LAYOUT)
    examples = [
        (0, "release: false);"), (0, "release: true, fading);"),
        (1, "!owner.HasPower<SGP_ShinForm>()"), (1, "dragonIntro: true"),
        (1, "old._sprite == follower._sprite"), (1, "!_dragon.Owns(_owner)"),
        (1, "RenderingServer.FramePreDraw -= OnFramePreDraw;"),
        (2, "IsCurrentRoom(room)"), (2, "NShinGetterSpine.SunshineSpeaker(actor)"),
        (2, "^ actor.FlipH"), (2, "rect.Grow(16f).Intersects(_occupied)"),
        (2, "NShinGetterSunshineSubtitle.TailAngle("), (2, "_shadow.FlipV = "),
        (2, "Fits(after, body, view, gap)"), (2, "start + direction * 15f"),
    ]
    for index, fragment in examples:
        sources = [VOICE, FOLLOW, LAYOUT]
        assert fragment in sources[index], fragment
        sources[index] = sources[index].replace(fragment, "", 1)
        try:
            check(*sources)
        except AssertionError:
            continue
        raise AssertionError("Missed mutation: " + fragment)
    print(f"issue#346 PASS: both voice stages, Dragon scope, pose, placement, cleanup and pause, "
          f"{len(examples)} rejected source mutations. Static only.")
