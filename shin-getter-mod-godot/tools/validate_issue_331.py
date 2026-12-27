"""Getter Missile uses a local ignition; the Architect keeps its own backdrop."""
from pathlib import Path

src = Path(__file__).resolve().parents[1] / "src"
card = (src / "Models/Cards/SGC_GetterMissile.cs").read_text(encoding="utf-8-sig")
vfx = (src / "Nodes/Vfx/ShinGetterCombatVfx.cs").read_text(encoding="utf-8-sig")
event = (src / "Patches/ShinGetterArchitectAttackPatch.cs").read_text(encoding="utf-8-sig")
assert "PlayBurningGrowl" not in card
assert card.index("await ShinGetterCombatVfx.PlayMissileIgnition") < card.index("i < 4")
ignition = vfx.split("Task PlayMissileIgnition(", 1)[1].split("\n    }", 1)[0]
assert "NTestSubjectBurnVfx" not in ignition and "GetBackVfxContainer" not in ignition
assert "AddSpiral(ownerNode.VfxSpawnPosition" in ignition
assert "AddFlash(ownerNode.VfxSpawnPosition" in ignition
assert "await Cmd.Wait(0.75f)" in ignition
assert "PlayBurningGrowl(owner)" in event and "NTestSubjectBurnVfx.Create()" in vfx
print("issue#331: local missile flash, original hit timing and separate Architect backdrop")
