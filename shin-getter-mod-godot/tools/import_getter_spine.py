"""Build the four issue#313 rigs from the selected 3.8 JSON/atlas exports.

Usage: python tools/import_getter_spine.py path/to/native [--destination DIR]
The editor project is never rewritten. Requires ffmpeg for atlas mip reduction.
"""
import argparse
import hashlib
import json
import math
import re
import subprocess
from pathlib import Path

ACTORS = {"getter_one": "qa25c", "getter_two": "qa24a",
          "getter_three": "qa24b", "shin_getter_dragon": "qa25a"}
MIX = {"rotateMix": "mixRotate", "translateMix": "mixX",
       "scaleMix": "mixScaleX", "shearMix": "mixShearY"}


def rename(frame, mapping):
    for old, new in mapping.items():
        if old in frame:
            frame[new] = frame.pop(old)


def curves(keys, values):
    """3.8 stores a normalized timing curve. 4.2 wants absolute time/value pairs per channel."""
    for i, key in enumerate(keys):
        if not isinstance(key.get("curve"), (float, int)):
            continue
        if i + 1 == len(keys):
            raise ValueError("Bezier on final key")
        end = keys[i + 1]
        start_time = key.get("time", 0)
        duration = end["time"] - start_time
        u, v, w, z = (key.pop(k, d) for k, d in zip(
            ("curve", "c2", "c3", "c4"), (0, 0, 1, 1)))
        points = []
        for start, finish in zip(values(key), values(end)):
            points.extend((start_time + duration*u, start + (finish-start)*v,
                           start_time + duration*w, start + (finish-start)*z))
        key["curve"] = [round(x, 7) for x in points]


def restore_idle_leg(rig, author):
    """issue#329: 3.8 JSON rounds scale to .001, amplified by the nearly straight IK leg."""
    for bone in ("thigh_near", "foot_near"):
        exported = rig["animations"]["idle"]["bones"][bone]["scale"]
        original = author["animations"]["idle"]["bones"][bone]["scale"]
        if len(exported) != len(original):
            raise ValueError(f"getter_two idle key count mismatch: {bone}")
        for key, src in zip(exported, original):
            if ("curve" in src or key.get("curve") not in (None, "stepped")
                    or abs(key.get("time", 0) - src["time"]) > 0.000051
                    or any(abs(key.get(axis, 1) - src[axis]) > 0.000501 for axis in ("x", "y"))):
                raise ValueError(f"getter_two idle source mismatch: {bone} at {src['time']}")
            # The editor marks some equal rounded values stepped. The author keys are linear.
            key.pop("curve", None)
            key.update(x=src["x"], y=src["y"])


def convert(rig, *, divine_form=None):
    assert rig["skeleton"]["spine"] == "3.8.75"
    rig["skeleton"] = {"spine": "4.2.40"}
    for bone in rig["bones"]:
        rename(bone, {"transform": "inherit"})
    for constraint in rig.get("transform", []):
        rename(constraint, MIX)
    for clip in rig["animations"].values():
        for tracks in clip.get("bones", {}).values():
            for kind, keys in tracks.items():
                if kind == "rotate":
                    previous = 0
                    for frame in keys:
                        # Preserve 3.8's shortest arc across the +/-180 seam.
                        angle = frame.pop("angle", 0)
                        if abs(angle-previous) > 180:
                            angle += 360 * round((previous-angle) / 360)
                        frame["value"] = previous = round(angle, 6)
                    curves(keys, lambda f: [f["value"]])
                else:
                    assert kind in ("translate", "scale", "shear")
                    default = int(kind == "scale")
                    curves(keys, lambda f: [f.get("x", default), f.get("y", default)])
        for tracks in clip.get("slots", {}).values():
            assert tracks.keys() <= {"color", "attachment"}
            if "color" in tracks:
                tracks["rgba"] = tracks.pop("color")
                curves(tracks["rgba"], lambda f: [b / 255 for b in bytes.fromhex(f["color"])])
        for keys in clip.get("transform", {}).values():
            for frame in keys:
                rename(frame, MIX)
                assert not isinstance(frame.get("curve"), (int, float))
        for keys in clip.get("ik", {}).values():
            curves(keys, lambda f: [f.get("mix", 1), f.get("softness", 0)])
        if "deform" in clip:
            clip["attachments"] = clip.pop("deform")
            for slots in clip["attachments"].values():
                for attachments in slots.values():
                    for name, keys in attachments.items():
                        for key in keys:
                            assert not isinstance(key.get("curve"), (float, int))
                        attachments[name] = {"deform": keys}
    # The new clip was authored directly on the 4.2 rig. Never run its
    # absolute curves through the 3.8 converter on subsequent exports.
    if divine_form is not None:
        assert "divine_form" not in rig["animations"]
        assert set(divine_form["bones"]) <= {bone["name"] for bone in rig["bones"]}
        rig["animations"]["divine_form"] = divine_form
    return json.dumps(rig, separators=(",", ":"), ensure_ascii=False, allow_nan=False)


def atlas(source, target, actor):
    # The drawings are exported at >2x combat resolution. Halving the atlas
    # pages reduces peak GPU usage by 75%. Skeleton units remain unchanged.
    lines = (source / (actor + ".atlas")).read_text().splitlines()
    for i, line in enumerate(lines):
        if line.endswith(".png"):
            assert Path(line).name == line
            subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(source / line),
                            "-vf", "scale=iw/2:ih/2:flags=area", "-frames:v", "1", str(target / line)], check=True)
        elif re.match(r"^\s*(?:xy|size|orig|offset):", line):
            lines[i] = re.sub(r"\d+", lambda m: str(math.ceil(int(m[0]) / 2)), line)
    (target / (actor + ".atlas.txt")).write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("native", type=Path)
    parser.add_argument("--destination", type=Path,
                        default=Path(__file__).resolve().parents[1] / "animations/combat/shin_getter")
    args = parser.parse_args()
    for name, revision in ACTORS.items():
        source = args.native / revision / name / "export"
        target = args.destination / name
        target.mkdir(parents=True, exist_ok=True)
        original = (source / (name + ".json")).read_bytes()
        rig = json.loads(original)
        if name == "getter_two":
            restore_idle_leg(rig, json.loads((source.parent / "getter_two.json").read_bytes()))
        source_clip = Path(__file__).resolve().parents[2] / "art_sources/characters/shin_getter/forms/getter_one_divine_form/divine_form.json"
        divine_form = json.loads(source_clip.read_text(encoding="utf-8")) if name == "getter_one" else None
        result = convert(rig, divine_form=divine_form)
        (target / (name + ".spjson")).write_text(result, encoding="utf-8", newline="\n")
        atlas(source, target, name)
        print(name, revision, hashlib.sha256(original).hexdigest(), flush=True)


if __name__ == "__main__":
    main()
