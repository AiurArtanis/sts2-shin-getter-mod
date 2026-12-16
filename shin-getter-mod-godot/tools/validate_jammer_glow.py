"""Jammer transforms to Getter 2; it does not gain a bonus for being in it."""
from pathlib import Path


cards = Path(__file__).resolve().parents[1] / "src/Models/Cards"
jammer = (cards / "SGC_Jammer.cs").read_text(encoding="utf-8-sig")
base = (cards / "ShinGetterCardBase.cs").read_text(encoding="utf-8-sig")

# Both registered terms and localized text can mention the transformation target.
assert "protected override bool ShouldGlowGoldInternal => false;" in jammer, (
    "Jammer must bypass form highlighting for every language, upgrade and form"
)
assert '["SGC_Jammer"] = new[] { "分身", "变形", "二号机" }' in base, "retain hover tips"
assert "ShouldGlowGoldInternal => IsFormGlowActive();" in base, "retain other cards' glow"
assert "!HasForm(Owner, ShinGetterForm.Getter2)" in jammer, "retain the transformation target"
print("Jammer form glow source check passed")
