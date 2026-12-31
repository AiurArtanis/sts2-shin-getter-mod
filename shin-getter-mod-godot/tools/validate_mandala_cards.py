"""Static checks for the Mandala event rewards. No game or network simulation."""
import json
import re
from pathlib import Path

from registered_card_contract import validate_registered_cards


ROOT = Path(__file__).resolve().parents[1]


def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")


def no_duplicates(pairs):
    obj = dict(pairs)
    assert len(obj) == len(pairs), "Duplicate localization key"
    return obj


def table(language, name):
    return json.loads(read(f"ShinGetterMod/localization/{language}/{name}.json"), object_pairs_hook=no_duplicates)


def check_reward(model, entry, page, variables):
    assert model in registered and f"and not {model}" in excluded
    assert f"{model} : ShinGetterEventCardBase" in read(f"src/Models/Cards/{model}.cs")
    assert pool.count(f'options.Add(CardReward<{model}>("{page}"));') == 1
    assert (ROOT / f"images/packed/card_portraits/shin_getter/{entry.lower()}.png").is_file()
    for language in ("zhs", "eng", "jpn"):
        cards = table(language, "cards")
        events = table(language, "events")
        prefix = "S_G_E_GETTER_MANDALA.pages."
        option = prefix + "INITIAL.options." + page
        assert events[option + ".title"].strip() and events[prefix + page + ".description"].strip()
        assert cards[entry + ".title"] in events[option + ".description"]
        text = cards[entry + ".description"]
        assert sorted(re.findall(r"\{(\w+):(?:diff|energyIcons)\(\)\}", text)) == sorted(variables)
        assert sorted(re.findall(r"\[(\w+)\]", text)) == sorted(re.findall(r"\[/(\w+)\]", text))


registry = read("src/Models/CardPools/ShinGetterCardPool.cs")
registered = validate_registered_cards(registry)
excluded = registry.split("FilterThroughEpochs", 1)[1]
assert "CardRarity.Event, target, false" in read("src/Models/Cards/ShinGetterEventCardBase.cs")

event = read("src/Models/Events/SGE_GetterMandala.cs")
initial = event.split("GenerateInitialOptions()", 1)[1].split("public override bool IsAllowed", 1)[0]
assert "BuildOptionPool().UnstableShuffle(Rng).Take(3).ToList()" in "".join(initial.split())
assert initial.count("options.Add(") == 1 and initial.index(".Take(3)") < initial.index('InitialOptionKey("IGNORE")')
pool = event.split("private List<EventOption> BuildOptionPool()", 1)[1].split("return options;", 1)[0]
keys = re.findall(r'(?:InitialOptionKey|CardReward<\w+>)\("(\w+)"\)', pool)
assert len(keys) == len(set(keys)) == 9 and "IGNORE" not in keys
assert "Rng" not in pool and "CreateCard" not in pool
grant = event.split("private EventOption CardReward<T>", 1)[1].split("private async Task ReplaceGetterFurnace", 1)[0]
assert "InitialOptionKey(pageName), HoverTipFactory.FromCard<T>()" in grant
assert grant.count("CardPileCmd.Add(") == 1 and grant.count("CreateCard<T>") == 1
assert grant.index("async Task Grant()") < grant.index("CreateCard<T>(owner), PileType.Deck)") < grant.index("Finish(pageName)")
assert grant.index("Finish(pageName)") < grant.index("ShinGetterEventCardPreview.Show(added, current)")

check_reward("SGC_AntiEvolution", "S_G_C_ANTI_EVOLUTION", "IRON_GETTER", ["SGP_Evolution", "SGP_Seal"])
iron = read("src/Models/Cards/SGC_AntiEvolution.cs")
assert "base(1, CardType.Power, TargetType.Self)" in iron
assert "CardKeyword.Ethereal" in iron and "RemoveKeyword" not in iron
assert iron.index("Apply<SGP_Evolution>(choiceContext, Owner.Creature") < iron.index("CombatState.Creatures") < iron.index("Apply<SGP_Seal>(choiceContext, creature")
assert "creature.IsAlive" in iron
assert "{SGP_Seal:diff()} turns." in table("eng", "cards")["S_G_C_ANTI_EVOLUTION.description"]
for power in ("SGP_Evolution", "SGP_Seal"):
    assert f"new PowerVar<{power}>(2m)" in iron
    assert f'DynamicVars["{power}"].UpgradeValueBy(1m)' in iron
    assert f'DynamicVars["{power}"].BaseValue' in iron

check_reward("SGC_BackupPlan", "S_G_C_BACKUP_PLAN", "GETTER_ARC", ["Block", "SGP_Ki", "Energy", "SGP_Indomitable"])
arc = read("src/Models/Cards/SGC_BackupPlan.cs")
assert "base(2, CardType.Skill, TargetType.Self)" in arc
assert "EnergyCost.UpgradeBy(-1)" in arc and "UpgradeValueBy" not in arc
assert "GainsBlock => true" in arc and "new BlockVar(5m, ValueProp.Move)" in arc
assert "new CardSelectorPrefs(SelectionScreenPrompt, 0, hand.Count)" in arc
assert "selected.Select(card => card.Type).Distinct().Count()" in arc
assert arc.index("GainBlock(") < arc.index("FromHand(") < arc.index("CardCmd.Exhaust(") < arc.index("Draw(choiceContext, distinctTypes, Owner)")
assert "else if" not in arc and "new EnergyVar(1)" in arc
for form, effect in enumerate(("Apply<SGP_Ki>", "GainEnergy(", "Apply<SGP_Indomitable>"), 1):
    branch = f"if (HasForm(Owner, ShinGetterForm.Getter{form}))"
    assert arc.index(branch) > arc.index("CardPileCmd.Draw(")
    assert effect in arc.split(branch)[1].split(";")[0]
for power in ("SGP_Ki", "SGP_Indomitable"):
    assert f"new PowerVar<{power}>(1m)" in arc and f'DynamicVars["{power}"].BaseValue' in arc
for language in ("zhs", "eng", "jpn"):
    cards = table(language, "cards")
    assert cards["S_G_C_BACKUP_PLAN.selectionScreenPrompt"].strip()
    assert table(language, "powers")["S_G_P_INDOMITABLE.title"] in cards["S_G_C_BACKUP_PLAN.description"]

check_reward("SGC_DivineForm", "S_G_C_DIVINE_FORM", "NEW_GETTER", ["BufferPower"])
print("Mandala static checks passed: registration, event pool, deck grant, Iron Getter, Getter Arc, New Getter and three languages.")
