"""Static voice selection and history checks for issue#312."""
from pathlib import Path

root = Path(__file__).resolve().parents[1]


def require(ok, message):
    if not ok:
        raise AssertionError(message)


def check():
    voice = (root / "src/Audio/ShinGetterVoiceService.cs").read_text(encoding="utf-8")
    card = (root / "src/Models/Cards/SGC_Desperation.cs").read_text(encoding="utf-8")
    require("SuppressLowHpThresholdVoices(Owner)" in card, "No duplicate threshold line")
    for file in ("hayato_low_hp_25.wav", "benkei_low_hp_25.wav", "ryoma_stay_to_the_end.wav"):
        require((root / "audio/sfx/characters/shin_getter/voices" / file).is_file(), file)
    card_voice = voice.split("private static VoiceLine ResolveDesperationVoice(Player player)", 1)[1].split(
        "private static ShinGetterVoiceCue GetLowHpVoiceCue", 1)[0]
    require("SGC_Desperation => ResolveDesperationVoice(card.Owner)" in voice
            and "Lines[ShinGetterVoiceCue.StayToTheEnd]" in card_voice
            and "IsInForm(player, ShinGetterForm.Getter1)" in card_voice
            and card_voice.index("return original;") < card_voice.index("isBelowTwentyFivePercent: true")
            and all(f"{prop} = pilot.{prop}" in card_voice
                    for prop in ("AudioFile", "LocalizationKey", "RequiredForm"))
            and not any(f"{prop} =" in card_voice for prop in ("Cue", "Category", "StartAtCardPlay"))
            and "(true, _, true) => ShinGetterVoiceCue.HayatoLowHp25" in voice
            and "(_, true, true) => ShinGetterVoiceCue.BenkeiLowHp25" in voice,
            "issue#312: keep Ryoma for Getter One/Dragon, borrow the critical pilot line for Two/Three")


check()
print('issue#312 voice selection, assets and suppression PASS (static only)')
