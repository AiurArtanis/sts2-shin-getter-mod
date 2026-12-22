"""Check the 115 background attachment paths. Does not exercise the game UI."""
from pathlib import Path
import unittest


PROJECT = Path(__file__).resolve().parents[1]
PATCHES = (PROJECT / "src/Patches/ShinGetterVisualsPatch.cs").read_text(encoding="utf-8-sig")
LAYOUT = (PROJECT / "src/Nodes/Screens/NShinGetterCharacterSelectBackground.cs").read_text(
    encoding="utf-8-sig"
)


class CharacterSelectLayout(unittest.TestCase):
    def postfix(self, screen, method, argument):
        marker = f'[HarmonyPatch(typeof({screen}), "{method}", new[] {{ typeof({argument}) }})]'
        _, found, tail = PATCHES.partition(marker)
        self.assertTrue(found, f"{screen}.{method} needs its own background refresh")
        patch = tail.split("\n}", 1)[0]
        self.assertIn(f"Postfix({screen} __instance", patch)
        return patch

    def test_standard_random_reveal(self):
        # A lobby PlayerChanged notification precedes creation of the random reveal.
        patch = self.postfix("NCharacterSelectScreen", "DoRandomCharacterChange", "Player")
        self.assertIn("player.Character is ShinGetter", patch)
        self.assertIn("ShinGetterCharacterSelectBgPatchHelpers.Refresh(__instance)", patch)

    def test_dread_including_rotation(self):
        # RotatingCharacter can resolve to ShinGetter inside SetSelectedCharacterVisuals.
        patch = self.postfix("NDreadScreen", "SetSelectedCharacterVisuals", "CharacterModel")
        self.assertIn("RefreshMarkedBackgrounds(", patch)
        self.assertIn('__instance.GetNodeOrNull<Control>("%AnimatedBg")', patch)
        self.assertNotIn("is ShinGetter", patch)

    def test_only_marked_backgrounds_use_their_own_viewport(self):
        scene = (PROJECT / "scenes/screens/char_select/char_select_bg_shin_getter.tscn").read_text()
        self.assertIn("metadata/shin_getter_full_bleed = true", scene)
        self.assertIn("!background.HasMeta(LayoutMetadata)", LAYOUT)
        self.assertIn("background.GetViewport().GetVisibleRect()", LAYOUT)
        self.assertIn("parent.GetGlobalTransformWithCanvas().AffineInverse()", LAYOUT)
        self.assertIn("background.Size = localBottomRight - localTopLeft;", LAYOUT)


if __name__ == "__main__":
    unittest.main(verbosity=2)
