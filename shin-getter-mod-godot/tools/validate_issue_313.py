"""Source and direct-load contracts for issue#313. No game or editor required."""
import json
import re
import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RIGS = ROOT / "animations/combat/shin_getter"
SHARED = "attack block cast combo_attack dash death getter_beam idle".split()
PER_FORM = {
    "getter_one": "flash_cross getter_tomahawk star_slash star_slash_combat stoner_sunshine divine_form",
    "getter_two": "claw_slash drill_missile plasma_drill_hurricane",
    "getter_three": "daisetsuzan grapple missile_storm shoulder_missile",
    "shin_getter_dragon": ("cyclone dash_v2 drill_attack drill_missile flash_cross getter_tomahawk "
                           "shining_spark shining_spark_combat star_slash star_slash_combat stoner_sunshine thunder"),
}
TRIGGERS = {
    "getter_beam": {"release": .48, "end": .88},
    "getter_tomahawk": {"release": .4, "hit": .7},
    "flash_cross": {"cut": .36},
    "combo_attack": {"hit_a": .31, "hit_b": .57},
    "grapple": {"squeeze": .8},
    "evolve_dragon": {"evolve_arrive": 2.4},
    "thunder": {"art111_release": .8833},
    "shining_spark_combat": {"hold": 1.9, "hit": 2.18, "recover": 2.26},
    "plasma_drill_hurricane": {"art107_hit": 1.8},
    "daisetsuzan": {"art078_slam": 1.91},
}


def check(rig, actor):
    assert rig["skeleton"]["spine"].startswith("4.2.")
    assert "socket_beam" in {b["name"] for b in rig["bones"]}
    expected = set(SHARED + PER_FORM[actor].split())
    dragon = actor == "shin_getter_dragon"
    rays = {"saint_dragon_roar", "getter_will", "getter_ray_overflow", "getter_nova"}
    if dragon or actor == "getter_one":
        expected.update(rays)
    if actor == "getter_one":
        expected.update("divine_" + name for name in rays)
    if not dragon:
        expected.update(["fusion", "separation", "evolve_dragon"])
    assert set(rig["animations"]) == expected, actor
    for name, clip in rig["animations"].items():
        assert clip.get("bones"), (actor, name)
        events = [(v["name"], v.get("time", 0)) for v in clip.get("events", [])]
        for event, time in TRIGGERS.get(name, {}).items():
            assert events.count((event, time)) == 1, (actor, name, event)
        if name == "star_slash_combat":
            assert ("hold", 1.05 if dragon else .9) in events
            assert ("hit", 1.2833 if dragon else 1.2333) in events


def check_review(source):
    state, core, extra, thunder, rig = source
    assert "newCard: cardName != null" in state
    assert "if (newCard && !manual) return false;" in state
    assert "cardName == null && state.CardClip" in state
    assert "ReferenceEquals(NCombatRoom.Instance, room)" in core
    assert "ReferenceEquals(room!.GetCreatureNode(entity), node)" in core
    assert "GodotObject.IsInstanceValid(node) && node.IsInsideTree() && !node.IsQueuedForDeletion()" in core
    axe = core.split("Task PlayTomahawk(", 1)[1].split("public static Node2D", 1)[0]
    guard = "if (!IsCurrentTarget(room, target, targetNode)) return;"
    assert len(axe.split("await Cmd.Wait(0.18f);")) == 3
    for tail in axe.split("await Cmd.Wait(0.18f);")[1:]:
        assert tail.strip().startswith(guard)
    grapple = extra.split("Task PlayGrappleVines(", 1)[1]
    assert grapple.split("await Cmd.Wait(0.45f);", 1)[1].strip().startswith(guard)
    assert 'voiceDurationSeconds * 3f / 5f : 0f' in thunder
    assert thunder.index("ChargeThunder(") < thunder.index("if (lead > 0f) await Cmd.Wait(lead)") < thunder.index("PlayThunderField(")
    assert core.index("ReleaseThunder(") < core.index("CreateFullscreenThunderNet(size)")
    assert "ThunderRelease / lead" in rig and "ThunderRelease = 0.8833f" in rig
    assert 'GetAnimationSpeed("thunder") * ThunderRelease' in rig
    assert '"thunder" when _thunderReleased' in rig


def main():
    pages, clips, uids = 0, 0, set()
    for actor in PER_FORM:
        folder = RIGS / actor
        rig = json.loads((folder / f"{actor}.spjson").read_text(encoding="utf-8"))
        check(rig, actor)
        clips += len(rig["animations"])
        atlas = (folder / f"{actor}.atlas.txt").read_text(encoding="utf-8")
        names = re.findall(r"^([^/\\\n]+\.png)\nsize: (\d+),(\d+)", atlas, re.M)
        assert {f.name for f in folder.glob("*.png")} == {n for n, _, _ in names}
        for name, width, height in names:
            with (folder / name).open("rb") as image:
                assert struct.unpack(">II", image.read(24)[16:24]) == (int(width), int(height))
            meta = (folder / (name + ".import")).read_text()
            assert 'source_file="res://' + (folder / name).relative_to(ROOT).as_posix() + '"' in meta
            uids.add(re.search(r'uid="([^"]+)"', meta)[1])
            pages += 1
        for remove in ["socket", "clip", "event", "version"]:
            bad = dict(rig)
            if remove == "socket":
                bad["bones"] = [v for v in rig["bones"] if v["name"] != "socket_beam"]
            if remove == "clip":
                bad["animations"] = {k: v for k, v in rig["animations"].items() if k != "death"}
            if remove == "event":
                bad["animations"] = dict(rig["animations"], getter_beam=dict(rig["animations"]["getter_beam"], events=[]))
            if remove == "version":
                bad["skeleton"] = {"spine": "3.8.75"}
            try:
                check(bad, actor)
            except AssertionError:
                continue
            raise AssertionError("Accepted invalid " + remove)
    assert clips == 65 + 12 + 1 and pages == len(uids) == 47
    combat = ROOT / "src/Nodes/Combat"
    driver = (combat / "NShinGetterSpine.cs").read_text(encoding="utf-8")
    assert "DamageCmd" not in driver and "Rng." not in driver and "RestorePixels();" in driver
    for name in re.findall(r'"(SGC_\w+)"', driver):
        assert (ROOT / f"src/Models/Cards/{name}.cs").is_file(), name
    for name in ("get_global_bone_transform", "socket_beam", "update_skeleton", "set_track_time", "SfxCmd.Play"):
        assert name in driver
    for path in ("NShinGetterShiningSparkSequence.cs", "NShinGetterStarSlashSequence.cs"):
        text = (combat / path).read_text(encoding="utf-8")
        assert "NShinGetterSpine.Seek" in text and "NShinGetterSpine.IsRendering" in text
    nodes = ROOT / "src/Nodes"
    review = [f.read_text(encoding="utf-8") for f in (
        combat / "NShinGetterSpriteAnimationStateMachine.cs",
        nodes / "Vfx/ShinGetterCombatVfx.cs",
        nodes / "Vfx/ShinGetterCombatVfx.Extra.cs",
        ROOT / "src/Models/Cards/SGC_PoseidonThunder.cs",
        combat / "NShinGetterSpine.cs")]
    check_review(review)
    mutants = [(0, "newCard: cardName != null"), (0, "newCard && !manual"),
               (0, "cardName == null && state.CardClip"), (1, "ReferenceEquals(NCombatRoom.Instance, room)"),
               (1, "ReferenceEquals(room!.GetCreatureNode(entity), node)"), (1, "!node.IsQueuedForDeletion()"),
               (1, "if (!IsCurrentTarget(room, target, targetNode)) return;"),
               (2, "if (!IsCurrentTarget(room, target, targetNode)) return;"),
               (3, "voiceDurationSeconds * 3f / 5f : 0f"), (4, "ThunderRelease / lead"),
               (4, "ThunderRelease = 0.8833f"), (4, '"thunder" when _thunderReleased')]
    for index, token in mutants:
        changed = review.copy()
        changed[index] = changed[index].replace(token, "removed")
        try:
            check_review(changed)
        except AssertionError:
            continue
        raise AssertionError("Accepted mutation " + token)
    print("issue#313 PASS: 4 rigs, 65 original + 12 issue#343 + 1 Divine Form clips, 47 pages, 16 resource and 12 review mutations rejected. Static only.")


if __name__ == "__main__":
    main()
