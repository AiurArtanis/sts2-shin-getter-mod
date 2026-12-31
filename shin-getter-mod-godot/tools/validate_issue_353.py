"""Dragon bonus glow remains separate from play eligibility and form changes."""
from pathlib import Path

cards = Path(__file__).resolve().parents[1] / "src/Models/Cards"
base = (cards / "ShinGetterCardBase.cs").read_text(encoding="utf-8")
glow = base.split("private bool IsFormGlowActive()", 1)[1].split("\n    }", 1)[0]
bonuses = ("SGC_DrillMissile", "SGC_TripleCyclone", "SGC_ShiningSpark")
for name in bonuses:
    source = (cards / f"{name}.cs").read_text(encoding="utf-8")
    assert "<SGP_ShinForm>()" in source and "ShouldGlowGoldInternal" not in source
    assert "CanPlay" not in source

guard = "Pile?.Type != PileType.Hand || CombatState == null"
selector = "if (this is " + " or ".join(bonuses) + ")"
dragon = "return Owner.Creature.HasPower<SGP_ShinForm>();"
ordinary = "return GetGlowFormsForCard().Any(form => HasForm(Owner, form));"
assert selector in glow, "Missing explicit Dragon-only bonus glow"
assert glow.index(guard) < glow.index(selector) < glow.index(dragon) < glow.index(ordinary)
assert "CanPlay" not in glow and "IsUpgraded" not in glow
assert "ShouldGlowGoldInternal => IsFormGlowActive();" in base
print("issue#353: three Dragon bonuses, combat/hand guard and ordinary glow PASS")
