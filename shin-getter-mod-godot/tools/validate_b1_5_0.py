"""Source and localization contracts only; no game or build is started."""
import json
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]


def source(path):
    return (ROOT / "src" / (path + ".cs")).read_text(encoding="utf-8-sig")


def localized(lang, table):
    path = ROOT / "ShinGetterMod" / "localization" / lang / (table + ".json")
    return json.loads(path.read_text(encoding="utf-8-sig"))


def check_kill_examples():
    # Static examples, not gameplay evidence. Each group is one hit from this attack:
    # (receiver, opposing side, WasTargetKilled). Deaths outside these receipts do not count.
    cases = [
        ("THE_KIN_BOSS survives", [[("minion1", True, True)], [("minion2", True, True)]], 4),
        ("07 Reattach, other enemy alive", [[("segment1", True, True)], [("segment2", True, True)]], 4),
        ("Surprise reinforcements", [[("merc", True, True)], [("fat", True, False)], [("fat", True, True)]], 4),
        ("Duplicate receipt", [[("a", True, True), ("a", True, True)]], 2),
        ("One death over two hits", [[("a", True, False)], [("a", True, True)]], 2),
        ("Killed again after revival", [[("a", True, True)], [("a", True, True)]], 4),
        ("Ally or redirected self damage", [[("ally", False, True)]], 0),
        ("Enemy killed by another source", [[("a", True, False)]], 0),
        ("Zero hits", [], 0),
    ]
    for name, hits, expected in cases:
        kills = sum(len({receiver for receiver, enemy, killed in hit if enemy and killed}) for hit in hits)
        assert 2 * kills == expected, name


def check_cards():
    check_kill_examples()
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
    assert ".WithHitCount(x)" in liger and ".AfterAttackerAnim(AccelerateFollowupAnimations(x))" in liger
    assert "Fatal" not in liger and "BeforeDamage" not in liger and "ExtraHoverTips" not in liger
    assert "attack.Results.Sum(hit => hit" in liger
    assert "result.WasTargetKilled && result.Receiver.Side != Owner.Creature.Side" in liger
    assert ".Select(result => result.Receiver)" in liger and ".Distinct().Count()" in liger
    assert liger.count("PowerCmd.Apply<SGP_Ki>") == 1 and "if (kills > 0)" in liger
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
    kill_text = {"zhs": "每击杀一名敌人", "eng": "for each enemy killed by this attack", "jpn": "敵を1体倒すたびに"}
    for lang, phrase in kill_text.items():
        cards, powers = localized(lang, "cards"), localized(lang, "powers")
        description = cards["S_G_C_LIGER_ASSAULT.description"]
        assert phrase in description and not any(word in description for word in ("Fatal", "致命", "爪牙"))
        if lang == "zhs":
            assert "若击杀了至少一名敌人" in cards["S_G_C_TOMAHAWK_FURY.description"]
        for token in ("Damage", "SGP_Ki", "BufferPower", "IfUpgraded:show:+1"):
            assert "{" + token in cards["S_G_C_LIGER_ASSAULT.description"]
        assert "\n[white]" in cards["S_G_C_POSEIDON_THUNDER.description"]
        assert "{IfUpgraded:show:+}" in cards["S_G_C_SUPER_KI.description"]
        assert "+" in powers["S_G_P_SUPER_KI.upgradedDescription"]


if __name__ == "__main__":
    check_cards()
    print("B1.5.0 card/power static contracts passed (3 languages)")
