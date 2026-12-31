"""Check the dragon handoff clock without starting the game."""
import json
import math
import re
from pathlib import Path

root = Path(__file__).resolve().parents[1]
combat = root / "src/Nodes/Combat"
visual = (combat / "NShinGetterStaticVisuals.cs").read_text(encoding="utf-8-sig")
switch = (combat / "NShinGetterStaticVisuals.SwitchTo.cs").read_text(encoding="utf-8-sig")

for actor in ("getter_one", "getter_two", "getter_three"):
    path = root / "animations/combat/shin_getter" / actor / (actor + ".spjson")
    clip = json.loads(path.read_text(encoding="utf-8-sig"))["animations"]["evolve_dragon"]
    arrival = next(event["time"] for event in clip["events"] if event["name"] == "evolve_arrive")
    reveal = [key["time"] for name, slot in clip["slots"].items() if name.startswith("rise_")
              for key in slot["attachment"] if key.get("name")]
    assert len(reveal) == 43 and 0 < min(reveal) < max(reveal) < arrival == 2.4

assert "next.Item == sprites.ShinDragon.Item" in switch
assert "dragonHandoff ? fadeOutSeconds : 0.06f / animationSpeed" in switch
assert "dragonHandoff ? 0.18f : 0.28f" in switch
assert "fadeOutSeconds = FormFadeOutSeconds / animationSpeed" in switch
assert "next.Item.Visible = !dragonHandoff" in switch
assert switch.index("previousVisual.Item.Visible = false") < switch.index("next.Item.Visible = true", switch.index("if (dragonHandoff)"))
assert ".SetDelay(fadeOutSeconds)" in switch
assert "FastModeType.Instant ? FormFadeOutSeconds : 0.82f" in visual
assert "2.4f / evolutionSeconds" in visual
assert "Cmd.CustomScaledWait(0.74f, 0.82f)" in visual
handoff = float(re.search(r"const float FormFadeOutSeconds = ([0-9.]+)f", visual)[1])
assert math.isclose(handoff + .18, .06 + .28)
for fps in (30, 60, 120, 144):
    for frame in range(math.ceil(.36 * fps)):
        t = frame / fps
        outgoing = max(0, 1 - t / handoff)
        incoming = max(0, (t - handoff) / .18)
        assert not (outgoing > 0 and incoming > 0)
print("issue#339: authored rises retained, separate dragon only after outgoing host; static timing only")
