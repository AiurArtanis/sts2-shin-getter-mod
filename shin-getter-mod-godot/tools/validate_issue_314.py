"""Check formation geometry, layering and 12-second loop boundaries off engine."""
import hashlib
import json
import math
from ctypes import c_float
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
motion = plan["bodyMotion"]
assert motion == 0.5
wings = {p[0]: p[4] for p in plan["parts"] if p[0].startswith("Wing")}
assert wings == {"WingLeft": -3.0, "WingRight": 4.0}
assert {p[0] for p in plan["parts"]} == {"WingLeft", "WingRight", "One", "Two", "Three"}
assert len({p[1] for p in plan["parts"]}) == 3


def side(a, b, c):
    return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])


def check_polygon(name, coords):
    assert len(coords) >= 6 and len(coords) % 2 == 0
    points = list(zip(coords[::2], coords[1::2]))
    edges = list(zip(points, points[1:] + points[:1]))
    for a, b in edges:
        assert a != b and 0 <= a[0] <= 1920 and 0 <= a[1] <= 1080
        for c, d in edges:
            assert not (side(a, b, c) * side(a, b, d) < 0 and side(c, d, a) * side(c, d, b) < 0), name


for part in plan["parts"]:
    check_polygon(part[0], part[5])
check_polygon("trackBacking", plan["trackBacking"])


def distance_to_edge(x, y, a, b):
    dx, dy = b[0] - a[0], b[1] - a[1]
    t = max(0, min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / (dx*dx + dy*dy)))
    return math.hypot(x - a[0] - t*dx, y - a[1] - t*dy)


# The hubs, fork and belts share one rigid transform. Check the full swept tread
# envelope, not just the link positions at the beginning of the loop.
assert len(plan["frontWheels"]) == 2
for (x, y, r, aspect, tilt, lip), mount in zip(plan["frontWheels"], [(1288, 897, 0), (1506, 915, 6)]):
    assert (x, y, lip) == mount and 22 <= r <= 24 and 0.75 <= aspect <= 0.9 and 0 < tilt < 0.7
    tire = r + lip + 4
    for wx, wy, wr in plan["wheels"]:
        assert math.hypot(x - wx, y - wy) >= tire + wr + 3, "Front tire touches a road wheel"

# The white shoulders extend beyond the tire in the hash-pinned illustration.
fork = [(1464, 919), (1468, 936), (1471, 939), (1540, 906), (1538, 927), (1534, 939)]
for track in plan["tracks"]:
    outline = [row[:2] for row in track] + [row[2:] for row in reversed(track)]
    for a, b in zip(outline, outline[1:] + outline[:1]):
        for x, y, r, aspect, tilt, lip in plan["frontWheels"]:
            assert distance_to_edge(x, y, a, b) >= r + lip + 4 + 5, "Tread enters the front tire"
        assert all(distance_to_edge(x, y, a, b) >= 5 for x, y in fork), "Tread touches fork"

# Check the whole axe texture, including the transparent margin, throughout the loop.
for frame in range(361):
    q = frame * math.tau / 360
    x, y, dx, dy, scale = plan["one"]
    a = motion * .009 * math.sin(3 * q + .5)
    for sx in (ax, ax + aw):
        for sy in (ay, ay + ah):
            u = dx + motion * 5 * math.cos(3*q) + scale * ((sx-x)*math.cos(a) - (sy-y)*math.sin(a))
            v = dy - motion * 8 * math.sin(3*q) + scale * ((sx-x)*math.sin(a) + (sy-y)*math.cos(a))
            assert 0 < u < 1920 and 0 < v < 1080
            for w, h in ((1024, 768), (1920, 1080), (2560, 1080), (3440, 1440), (3840, 1080), (1200, 1920)):
                k = min(w / 1920, h / 1080)
                left = (w - 1920*k) * .72
                top = (h - 1080*k) * .5
                assert 0 <= left + u*k <= w and 0 <= top + v*k <= h
    x, y, dx, dy, scale = plan["two"]
    assert 0 < dy - motion * 7 + scale * (102 - y)
    assert dy + motion * 7 + scale * (1076 - y) < 1080

scene = (root / "scenes/screens/char_select/char_select_bg_shin_getter.tscn").read_text()
assert scene.count("mouse_filter = 2") == 3
assert "stretch_mode = 6" in scene.split('[node name="Portrait"')[0]
assert "stretch_mode = 5" in scene.split('[node name="Portrait"')[1]
code = (root / "src/Nodes/Screens/NShinGetterFormation.cs").read_text(encoding="utf-8")
for part in ("Math.Min(size.X / 1920f, size.Y / 1080f)", "_wings", "_drill.Advance", "_tracks.Advance", "% 12.0"):
    assert part in code
assert code.index('Name = "TrackBacking"') < code.index("three.AddChild(_tracks)")
assert 'plan.GetProperty("frontWheels")' in code and 'plan.GetProperty("bodyMotion")' in code
assert code.split("private void Pose()")[1].count("_bodyMotion *") == 4
mechanics = (root / "src/Nodes/Screens/NShinGetterMechanics.cs").read_text(encoding="utf-8")
assert mechanics.index("Belt(path);") < mechanics.index("Wheel(wheel);") < mechanics.index("FrontWheel(wheel);")
assert "WheelAngle => -_phase * 3f" in mechanics and "Rotated(WheelAngle" in mechanics
assert "DrawArc(Vector2.Zero, r + lip" in mechanics


def f32(x):
    return c_float(x).value


# At 11.5 s the last link passes the old t < 1 test, but both rails round
# to their endpoints. Reject the whole link before drawing either layer.
tau = f32(math.tau)
phase = f32(f32(11.5 * tau) / 12)
offset = f32(f32(phase * 24) / tau) % 1
t = f32(f32(9 + offset) / 10)
assert 0 < 1 - t < 0.0001
for track in plan["tracks"]:
    penultimate, last = track[-2:]
    u = f32(t * (len(track) - 1)) - (len(track) - 2)
    assert [f32(a + f32((b - a) * u)) for a, b in zip(penultimate, last)] == last
    # The clipped span that is discarded must remain subpixel.
    for a, b in zip(track, track[1:]):
        for j in (0, 2):
            assert math.dist(a[j:j+2], b[j:j+2]) * (len(track) - 1) * 0.0001 < 0.04

links = mechanics.split("float t = (i + offset) / 10f;")[1].split("private void Strip")[0]
guard = links.find("if (end - start < 0.0001f) continue;")
assert guard >= 0, "Clip the whole tread link before the two layers collapse at wrap"
assert "Math.Max(0f, t)" in links[:guard] and "Math.Min(1f, t + 0.073f)" in links[:guard]
assert guard < links.index("Strip(path, start, end, Paper)") < links.index("DrawColoredPolygon")

# With turn 8 clipped near the hub, 32 subdivisions used to squeeze into a
# fraction of a pixel. Check the two ends, full turns and the original failures.
assert "HalfTurnSegments = 32;" in mechanics
assert "Mathf.CeilToInt((end - start) * 2 * HalfTurnSegments)" in mechanics
flight = mechanics.split("float offset = Mathf.PosMod(9")[1].split("private static Vector2 Rail")[0]
assert "DrawFlight(flight);" in flight and "DrawColoredPolygon" not in flight
assert "CanvasItemAddTriangleArray" in flight and "DrawPolyline(flight, Ink" in flight
assert "flight[flight.Length - 1 - i] = point +" in flight
assert "int j = flight.Length - 1 - i;" in flight
for k, vertex in enumerate(("i", "i + 1", "j - 1", "i", "j - 1", "j")):
    index = "k" if k == 0 else f"k + {k}"
    assert f"indices[{index}] = {vertex};" in flight, "Drill triangle no longer joins paired edges"
for turn, offset in [(-1, .8891), (0, .25), (4, .5), (8, .4299), (8, .4367), (8, .43699)]:
    start = max(-.25, .015 * 9.2 - turn - offset)
    end = min(.25, .89 * 9.2 - turn - offset)
    count = math.ceil((end - start) * 64)
    assert 1 <= count <= 32
    last_x = -math.inf
    for i in range(count + 1):
        angle = start + (end - start) * i / count
        z = (turn + offset + angle) / 9.2
        x = f32(f32(718 + 70*z) + f32(345 / math.hypot(70, 345) * 45*z * math.sin(angle * tau)))
        # Each column shares X, so increasing X and positive height give both
        # triangles strictly positive signed area, including at the two caps.
        assert x > last_x and .5 + 8*z * math.cos(angle * tau) > 0
        last_x = x
print("issue#314 PASS: source hashes, mirrored axe, 361 poses x 4 corners x 6 viewports, "
      "body/wing motion, front wheel clearance, draw order, belt wrap and clipped drill (static).")
