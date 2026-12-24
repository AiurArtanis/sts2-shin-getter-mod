#nullable enable
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.Blitz;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.Dread;
using ShinGetterMod.Models.Characters;
using ShinGetterMod.Nodes.Screens;

namespace ShinGetterMod.Patches;

[HarmonyPatch(typeof(CharacterModel), "get_CharacterSelectBg")]
internal static class ShinGetterBgPatch
{
    private static void Postfix(CharacterModel __instance, ref string __result)
    {
        if (__instance is ShinGetter)
        {
            __result = "res://scenes/screens/char_select/char_select_bg_shin_getter.tscn";
        }
    }
}

[HarmonyPatch(typeof(NCharacterSelectScreen), nameof(NCharacterSelectScreen.SelectCharacter), new[] { typeof(NCharacterSelectButton) })]
internal static class ShinGetterCharacterSelectBgLayoutPatch
{
    private static void Postfix(NCharacterSelectScreen __instance, NCharacterSelectButton charSelectButton)
    {
        if (charSelectButton.Character is ShinGetter)
            ShinGetterCharacterSelectBgPatchHelpers.Refresh(__instance);
    }
}

[HarmonyPatch(typeof(NCharacterSelectScreen), "PlayerChanged")]
internal static class ShinGetterRandomCharacterSelectBgLayoutPatch
{
    private static void Postfix(
        NCharacterSelectScreen __instance,
        StartRunLobbyPlayer player)
    {
        if (player.character is ShinGetter)
            ShinGetterCharacterSelectBgPatchHelpers.Refresh(__instance);
    }
}

[HarmonyPatch(typeof(NCharacterSelectScreen), "DoRandomCharacterChange", new[] { typeof(Player) })]
internal static class ShinGetterRandomRevealBgLayoutPatch
{
    private static void Postfix(NCharacterSelectScreen __instance, Player player)
    {
        // 115 attaches the resolved background here, before the first await, not in PlayerChanged.
        if (player.Character is ShinGetter)
            ShinGetterCharacterSelectBgPatchHelpers.Refresh(__instance);
    }
}

[HarmonyPatch(typeof(NDreadScreen), "SetSelectedCharacterVisuals", new[] { typeof(CharacterModel) })]
internal static class ShinGetterDreadBgLayoutPatch
{
    private static void Postfix(NDreadScreen __instance)
    {
        // Rotation can resolve to a different character. Check the actual background's marker.
        NShinGetterCharacterSelectBackground.RefreshMarkedBackgrounds(__instance.GetNodeOrNull<Control>("%AnimatedBg"));
    }
}

[HarmonyPatch(typeof(NBlitzScreen))]
internal static class ShinGetterBlitzCharacterSelectBgLayoutPatch
{
    private static readonly AccessTools.FieldRef<NBlitzScreen, Control> BackgroundContainer =
        AccessTools.FieldRefAccess<NBlitzScreen, Control>("_bgContainer");

    [HarmonyPostfix]
    [HarmonyPatch(nameof(NBlitzScreen.SelectCharacter), new[] { typeof(NCharacterSelectButton) })]
    private static void SelectCharacterPostfix(NBlitzScreen __instance, NCharacterSelectButton charSelectButton)
    {
        if (charSelectButton.Character is ShinGetter)
            Refresh(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch("DoRandomCharacterChange", new[] { typeof(Player) })]
    private static void RandomCharacterPostfix(NBlitzScreen __instance, Player player)
    {
        // The native method attaches the chosen background before its first await.
        if (player.Character is ShinGetter)
            Refresh(__instance);
    }

    private static void Refresh(NBlitzScreen screen) =>
        NShinGetterCharacterSelectBackground.RefreshMarkedBackgrounds(BackgroundContainer(screen));
}

[HarmonyPatch(typeof(NMultiplayerLoadGameScreen), nameof(NMultiplayerLoadGameScreen.InitializeAsHost))]
internal static class ShinGetterMultiplayerLoadHostBgLayoutPatch
{
    private static void Postfix(NMultiplayerLoadGameScreen __instance) =>
        ShinGetterCharacterSelectBgPatchHelpers.Refresh(__instance);
}

[HarmonyPatch(typeof(NMultiplayerLoadGameScreen), nameof(NMultiplayerLoadGameScreen.InitializeAsClient))]
internal static class ShinGetterMultiplayerLoadClientBgLayoutPatch
{
    private static void Postfix(NMultiplayerLoadGameScreen __instance) =>
        ShinGetterCharacterSelectBgPatchHelpers.Refresh(__instance);
}

[HarmonyPatch(typeof(NCharacterSelectScreenBg), "OnWindowChange")]
internal static class ShinGetterCharacterSelectBgResizePatch
{
    private static void Postfix(NCharacterSelectScreenBg __instance) =>
        NShinGetterCharacterSelectBackground.RefreshMarkedBackgrounds(__instance);
}

internal static class ShinGetterCharacterSelectBgPatchHelpers
{
    private static readonly AccessTools.FieldRef<NCharacterSelectScreen, Control> CharacterSelectBgContainerRef =
        AccessTools.FieldRefAccess<NCharacterSelectScreen, Control>("_bgContainer");

    private static readonly AccessTools.FieldRef<NMultiplayerLoadGameScreen, Control> MultiplayerLoadBgContainerRef =
        AccessTools.FieldRefAccess<NMultiplayerLoadGameScreen, Control>("_bgContainer");

    internal static void Refresh(NCharacterSelectScreen screen) =>
        NShinGetterCharacterSelectBackground.RefreshMarkedBackgrounds(CharacterSelectBgContainerRef(screen));

    internal static void Refresh(NMultiplayerLoadGameScreen screen) =>
        NShinGetterCharacterSelectBackground.RefreshMarkedBackgrounds(MultiplayerLoadBgContainerRef(screen));
}

[HarmonyPatch(typeof(CharacterModel), "get_CharacterSelectTransitionPath")]
internal static class ShinGetterTransitionPatch
{
    private static void Postfix(CharacterModel __instance, ref string __result)
    {
        if (__instance is ShinGetter)
        {
            __result = "res://materials/transitions/shin_getter_transition_mat.tres";
        }
    }
}
