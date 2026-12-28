"""Offline source contracts for Open Get. No game or C# execution."""
import json
from pathlib import Path


root = Path(__file__).resolve().parents[1]


def source(path):
    return (root / "src" / path).read_text(encoding="utf-8-sig")


def ordered(text, *parts):
    for part in parts:
        _, found, text = text.partition(part)
        assert found, f"Missing or out of order: {part}"


power = source("Models/Powers/SGP_OpenGet.cs")
shade = source("Models/Powers/SGP_Shade.cs")
damage = source("Patches/ShinGetterOpenGetFinalDamagePatch.cs")
intent = source("Patches/ShinGetterOpenGetIntentPatch.cs")

# Missile self-hits have no dealer. Allied fire has a dealer, and an enemy
# can hit during a player turn. Only the owner's live combat side is decisive.
assert "CanAvoidNow => Owner.CombatState is { } combat && combat.CurrentSide != Owner.Side;" in power
ordered(power, "internal bool WouldAvoidAttack(", "target != Owner", "!props.IsPoweredAttack()",
        "if (!CanAvoidNow && !ShinGetterOpenGetIntentPatch.IsCalculatingIntentDamage)",
        "return false;", "data.WillAvoidActiveAttack", "GetFinalHitCount(activeAttack)",
        "amount * finalHitCount", "totalAttackDamage > 0m", "totalAttackDamage <= DisplayAmount",
        "shade?.WouldPreventCurrentHit(dealer) != true")

# Shade reads both the pending hit and the prediction, before and after final damage.
assert "IsAvoidingCurrentHit => CanAvoidNow && GetInternalData<Data>().WillAvoidCurrentHit;" in power
assert shade.count("if (ShouldDeferToOpenGet(") == 2
ordered(shade, "private bool ShouldDeferToOpenGet(", "openGet?.IsAvoidingCurrentHit",
        "openGet?.WouldAvoidAttack(")
ordered(power, "internal bool TryAvoidFinalDamage(", "data.WillAvoidCurrentHit = false;",
        "if (!WouldAvoidAttack(", "return false;", "data.WillAvoidCurrentHit = true;",
        "RecordOpenGetAvoidedHit(dealer)")
ordered(power, "Task AfterDamageReceived(", "target != Owner || !data.WillAvoidCurrentHit",
        "data.WillAvoidCurrentHit = false;", "if (!CanAvoidNow ||", "return;",
        "data.AvoidanceTriggered = true;", "Flash();", "PowerCmd.Remove(this);",
        "Task AfterAttack(", "bool shouldRemove = data.AvoidanceTriggered;", "if (shouldRemove)")

# Current-turn accounting and next-turn intent markers remain independent of live evasion.
ordered(power, "Task AfterDamageGiven(", "CurrentSide != CombatSide.Player",
        "dealer?.Side != Owner.Side", "target.Side == Owner.Side", "PowerCmd.ModifyAmount(")
ordered(damage, "ShinGetterOpenGetIntentPatch.IsCalculatingIntentDamage", "return;",
        "openGet.TryAvoidFinalDamage(", "__result = 0m;")
ordered(intent, "CalculateIntentDamage(() => intent.GetTotalDamage(", "WouldAvoidIntent(totalDamage)")
assert "WouldAvoidIntent(int totalDamage) => totalDamage > 0 && totalDamage <= DisplayAmount && Owner.Player != null;" in " ".join(power.split())

for lang, terms in {
    "zhs": ("己方回合", "累计", "敌方回合", "不超过累计值"),
    "eng": ("your side's turn", "track damage", "enemy turn", "does not exceed"),
    "jpn": ("味方のターン", "累積", "敵のターン", "累積値以下"),
}.items():
    path = root / "ShinGetterMod/localization" / lang / "powers.json"
    ordered(json.loads(path.read_text(encoding="utf-8-sig"))["S_G_P_OPEN_GET.description"], *terms)

print("issue#334: Open Get live hits, Shade, intent, accounting and 3 locales OK (static)")
