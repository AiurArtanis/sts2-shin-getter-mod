"""Source and localization contracts only; no game or build is started."""
import json
import math
import re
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


def check_blitz():
    patch = source("Patches/ShinGetterBlitzRewardsPatch")
    assert "player.Character is ShinGetter && player.RunState.GameMode == GameMode.Blitz" in patch
    assert patch.count("!IsEligible(player)") == 2 and "if (IsEligible(player)" in patch
    for guard in ("room is not TreasureRoom", "run.CurrentActIndex < 1", "rng.NextInt(2) != 0",
                  "stats.PlayerId == player.NetId", "choice.wasPicked", "stats.RelicsRemoved",
                  "TreasureRoomRelicSynchronizer.CurrentRelics", "DistinctBy(relic => relic.Id)",
                  "candidates.Count == 0", "RelicCmd.Replace(furnace", "GetPlayerSlotIndex(player)",
                  "player.RunState.TotalFloor", 'ForRoom(player, "merchant").NextInt(options.Count)'):
        assert guard in patch, guard
    assert "PlayerRng.Shops" not in patch and "RelicRarity.Event" not in patch
    entry = source("Nodes/Screens/Shops/ShinGetterBlitzEntry")
    first, second, third = re.split(r"case [012]:", entry.split("private static LocString Mandala")[0])[1:]
    invasions = source("Events/ShinGetterEventInvasionService.Issue89") + source("Events/ShinGetterEventInvasionService.Issue238")
    awards = set(re.findall(r"Add(?:Fourth|Event)Card<(SGC_\w+)>\(owner\)", invasions))
    # Evolution Resonance is also awarded by an event, but is an ordinary Uncommon.
    direct = {name for name in awards if re.search(
        r"CardRarity\.Event|: ShinGetterEventCardBase", source("Models/Cards/" + name))}
    offers = re.findall(r"yield return Card<(SGC_\w+)>", first)
    assert len(offers) == 8 and set(offers) == direct, (offers, direct)
    for card in direct:
        if f"!HasCard<{card}>(owner)" in invasions:
            assert f"!player.Deck.Cards.Any(card => card is {card})" in first
            assert f"Card<{card}>(player, unique: true)" in first
    invasions += source("Events/ShinGetterEventInvasionService")
    relics = re.findall(r"yield return Relic<(SGR_\w+)>", entry)
    assert len(relics) == 7 and set(relics) == set(re.findall(r"RelicCmd.Obtain<(SGR_\w+)>", invasions))
    assert "InvasionRelics(player)" in first and entry.count("player.GetRelic<T>() != null") == 2
    bottles = re.findall(r"ModelDb.Potion<(SGR_\w+)>", entry)
    delivered = re.findall(r"(?:OfferPotion|ModelDb.Potion)<(SGR_\w+)>", invasions)
    assert len(bottles) == 5 and set(bottles) == set(delivered), (bottles, delivered)
    assert 'ForRoom(player, "potions")' in patch and "Potions(player, potionRng)" in first
    assert entry.count("eligible[rng.NextInt(eligible.Length)].ToMutable()") == 2
    for guard in ("Hook.ShouldProcurePotion", "RewardsCmd.OfferCustom", "if (_claiming || !IsStocked)",
                  "Player.PotionSlots.Any(p => ReferenceEquals(p, current))", "pending.RemoveAll(",
                  "return pending.Count == 0", "public override void OnSkipped() { }"):
        assert guard in entry, guard
    assert "boughtEntry is not ShinGetterBlitzEntry" in patch and "entry.OnMerchantInventoryUpdated()" in patch
    assert "slot is not ShinGetterBlitzEntry && slot.IsStocked" in patch
    assert patch.count("BlitzChoicesRemaining--") == 1 and "BlitzChoicesRemaining != 1" in patch
    assert "e is ShinGetterBlitzEntry && e.IsStocked" in patch
    # The last normal debit checks stock BEFORE inventory refresh. Only a duplicate
    # relic is permanent while choices remain. Deck targets can come back.
    assert "IsStocked => base.IsStocked && (_hasTarget?.Invoke() ?? true)" in entry
    refresh = entry.split("protected override void UpdateEntry()", 1)[1].split("private bool _claiming", 1)[0]
    assert "MerchantEntryType == BlitzMerchantEntryType.Relic && IsWaitingForTarget" in refresh
    assert "IsWaitingForTarget => base.IsStocked && !IsStocked;" in entry
    # BFLEX-21: reject only an Available gift with a temporarily missing target.
    # Before sending the purchase and again after native synchronization, never in dialogue.
    guards = patch.split("nameof(MerchantSynchronizer.PurchaseLocalEntry)", 1)[1].split("private static bool RefreshGift", 1)[0]
    local, synced = guards.split("nameof(MerchantEntry.OnTryPurchaseUnsynchronized)")
    assert "Id: not null" in local and "inventory?.BlitzEntries.Contains(gift) != true" in synced
    for guard in (local, synced):
        assert "is not ShinGetterBlitzEntry {" in guard and "IsWaitingForTarget: true" in guard
        assert "return true;" in guard and "__result = Task.FromResult(false);" in guard
        assert "return false;" in guard and "SetDisabled(" not in guard and "SetUsed(" not in guard
    assert "SetDisabled();" in refresh and "SetUsed" not in entry
    assert "() => player.GetRelic<T>() == null" in entry
    assert "hasTarget: () => GetterUpgrades(player).Any()" in second
    assert "enchantment.Id, HasTarget" in entry and "filter(card) && enchantment.CanEnchant(card)" in entry
    assert "Card<SGC_ShinForm>(player, unique: true)" in third
    assert "!unique || !player.Deck.Cards.Any(card => card is T)" in entry
    potion = entry.split("ShinGetterBlitzEntry? Potions(", 1)[1].split("private sealed class GiftPotion", 1)[0]
    assert "hasTarget" not in potion and "HasOpenPotionSlots" not in potion
    assert "pending.Count switch" in potion
    for count, key in (("0", "potions_claimed"), ("1", "remaining_potion"), ("_", "potions")):
        assert f'{count} => "SHIN_GETTER_BLITZ.{key}"' in potion
    assert patch.index("e is ShinGetterBlitzEntry && e.IsStocked") < patch.index("BlitzChoicesRemaining--")
    assert "SGC_InsectVirus" not in entry and "SGC_BrokenDrill" not in entry
    assert second.count("yield return") == 6
    for name in ("SGC_AntiEvolution", "SGC_BackupPlan"):
        assert name not in first and name not in third
        assert second.count(f"yield return Card<{name}>(player)") == 1
    assert all(x in second for x in ("SGC_SaintDragonRoar", "SGE_Devolution", "SGE_Adaptation", "GetterUpgrades"))
    assert "SGC_ShinForm" not in second and "SGR_EmperorsFragment" not in second
    assert third.count("yield return") == 2 and "SGC_ShinForm" in third and "SGR_EmperorsFragment" in third
    assert "cancelable: true" in entry and "return applied;" in source("Models/Events/SGE_GetterMandala")
    assert "RelicCmd.Replace(furnace, SGR_EmperorsFragment.CreateFrom(furnace))" in entry
    permit = source("Models/Relics/SGR_GoodCitizenCard")
    assert permit.index("itemPurchased is ShinGetterBlitzEntry") < permit.index("FreePurchaseActIndices.Add(")
    assert "IsAllowedInternal" not in permit and "entry is BlitzMerchantEntry" in permit
    assert permit.count("inventory.BlitzChoicesRemaining++") == 1
    assert permit.index("AfterItemPurchased") < permit.index("inventory.BlitzEntries.Contains(blitz)") < permit.index("FreePurchaseActIndices.Add(")
    visuals = source("Patches/ShinGetterBlitzShopVisualPatch")
    for guard in ("BlitzChoicesRemaining: 0", "inventory.BlitzEntries[6].IsStocked", "UpdateBlitzSelectionText",
                  "NBlitzMerchantButton.CompleteShop", "NMerchantDialogue.ShowForBlitzFinished"):
        assert guard in visuals
    assert "NMerchantInventory.Initialize" in visuals and "Instantiate<NBlitzMerchantSlot>" in visuals
    assert "NBlitzMerchantButton.Setup" in visuals and "Array.Resize(ref ___TokenSlots, 7)" in visuals
    assert visuals.count("if (!HasExtraSlot(inventory)") == 2
    assert "container.Scale = Vector2.One * layoutScale" in visuals and "slot.Scale =" not in visuals
    assert 'GetNode("%MerchantVisual").AddChild(token)' in visuals
    position = re.search(r'ShinGetterToken", Position = new Vector2\((-?\d+)f, (-?\d+)f\)', visuals)
    anchor = tuple(map(int, position.groups()))
    # 0.115 scene-local slot centers. Bound whole textures with circles, including rotated tokens.
    slots = [(-278.84375, -396.0327), (-205.88232, -362.8048), (-168.23901, -313.06396),
             (-349.44287, -341.7987), (-288.79053, -305.7395), (-231.11938, -261.6062)]
    radii = (math.hypot(105, 60) + math.hypot(86, 58)) / 2
    assert min(math.dist(anchor, other) for other in slots) - radii > 40
    reactions = source("Nodes/Screens/Shops/ShinGetterMerchantReactions")
    assert "model.IsBlitzShop" in reactions and "entry is BlitzMerchantEntry" in reactions
    welcome = reactions.split("void PlayWelcome", 1)[1].split("void ShowWelcome", 1)[0]
    assert "player?.Character is ShinGetter" in welcome and "relic.FundedBlitzShop(model)" in welcome
    assert re.search(r"if \(funded && relic.IsUsedUp\)\s+return;", welcome.split("TryShow(", 1)[0])
    assert "if (!funded && !relic.IsUsedUp)" in welcome
    assert "permit.FundedBlitzShop(" in source("Nodes/Screens/Shops/ShinGetterMerchantVisuals")
    for lang in ("zhs", "eng", "jpn"):
        merchant = localized(lang, "merchant_room")
        for key in ("title", "add_card", "open_available", "open_used", "purchase_used",
                    "relic", "potions", "remaining_potion", "potions_claimed", "gift_only", "no_target"):
            assert merchant["SHIN_GETTER_BLITZ." + key]
        assert len({merchant["SHIN_GETTER_BLITZ." + key] for key in
                    ("potions", "remaining_potion", "potions_claimed")}) == 3
        assert "{Relic}" in merchant["SHIN_GETTER_BLITZ.relic"]
        assert "{Card}" in merchant["SHIN_GETTER_BLITZ.add_card"]
        for key in ("PRIMAL_GETTER", "FIRST_EVOLUTION", "GUARDIAN_GOD", "SOLAR_BATTLESHIP"):
            assert localized(lang, "events")[f"S_G_E_GETTER_MANDALA.pages.INITIAL.options.{key}.description"]


if __name__ == "__main__":
    check_cards()
    print("B1.5.0 card/power static contracts passed (3 languages)")
    check_blitz()
    print("issue#315 Blitz static contracts passed (16/6/2 max, potions, free gift, chest, certificate, slots)")
