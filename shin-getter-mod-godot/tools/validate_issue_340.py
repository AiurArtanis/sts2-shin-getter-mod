"""issue#340: local native speech owner, authored head/charge coverage and tail contract."""
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
VOICE = (ROOT / "src/Audio/ShinGetterVoiceService.cs").read_text(encoding="utf8")
RIG = (ROOT / "src/Nodes/Combat/NShinGetterSpine.cs").read_text(encoding="utf8")
FOLLOW = (ROOT / "src/Nodes/Vfx/NShinGetterSunshineSubtitle.cs").read_text(encoding="utf8")
SCENE = (ROOT / "scenes/creature_visuals/shin_getter.tscn").read_text(encoding="utf8")


def check_owner(voice, follower):
    key = 'else if (localizationKey == "SHIN_GETTER.voice.stonerSunshine")'
    subtitle = voice.split("private static void PlaySubtitle(")[1].split("private static async Task HideSubtitle")[0]
    assert voice.count("NShinGetterSunshineSubtitle.Attach(") == 1
    assert subtitle.index("TalkCmd.Play(") < subtitle.index(key) < subtitle.index("state.CurrentSubtitle = subtitle;")
    assert subtitle.split(key)[1].strip().startswith(
        "NShinGetterSunshineSubtitle.Attach(subtitle, player.Creature, () => state.CurrentSubtitle == subtitle);")
    for token in ('room?.GetCreatureNode(owner)', '_room.GetCreatureNode(_owner) != _speaker',
                  'subtitle.AddChild(', '!_current()', 'IsCurrentRoom(_room)', 'FramePreDraw += Layout',
                  'FramePreDraw -= Layout', 'IsActuallyVisible(_actor)', 'NShinGetterSpine.SunshineSpeaker(_actor)',
                  'GetVisibleRect()', 'GetGlobalTransformWithCanvas()', '^ _actor.FlipH',
                  'Bounds(_text).Merge(Bounds(_bubble)).Merge(Bounds(_shadow))',
                  '_shadow.FlipH = _bubble.FlipH', '_shadow.FlipV = _bubble.FlipV',
                  '_bubble.Rotation = TailAngle(', 'ray.AngleTo(target) - offset'):
        assert token in follower, token
    for token in ("TalkCmd.Play(", "AnimOut(", "CreateTween(", "Cmd.Wait(", "_text.Rotation", "_actor.Position ="):
        assert token not in follower, token


def check_rig(host, actor, reach):
    data = json.loads((ROOT / f"animations/combat/shin_getter/{actor}/{actor}.spjson").read_text(encoding="utf8"))
    bones = data["animations"]["stoner_sunshine"]["bones"]
    assert "head" in bones and 'Call("get_global_bone_transform", "head")' in RIG
    assert f'"{host}"' in FOLLOW
    pose = SCENE.split(f'[node name="{host}"')[1].split("[node")[0]
    origin = float(re.search(r"position = Vector2\(([-.\d]+),", pose)[1])
    scale = float(re.search(r"scale = Vector2\(([\d.]+),", pose)[1])
    rig = RIG.split(f'"{host}" => ("{actor}", ')[1].splitlines()[0]
    factor = float(rig.split("f,")[0])
    feet = float(rig.split("new Vector2(")[1].split("f,")[0])
    xs = [origin + scale * (feet + key["x"] * factor)
          for key in bones["art070_orbit"]["translate"] if key["time"] <= 3.4048]
    assert min(xs) > -190 and max(xs) <= 380 * reach, (actor, min(xs), max(xs))


if __name__ == "__main__":
    check_owner(VOICE, FOLLOW)
    dragon, one = map(float, re.search(r"body.Size.X \* \(dragon \? ([\d.]+)f : ([\d.]+)f\)", FOLLOW).groups())
    check_rig("GetterOne", "getter_one", one)
    check_rig("ShinDragon", "shin_getter_dragon", dragon)
    for bad in ("!_current()", "_room.GetCreatureNode(_owner) != _speaker", "^ _actor.FlipH",
                "FramePreDraw -= Layout", "_shadow.FlipH = ", " - offset", ".Merge(Bounds(_shadow))"):
        try:
            check_owner(VOICE, FOLLOW.replace(bad, ""))
        except AssertionError:
            continue
        raise AssertionError(f"unexpectedly accepted mutation: {bad}")
    print("issue#340 PASS: scoped line 017, 2 authored head/charge paths, 7 rejected mutations. Static only.")
