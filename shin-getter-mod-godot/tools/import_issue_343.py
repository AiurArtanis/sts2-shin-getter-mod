"""Check the selected offline handoff against the game. After import_getter_spine,
run this tool with the reviewed ART-343/review.json and --write to add the tracks.
"""
import argparse
from hashlib import sha256
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RIGS = ROOT / "animations/combat/shin_getter"
CARDS = ("saint_dragon_roar", "getter_will", "getter_ray_overflow", "getter_nova")
ACTORS = {"one": "getter_one", "dragon": "shin_getter_dragon", "divine": "getter_one"}
REVIEW = "15159c1ecdd79abcecd353482a94f0fff50cf8e76185c86cd400b1316c580316"


def checked(path, digest):
    data = path.read_bytes()
    if sha256(data).hexdigest() != digest:
        raise ValueError(f"Unexpected source: {path}")
    return data


def merge(target, extra):
    for name, value in extra.items():
        if target.setdefault(name, value) != value:
            raise ValueError(f"Existing entry would be overwritten: {name}")


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("review", type=Path)
    cli.add_argument("--write", action="store_true")
    args = cli.parse_args()
    review = json.loads(checked(args.review, REVIEW))
    roots = {key: Path(value) for key, value in review["roots"].items()}

    def read(ref):
        return json.loads(checked(roots[f"R{ref['v']}"] / ref["path"], ref["sha256"]))

    def resource(version, name):
        return checked(roots[version] / name, review["sources_sha256"][version][name])

    out = {}
    for filename in ("rays.spjson", "rays.atlas.txt", "rays.png", "nova.spjson"):
        out[RIGS / "card_rays" / filename] = resource(
            "R6" if filename == "nova.spjson" else "R1", "runtime/fx/" + filename)

    for voice, cue in (("020", "getter_ray_surge"), ("021", "getter_shine")):
        path = ROOT / f"audio/sfx/characters/shin_getter/voices/ryoma_{cue}.wav"
        if path.read_bytes() != resource("R1", f"inputs/voice/{voice}.wav"):
            raise ValueError(path)

    rigs = {}
    for shape, actor in ACTORS.items():
        item = review["rigs"][shape]
        reference = read(item["rig"])
        if shape != "divine":
            path = RIGS / actor
            atlas = actor + ".atlas.txt"
            if (path / atlas).read_bytes() != resource("R1", f"runtime/{shape}/{atlas}"):
                raise ValueError(atlas)
            for image in path.glob("*.png"):
                if image.read_bytes() != (roots["R1"] / "runtime" / shape / image.name).read_bytes():
                    raise ValueError(image)
            rig = rigs[actor] = json.loads((path / (actor + ".spjson")).read_bytes())
            skin = rig["skins"][0]["attachments"]
            delta = read(item["delta"])
            if sum(map(len, delta.values())) != item["attachments"]:
                raise ValueError(shape)
            for slot, attachments in delta.items():
                merge(skin[slot], attachments)
            if rig["skins"] != reference["skins"]:
                raise ValueError(f"Unexpected skin delta for {shape}")

        # Divine uses GetterOne's atlas, not its charge, grip or motion.
        rig = rigs[actor]
        prefix = "divine_" if shape == "divine" else ""
        for name in CARDS:
            row, = (r for r in review["checked_outputs"] if r["shape"] == shape and r["card"] == name)
            track = read(row["clip"])[name]
            if track != reference["animations"][name]:
                raise ValueError(f"Review mismatch: {shape}/{name}")
            merge(rig["animations"], {prefix + name: track})
            print(shape, name, f"R{row['revision']}", f"FX R{row['fx']}")
    for actor, rig in rigs.items():
        out[RIGS / actor / (actor + ".spjson")] = json.dumps(
            rig, separators=(",", ":"), ensure_ascii=False).encode()
    for path, data in out.items():
        if args.write:
            path.parent.mkdir(exist_ok=True)
            path.write_bytes(data)
        if path.read_bytes() != data:
            raise ValueError(f"Run with --write to import {path}")


if __name__ == "__main__":
    main()
