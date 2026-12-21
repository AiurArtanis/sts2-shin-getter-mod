"""Check formation geometry, layering and 12-second loop boundaries off engine."""
import hashlib
import json
import math
from pathlib import Path
from xml.etree import ElementTree

root = Path(__file__).resolve().parents[1]
folder = root / "animations/character_select/shin_getter"
plan = json.loads((folder / "formation.json").read_text())
assert hashlib.sha256((folder / "formation.png").read_bytes()).hexdigest() == (
    "a59fbbd66955917b37026b6f89fbef8e0ce18bcd6d0bd5f3845d2ac2dda024e3")
assert hashlib.sha256((folder / "vortex.png").read_bytes()).hexdigest() == (
    "fcc8463574524c4fa04d84f0b765a4b732ce04ac04555fc74cd9d7506baea084")
axe = ElementTree.parse(folder / "tomahawk.svg").getroot()
ax, ay, aw, ah = map(int, axe.attrib["viewBox"].split())
assert (ax, ay, aw, ah) == (610, -140, 660, 430)
assert (int(axe.attrib["width"]), int(axe.attrib["height"])) == (aw, ah)
shaft = axe.find("{*}g")
lower = shaft.find("{*}g[@id='lower']")
upper = shaft.find("{*}g[@id='upper']")
assert lower is not None and upper is not None, "Tomahawk needs both blades"
assert lower.attrib == {"id": "lower"}
assert upper.attrib == {"id": "upper", "transform": "scale(1 -1)"}, "Mirror across the local shaft"
assert len(lower) == len(upper) == 2 and lower[1].get("fill") == "#fff"
assert all(a.tag == b.tag and a.attrib == b.attrib for a, b in zip(lower, upper)), (
    "The silhouette and cutting edge must use the same curves on both sides of the shaft")
assert len(plan["tracks"]) == 2 and len(plan["wheels"]) == 7 and len(plan["jets"]) == 2
assert {p[0] for p in plan["parts"]} == {"WingLeft", "WingRight", "One", "Two", "Three"}
assert len({p[1] for p in plan["parts"]}) == 3


def side(a, b, c):
    return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])


for name, parent, px, py, rotation, coords in plan["parts"]:
    points = list(zip(coords[::2], coords[1::2]))
    edges = list(zip(points, points[1:] + points[:1]))
    for a, b in edges:
        assert a != b and 0 <= a[0] <= 1920 and 0 <= a[1] <= 1080
        for c, d in edges:
            assert not (side(a, b, c) * side(a, b, d) < 0 and side(c, d, a) * side(c, d, b) < 0), name

# Check the whole axe texture, including the transparent margin, throughout the loop.
for frame in range(361):
    q = frame * math.tau / 360
    x, y, dx, dy, scale = plan["one"]
    a = .009 * math.sin(3 * q + .5)
    for sx in (ax, ax + aw):
        for sy in (ay, ay + ah):
            u = dx + 5 * math.cos(3*q) + scale * ((sx-x)*math.cos(a) - (sy-y)*math.sin(a))
            v = dy - 8 * math.sin(3*q) + scale * ((sx-x)*math.sin(a) + (sy-y)*math.cos(a))
            assert 0 < u < 1920 and 0 < v < 1080
            for w, h in ((1024, 768), (1920, 1080), (2560, 1080), (3440, 1440), (3840, 1080), (1200, 1920)):
                k = min(w / 1920, h / 1080)
                left = (w - 1920*k) * .72
                top = (h - 1080*k) * .5
                assert 0 <= left + u*k <= w and 0 <= top + v*k <= h
    x, y, dx, dy, scale = plan["two"]
    assert 0 < dy - 7 + scale * (102 - y)
    assert dy + 7 + scale * (1076 - y) < 1080

scene = (root / "scenes/screens/char_select/char_select_bg_shin_getter.tscn").read_text()
assert scene.count("mouse_filter = 2") == 3
assert "stretch_mode = 6" in scene.split('[node name="Portrait"')[0]
assert "stretch_mode = 5" in scene.split('[node name="Portrait"')[1]
code = (root / "src/Nodes/Screens/NShinGetterFormation.cs").read_text(encoding="utf-8")
for part in ("Math.Min(size.X / 1920f, size.Y / 1080f)", "_wings", "_drill.Advance", "_tracks.Advance", "% 12.0"):
    assert part in code
print("issue#314 PASS: source hashes, mirrored axe, 361 poses x 4 corners x 6 viewports, meshes and running gear (static).")
