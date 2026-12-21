"""Source and localization contracts only; no game or build is started."""
import json
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]


def source(path):
    return (ROOT / "src" / (path + ".cs")).read_text(encoding="utf-8-sig")


def localized(lang, table):
    path = ROOT / "ShinGetterMod" / "localization" / lang / (table + ".json")
    return json.loads(path.read_text(encoding="utf-8-sig"))


def check_fatal_examples():
    # Static test vectors: (eligible before this hit, actual receiver, WasTargetKilled).
    # The game still has to supply these snapshots/results in native combat.
    cases = [
        ("Surprise", [({"merc"}, "merc", True), ({"sneaky", "fat"}, "fat", False),
                      ({"sneaky", "fat"}, "fat", True)], 4),
        ("Reattach", [(set(), "segment1", True), ({"segment2"}, "segment2", True)], 2),
        ("Minion", [({"leader"}, "minion", True)], 0),
        ("Two kills, third alive", [({"a", "b", "c"}, "a", True), ({"b", "c"}, "b", True)], 4),
        ("Lost eligibility", [({"a"}, "a", False), (set(), "a", True)], 0),
    ]
    for name, hits, expected in cases:
        assert sum(2 for eligible, receiver, killed in hits if killed and receiver in eligible) == expected, name


def check_cards():
    check_fatal_examples()
    thunder = source("Models/Cards/SGC_PoseidonThunder")
    assert "new DamageVar(7m," in thunder and "Damage.Upgrade" not in thunder
    assert thunder.count(".UpgradeValueBy(2m)") == 3
    assert "HasForm(Owner, ShinGetterForm.Getter3)" in thunder
    assert "Sum(result => result.TotalDamage)" in thunder
    assert "GainBlock(Owner.Creature, damage, ValueProp.Unpowered" in thunder
    liger = source("Models/Cards/SGC_LigerAssault")
    assert "new DamageVar(10m," in liger and "new PowerVar<SGP_Ki>(2m)" in liger
    assert "TargetType.RandomEnemy" in liger and "cardPlay.Target" not in liger
    assert "ResolveEnergyXValue() + (IsUpgraded ? 1 : 0)" in liger
    assert liger.index("Apply<BufferPower>") < liger.index("if (x <= 0)") < liger.index("TargetingRandomOpponents")
    assert liger.count("DamageCmd.Attack(") == liger.count(".Execute(choiceContext)") == 1
    before_hit = liger.split(".BeforeDamage(() =>", 1)[1].split("return Task.CompletedTask;", 1)[0]
    assert "eligibleByHit.Add(CombatState.GetOpponentsOf(Owner.Creature)" in before_hit
    assert "enemy.IsAlive && enemy.Powers.All(power => power.ShouldOwnerDeathTriggerFatal())" in before_hit
    assert "attack.Results.Zip(eligibleByHit)" in liger and "SelectMany" not in liger
    assert "result.WasTargetKilled && eligible.Remove(result.Receiver)" in liger
    assert 'kills * DynamicVars["SGP_Ki"].BaseValue' in liger
    wane = source("Models/Powers/SGP_Wane")
    assert wane.count("!props.HasFlag(SGP_FightingSpirit.CounterDamage)") == 2
    assert "result.UnblockedDamage > 0" in wane and "Amount / 2" in wane
    power = source("Models/Powers/SGP_SuperKi")
    assert "PowerInstanceType.Instanced" in power
    assert "cardSource is SGC_SuperKi { IsUpgraded: true }" in power
    assert power.index("AfterEnergyReset") < power.index("CreateCard<SGC_Ki>") < power.index("if (_upgraded)")
    assert power.index("if (_upgraded)") < power.index("CardCmd.Upgrade(card)") < power.index("AddGeneratedCardToCombat")
    assert "SGC_Spirit or SGC_SuperKi" in source("Models/Cards/ShinGetterCardBase")
    for lang in ("zhs", "eng", "jpn"):
        cards, powers = localized(lang, "cards"), localized(lang, "powers")
        for token in ("Damage", "SGP_Ki", "BufferPower", "IfUpgraded:show:+1"):
            assert "{" + token in cards["S_G_C_LIGER_ASSAULT.description"]
        assert "\n[white]" in cards["S_G_C_POSEIDON_THUNDER.description"]
        assert "{IfUpgraded:show:+}" in cards["S_G_C_SUPER_KI.description"]
        assert "+" in powers["S_G_P_SUPER_KI.upgradedDescription"]


if __name__ == "__main__":
    check_cards()
    print("B1.5.0 card/power static contracts passed (3 languages)")
