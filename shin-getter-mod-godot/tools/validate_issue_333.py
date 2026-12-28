"""issue#333. Static contract for the two existing Spine flights and the single-ball fallback."""
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RIG = (ROOT / "src/Nodes/Combat/NShinGetterSpine.cs").read_text(encoding="utf8")
VFX = (ROOT / "src/Nodes/Vfx/ShinGetterCombatVfx.cs").read_text(encoding="utf8")


def check_flight(actor):
    data = json.loads((ROOT / f"animations/combat/shin_getter/{actor}/{actor}.spjson").read_text(encoding="utf8"))
    bones = {b["name"]: b.get("parent") for b in data["bones"]}
    assert bones["art070_orbit"] == "root"
    for child in ("sun", "glow", "flames", "arcs", "stream", "shock"):
        assert bones["art070_" + child] == "art070_orbit"
    keys = data["animations"]["stoner_sunshine"]["bones"]["art070_orbit"]["translate"]
    path = [k for k in keys if 3.4048 <= k["time"]]
    assert path[0]["time"] == 3.4048
    assert f'new Vector2({path[0]["x"]}f, {path[0]["y"]}f)' in RIG
    for a, b in zip(path, path[1:]):
        assert b["x"] >= a["x"]
        if b["time"] >= 3.8372:
            progress = (3.8372 - a["time"]) / (b["time"] - a["time"])
            end_x = round(a["x"] + progress * (b["x"] - a["x"]), 3)
            assert f", {end_x}f)" in RIG
            return
    raise AssertionError("missing impact key")


def main():
    for actor in ("getter_one", "shin_getter_dragon"):
        check_flight(actor)
    aim = VFX.split("Vector2? SunshineDestination(")[1].split("public static async Task PlayEnergyBall")[0]
    for token in ("combat.ContainsCreature(target)", "!target.IsAlive", "!target.IsHittable", "node.Hitbox.GetGlobalTransform()",
                  "node.Hitbox.Size * 0.5f", "count == 0 ? null : sum / count", "GetPower<SurroundedPower>()?.Facing"):
        assert token in aim, token
    for side in ("Left", "Right"):
        assert f"Direction.{side} && target.HasPower<BackAttack{side}Power>()" in aim
    play = VFX.split("async Task PlayStonerSunshine(")[1].split("await Cmd.Wait(flightDurationSeconds);")[0]
    before, fallback = play.split("// Sprite-sheet fallback only:")
    assert "TryAimSunshine(ownerNode" in before and "await Cmd.Wait(totalDuration * impactFrame / frameCount);" in before
    assert "return;" in before.split("await Cmd.Wait")[1] and "CreateSolarEnergyBall()" not in before
    assert fallback.count("CreateSolarEnergyBall()") == 1
    for token in ('"before_world_transforms_change"', '"art070_orbit"', "driver._sunshineAim = null;",
                  "_rig!.ToGlobal(", "_rig!.ToLocal(", "_length * 71f / 90f", 'Call("set_y", -local.Y)'):
        assert token in RIG, token
    print("issue#333 PASS: both orbit hierarchies, launch and impact keys, targeting and fallback. Static only.")


if __name__ == "__main__":
    main()
