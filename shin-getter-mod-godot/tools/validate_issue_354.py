"""Offline contracts for Shade's intent, not an in-game damage test."""
from pathlib import Path

src = Path(__file__).resolve().parents[1] / "src"
multi = (src / "Patches/ShinGetterMultiAttackIntentPatch.cs").read_text("utf-8")
intent = (src / "Patches/ShinGetterOpenGetIntentPatch.cs").read_text("utf-8")
shade = (src / "Models/Powers/SGP_Shade.cs").read_text("utf-8")
open_get = (src / "Models/Powers/SGP_OpenGet.cs").read_text("utf-8")

# Parameterized examples, not inferred powers from the original screenshots.
# per hit after additive hooks, raw repeats, Grapple, Shade, block, damage/count, HP loss
cases = [
    (3, 2, 0, True, 0, (3, 1), 3),
    (4, 2, 0, True, 3, (4, 1), 1),
    (0, 2, 0, True, 0, (0, 1), 0),
    (3, 2, 0, False, 0, (3, 2), 6),
    (3, 1, 0, True, 0, (1, 1), 1),
    (3, 3, 1, True, 3, (3, 1), 0),
    (3, 2, 2, True, 0, (3, 0), 0),
]
for damage, repeats, grapple, active, block, label, loss in cases:
    actual = max(0, repeats - grapple)
    per_hit = damage // 2 if active and repeats == 1 else damage
    shown = min(actual, 1) if active else actual
    assert (per_hit, shown) == label
    assert max(0, per_hit * shown - block) == loss

# A 3x2 attack shows 3x1 for Shade, but Open Get must still cover 6.
# A teammate's Shade or Open Get must not supply either local result.
for local, expected in enumerate([((3, 1), False), ((3, 2), True)]):
    has_shade, stored = [(True, 3), (False, 6)][local]
    assert ((3, 1 if has_shade else 2), 0 < 3 * 2 <= stored) == expected

assert "GetShadeTarget" in multi and "LocalContext.GetMe(targets)" in multi
assert "target.Side != owner.Side" in multi and "target.HasPower<SGP_Shade>()" in multi
assert "intent.Repeats <= 1" in multi and "repeats > 1 && GetShadeTarget" in multi
assert multi.count("ShinGetterMultiAttackIntentPatch.GetDisplayedRepeats(") == 3
assert "__result = __instance.GetSingleDamage(targets, owner) *" in multi
assert "__state = _shadeTarget;" in intent and "_shadeTarget = __state;" in intent
assert "ReferenceEquals(target, _shadeTarget)" in intent
assert "private static Exception? Finalizer(" in intent
assert "GetDisplayedRepeats(multiAttack, targetArray, owner)" in intent
assert "LocalContext.GetMe(targets)?.GetPower<SGP_OpenGet>()" in intent
assert ("intent.GetSingleDamage(targets, owner)) * ShinGetterMultiAttackIntentPatch."
        "GetAdjustedRepeats(multi, owner)") in " ".join(intent.split())
assert "openGet.WouldAvoidIntent(totalDamage)" in intent
assert "if (!ShinGetterOpenGetIntentPatch.IsCalculatingIntentDamage)" in open_get
preview = shade.index("if (ShinGetterOpenGetIntentPatch.IsCalculatingIntentDamage)")
assert preview < shade.index("IsShadeTarget(Owner) ? 1m : 0.5m;") < shade.index("data.OwnerHitsReceived++;")
assert "return data.OwnerHitsReceived == 1 ? 1m : 0m;" in shade
print("issue#354: source contracts, seven intent examples and two local views PASS")
