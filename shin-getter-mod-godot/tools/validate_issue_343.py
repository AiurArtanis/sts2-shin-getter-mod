"""Static card routing / handoff guards. Use validate_issue_343.mjs for offline poses."""
from pathlib import Path

SRC = Path(__file__).resolve().parents[1] / "src"
CARDS = {
    "GetterNova": "getter_nova",
    "GetterRayOverflow": "getter_ray_overflow",
    "GetterWill": "getter_will",
    "SaintDragonRoar": "saint_dragon_roar",
}


def read(name):
    return (SRC / name).read_text(encoding="utf-8-sig")


def check(source):
    driver, rays = source["driver"], source["rays"]
    timing = source["base"].split("MovementVfxTimingCards =", 1)[1].split("BlockAnimationCards =", 1)[0]
    voice = source["voice"].split("bool UsesCustomCardVoiceTiming", 1)[1].split("private static VoiceLine?", 1)[0]
    for card, clip in CARDS.items():
        text = source[card]
        assert "TryPlayCreatureActionAnimation" not in text, card
        assert f'"SGC_{card}"' in timing and "SGC_" + card in voice
        assert f'nameof(SGC_{card}) => "{clip}"' in rays
        assert text.count("TryPlayCardVoiceAtCustomTiming(this, out _)") == 1
        assert text.count("NShinGetterSpine.PlayRayCard(this)") == 1
        assert "await rays.WaitForEnd()" in text
        if card in ("GetterNova", "GetterRayOverflow"):
            assert "if (cardPlay.PlayIndex == 0)" in text
    roar = source["SaintDragonRoar"]
    assert 'TryPlayCardAction(Owner.Creature, "Cast", nameof(SGC_SaintDragonRoar))' in roar
    assert roar.count("StartRoar();") == 2 and "BeforeDamage(() => rays == null" in roar
    assert roar.index("await rays.WaitForImpact()") < roar.index("DamageCmd.Attack")
    assert "else\n            await ShinGetterCombatVfx.PlayGetterNova" in source["GetterNova"]
    assert source["GetterNova"].count("PowerCmd.Apply<SGP_Radiation>") == 1
    assert "RayClip(sprite, card)" in driver and "driver.ClearRay();" in driver
    assert driver.index('_rig.Call("update_skeleton"') < driver.index("_ray?.Sample(seconds)")
    for token in ('TryPlayCardAction(owner, "Cast", name)', 'host.Name != "GetterOne" && host.Name != "ShinDragon"',
                  "DivinePrefix + clip", '_chestNova = clip == "getter_nova"', 'Socket("fx_chest")',
                  'Pin(_path!, start)', "ReferenceEquals(_driver._ray, this)", "ReferenceEquals(_room, NCombatRoom.Instance)",
                  "CombatManager.Instance.IsPaused", "budget > 0f", "_fx.QueueFree()"):
        assert token in rays, token
    assert "TryPlayCardVoice" not in rays and "DamageCmd" not in rays and "PowerCmd" not in rays


def main():
    source = {card: read(f"Models/Cards/SGC_{card}.cs") for card in CARDS}
    source.update(driver=read("Nodes/Combat/NShinGetterSpine.cs"),
                  rays=read("Nodes/Combat/NShinGetterSpine.CardRays.cs"),
                  base=read("Models/Cards/ShinGetterCardBase.cs"), voice=read("Audio/ShinGetterVoiceService.cs"))
    check(source)
    cases = [("GetterWill", "PlayRayCard", "TryPlayCreatureActionAnimation"),
             ("SaintDragonRoar", "TryPlayCardAction", "TryPlayCreatureActionAnimation"),
             ("GetterNova", "else\n", "\n"), ("GetterRayOverflow", "PlayIndex == 0", "PlayIndex >= 0"),
             ("rays", "DivinePrefix + clip", "clip"), ("rays", 'clip == "getter_nova"', '_action == "getter_nova"'),
             ("rays", "ReferenceEquals(_driver._ray, this)", "true"), ("driver", "driver.ClearRay();", "")]
    for key, old, new in cases:
        try:
            check({**source, key: source[key].replace(old, new)})
        except AssertionError:
            continue
        raise AssertionError((key, old))
    print(f"issue#343 static routing PASS: four named cards, {len(cases)} mutations rejected")


if __name__ == "__main__":
    main()
