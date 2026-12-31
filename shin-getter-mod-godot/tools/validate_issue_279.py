"""#279 source and asset checks. No game, audio, user approval or network simulation."""
import hashlib
import json
import re
import subprocess
import wave
from io import BytesIO
from pathlib import Path

from PIL import Image


ROOT = Path(__file__).resolve().parents[1]
BASE = "bd1102a89bd786952e940b68b3e280e8dfcef302"


def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")


def checks(card, power):
    assert "base(3, CardType.Power, TargetType.Self)" in card
    assert "new PowerVar<BufferPower>(1m)" in card and 'DynamicVars["BufferPower"].UpgradeValueBy(1m)' in card
    assert "Pile?.Type is PileType.Hand or PileType.Draw or PileType.Discard;" in card
    assert "Eligible => InPlayablePile && Owner.Creature.IsAlive" in card and "CurrentHp * 2L < Owner.Creature.MaxHp" in card
    assert "BeforeHandDraw(" in card and "player == Owner ? CheckThreshold(choiceContext)" in card
    assert "creature == Owner.Creature && delta != 0m ? CheckThreshold()" in card and "AfterCardDrawn(" in card
    assert "oldPileType == PileType.Play && card.Owner == Owner" in card
    assert "oldPileType == PileType.None && ReferenceEquals(card, _pendingSource)" in card
    assert "_pendingSource = cardPlay.Card;" in card and card.count("_pendingSource = null;") == 2
    assert "!CombatManager.Instance.IsExecutingCardOrPotionEffect(Owner)" in card
    assert "cardPlay.PlayIndex + 1 != cardPlay.PlayCount" in card and "_autoPlaying || !Eligible" in card
    assert "AfterPotionUsed(" in card and "potion.Owner == Owner && !CombatManager.Instance.IsExecutingCardOrPotionEffect(Owner)" in card
    assert card.count("CardCmd.AutoPlay(") == 1 and "finally { _autoPlaying = false; }" in card
    assert card.index("PlayDivineTransform(") < card.index("Apply<BufferPower>") < card.index("await Transform(")
    assert "i < 2 && !creature.HasPower<SGP_ShinGetterOne>()" in card
    assert card.index("Remove(dragon)") < card.index("Apply<SGP_DivineGetter>")
    assert "PowerStackType.Single" in power and "PowerType.Buff" in power
    assert "card.Owner.Creature != Owner" in power and "card.Pile?.Type != PileType.Hand" in power
    assert "SGP_GetterRayOverflow.IsGetterCard(card)" in power and "AfterCardDrawnEarly(" in power
    assert "CardCmd.AutoPlay(choiceContext, card, null)" in power
    assert "InfinitePlays >= 9" in power and "AfterSideTurnEnd" in power and "finally { data.Playing.Remove(card); }" in power
    assert "power is not SGP_Evolution || power.Owner != Owner || amount <= 0m" in power
    assert "Apply<StrengthPower>(choiceContext, Owner, amount, Owner, cardSource)" in power


def spine():
    path = "animations/combat/shin_getter/getter_one/getter_one.spjson"
    base = json.loads(subprocess.check_output(["git", "show", f"{BASE}:shin-getter-mod-godot/{path}"], cwd=ROOT))
    rig = json.loads(read(path))
    assert list(rig["animations"]) == [*base["animations"], "divine_form"]
    clip = rig["animations"].pop("divine_form")
    assert rig == base and len(rig["bones"]) == 350
    assert clip == json.loads(read("../art_sources/characters/shin_getter/forms/getter_one_divine_form/divine_form.json"))
    assert clip["bones"] and "events" not in clip
    driver = read("src/Nodes/Combat/NShinGetterSpine.cs")
    assert '("SGC_DivineForm", "GetterOne") => "divine_form"' in driver
    visual = read("src/Nodes/Combat/NShinGetterStaticVisuals.Divine.cs")
    assert 'TryPlayCardAction(creature, "Cast", "SGC_DivineForm")' in visual
    assert "const float DivineSeconds = 3.2f;" in visual
    assert "driver.DivineSample += sample" in visual and "driver.DivineSample -= sample" in visual
    assert "seconds / DivineSeconds" in visual and "UpdateDivineCoating(actor, coating, 1f)" in visual
    assert visual.index('SetShaderParameter("progress", 0f)') < visual.index("SetDivineMaterial(host, coating)")
    assert 'CombatManager.Instance.IsPaused' in visual and 'budget > 0f' in visual
    assert driver.index('_rig.Call("update_skeleton"') < driver.index('DivineSample?.Invoke(seconds)')
    assert all(max(k.get("time", 0) for track in b.values() for k in track) == 3.2
               for b in clip["bones"].values())
    art = ROOT.parent / "art_sources/characters/shin_getter/forms/getter_one_divine_form"
    assert hashlib.sha256((art / "divine_form.json").read_bytes()).hexdigest() == "c5bcbe8bfc22ac6e905cf64e9fee4a8303a1e6bb095ff5433215d16390b72eb0"
    timing = (art / "timing.json").read_bytes()
    assert hashlib.sha256(timing).hexdigest() == "85da0e041e400e84d7a47de65193b2dfd42f91d42e0e9c5729a38b84db9dc8b8"
    assert {"fx_eye", "fx_chest", "pelvis"} | {bone + side for side in ("near", "far")
            for bone in ("shoulder_", "forearm_", "fx_", "knee_", "foot_", "fx_wing_")} <= {b["name"] for b in rig["bones"]}
    assert 'At("fx_eye")' in visual and 'At("fx_chest")' in visual
    assert 'Side("near", -1f)' in visual and 'Side("far", 1f)' in visual
    assert "Random." not in visual and "Rng." not in visual
    assert "DrawDivineCharge" not in visual and "Pulse(1.99f, 2.11f, 2.37f)" in visual
    assert "i < 44" in visual and "i < 32" in visual and "t * 30f" in visual
    shader = read("shaders/shin_getter_divine.gdshader")
    assert hashlib.sha256(shader.encode()).hexdigest() == "be3ae7ae8632a7fe99f726695de1a84a1e718586bfb7b314e0d08550ecdbb2dc"
    assert "paint *= 0.89;" in shader.split("if (wing)", 1)[1].split("} else", 1)[0]
    assert "3.2 * progress" in shader and "world_pos - eye_world" in shader
    for param in ("progress", "height", "eye_world", "wing", "phase"):
        assert f'SetShaderParameter("{param}"' in driver
    assert 'ClassDB.Instantiate("SpineSlotNode")' in driver and 'slot.Set("slot_name", name)' in driver
    assert 'slot.Set("normal_material", group)' in driver and 'slot.QueueFree()' in driver
    assert 'SetDivineMaterial(host, null)' in visual and "material.Duplicate()" in driver
    groups = json.loads(timing)["groups"]
    for key, (x, y, z, slot_names) in groups.items():
        assert set(slot_names) <= {s["name"] for s in rig["slots"]}
        phase = f"{x}f, {y}f, {z}f"
        if key == "body":
            assert f"BodyPhase = new({phase})" in driver
        else:
            names = ", ".join(json.dumps(n) for n in slot_names)
            expected = f'(new Vector3({phase}), {str(key == "wings").lower()}, new[] {{ {names} }})'
            assert expected in " ".join(driver.split()), key

    # Derive the full slot list from the original atlas paths, including
    # art065_fold during block and the replacement attachments in dash.
    paths = {"wing_near", "wing_far", "rise_wing_near", "rise_wing_far", "art012_fold_near", "art012_fold_far"}
    slots = {slot for skin in rig["skins"] for slot, items in skin["attachments"].items()
             if any(item.get("path", key) in paths for key, item in items.items())}
    assert slots == paths | {"art065_fold"}
    assert slots == set(groups["wings"][3])


def assets():
    gate = read("tools/validate-mod-resources.gd")
    for path, size, sha in (
        ("packed/card_portraits/shin_getter/s_g_c_divine_form", (1000, 760),
         "bb5cbc82941e64cc4302213c219879757b98268294f92e03a61a071b6690e4f1"),
        ("powers/s_g_p_divine_getter", (256, 256),
         "428f26216c3dfc9970cd0f6ef2c9f4e11d1cf3481513766fecd111bc94e4c2a1"),
    ):
        full = "images/" + path + ".png"
        assert hashlib.sha256((ROOT / full).read_bytes()).hexdigest() == sha
        assert full in gate and f'source_file="res://{full}"' in read(full + ".import")
        with Image.open(ROOT / full) as image:
            assert image.size == size
    for atlas, rect, slot_sha, sprite in (
        ("card_atlas_shin_getter_01", (500, 1520, 250, 190),
         "48d14a85f8af0462aad21f0ab901d023ef38dd7969f2579e450531cc6c93d881", "card_atlas.sprites/shin_getter/s_g_c_divine_form"),
        ("power_icons_atlas_shin_getter", (384, 256, 64, 64),
         "ac1ed35fadcfe422d59e745468e55a02d63a6601d0b2903d2b367a3f9545d2ad", "power_atlas.sprites/s_g_p_divine_getter"),
        ("power_atlas_shin_getter", (1536, 1024, 256, 256),
         "652801bed43e8b3ab07816fd6707f27838b96b126b8507f869f75e15b6817166", None),
    ):
        path = "images/atlases/" + atlas + ".png"
        previous = subprocess.check_output(["git", "show", f"{BASE}:shin-getter-mod-godot/{path}"], cwd=ROOT)
        old = Image.open(BytesIO(previous)).convert("RGBA")
        current = Image.open(ROOT / path).convert("RGBA")
        assert current.size == old.size
        x, y, w, h = rect
        right, bottom = x + w, y + h
        assert hashlib.sha256(current.crop((x, y, right, bottom)).tobytes()).hexdigest() == slot_sha
        for box in ((0, 0, old.width, y), (0, bottom, old.width, old.height),
                    (0, y, x, bottom), (right, y, old.width, bottom)):
            assert old.crop(box).tobytes() == current.crop(box).tobytes(), path
        if sprite:
            desc = "images/atlases/" + sprite + ".tres"
            assert desc in gate and path in read(desc) and f"region = Rect2{rect}" in read(desc)


def main():
    card = read("src/Models/Cards/SGC_DivineForm.cs")
    power = read("src/Models/Powers/SGP_DivineGetter.cs")
    checks(card, power)
    for token in ("_pendingSource = cardPlay.Card;", "ReferenceEquals(card, _pendingSource)", "_pendingSource = null;",
                  "PileType.Hand", "PileType.Draw", "PileType.Discard", "BeforeHandDraw(", "InPlayablePile &&",
                  "CurrentHp * 2L <", "delta != 0m", "oldPileType == PileType.Play", "cardPlay.PlayIndex + 1",
                  "potion.Owner == Owner", "i < 2", "UpgradeValueBy(1m)", "PowerStackType.Single",
                  "AfterCardDrawnEarly(", "SGP_GetterRayOverflow.IsGetterCard", "power.Owner != Owner",
                  "amount <= 0m", "InfinitePlays >= 9", "finally { data.Playing.Remove(card); }"):
        try:
            checks(card.replace(token, "REMOVED"), power.replace(token, "REMOVED"))
        except AssertionError:
            continue
        raise AssertionError(f"negative case escaped: {token}")
    # Fairy in a Bottle: 41/80 -> 0/80 -> 24/80. Neither the zero-HP
    # notification nor the inner potion may short-circuit the outer play.
    for old, bad in (("delta != 0m", "delta < 0"), ("Owner.Creature.IsAlive", "true"),
                     ("potion.Owner == Owner && !CombatManager.Instance.IsExecutingCardOrPotionEffect(Owner)",
                      "potion.Owner == Owner"), ("CurrentHp * 2L <", "CurrentHp * 2L <=")):
        try:
            checks(card.replace(old, bad), power)
        except AssertionError:
            continue
        raise AssertionError(f"death-prevention regression escaped: {bad}")
    common = read("src/Models/Cards/ShinGetterCardBase.cs")
    assert common.count("!CanTransformInCombat(player)") == 2
    assert "&& !player.Creature.HasPower<SGP_DivineGetter>()" in common
    frame = read("src/Patches/ShinGetterCardFramePatch.cs")
    assert "PendingTransitionForm" not in frame and "Dictionary<Creature, Stack<PendingFrameForm?>>" in frame
    assert frame.index("TryGetCombatOwnerCreature(model") < frame.index("PendingForms.TryGetValue(creature,")
    end = frame.split("void EndFormTransitionAndRefresh(Creature owner)", 1)[1]
    assert end.index("stack.Pop()") < end.index("PendingForms.Remove(owner)") < end.index("RefreshVisibleCardsCore()")
    for source in (card, common, read("src/Models/Cards/SGC_ShinForm.cs")):
        assert "EndFormTransitionAndRefresh(creature)" in source
    assert read("src/Patches/ShinGetterPowerUiPatch.cs").count("IsFormTransitionActive(power.Owner)") == 2
    for name in ("Cards/SGC_ShinForm", "Cards/SGC_GetterLanding", "Powers/SGP_TripleUnity", "Powers/SGP_EvolutionEngine"):
        assert "HasPower<SGP_DivineGetter>()" in read("src/Models/" + name + ".cs")
    for locale in ("zhs", "eng", "jpn"):
        def table(name):
            return json.loads(read(f"ShinGetterMod/localization/{locale}/{name}.json"))
        desc = table("cards")["S_G_C_DIVINE_FORM.description"]
        assert table("characters")["SHIN_GETTER.voice.divineForm"].strip()
        title = table("powers")["S_G_P_DIVINE_GETTER.title"]
        buff = table("powers")["S_G_P_DIVINE_GETTER.description"]
        assert "50%" in desc and title in desc and table("powers")["S_G_P_EVOLUTION.title"] in buff
        assert sorted(re.findall(r"\[(\w+)\]", buff)) == sorted(re.findall(r"\[/(\w+)\]", buff))
    visual = read("src/Nodes/Combat/NShinGetterStaticVisuals.Divine.cs")
    assert 'new ShaderMaterial' in visual and 'PlayDivineStorm(room)' in visual
    assert 'rig.Set("normal_material"' in read("src/Nodes/Combat/NShinGetterSpine.cs")
    storm = read("src/Audio/ShinGetterEncounterMusicService.cs").split("void PlayDivineStorm", 1)[1]
    assert storm.index("!ShinGetterChunibyoConfigService.IsBgmEnabled") < storm.index("StormSts2TrackId") < storm.index("StartTrack(")
    assert (ROOT / "audio/music/shin_getter/album/storm_sts2.mp3").is_file()
    path = "audio/sfx/characters/shin_getter/voices/Ryoma_A3_short.wav"
    audio = ROOT / path
    assert hashlib.sha256(audio.read_bytes()).hexdigest() == "d76e616158c816955c9e25d46fe3b59097b959edb5d8ed879ab368d65bf4f3d0"
    with wave.open(str(audio)) as clip:
        assert (clip.getnchannels(), clip.getframerate(), clip.getsampwidth()) == (1, 48000, 2)
        assert abs(clip.getnframes() / clip.getframerate() - 5.8983) < 0.001
    assert "compress/mode=0" in read(path + ".import") and path in read("tools/validate-mod-resources.gd")
    voice = read("src/Audio/ShinGetterVoiceService.cs")
    assert 'new("076", null, "Ryoma_A3_short.wav", "SHIN_GETTER.voice.divineForm"' in voice
    assert 'TryPlayLine(player, LinesByCode["076"]' in voice and "await ShinGetterVoiceService.PlayDivineTransform" in card
    blitz = read("src/Nodes/Screens/Shops/ShinGetterBlitzEntry.cs")
    reward = "yield return Card<SGC_DivineForm>(player);"
    assert blitz.count(reward) == 1 and reward in blitz.split("case 1:")[1].split("case 2:")[0]
    spine()
    assets()
    print("#279 PASS: source, 26 rejected mutations including death prevention, voice 076, three languages, full images and 3 exact atlas deltas. Static only.")


if __name__ == "__main__":
    main()
