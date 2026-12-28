#nullable enable
using System;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using ShinGetterMod.Nodes.Screens.Shops;

namespace ShinGetterMod.Patches;

[HarmonyPatch]
internal static class ShinGetterBlitzShopVisualPatch
{
    private static bool HasExtraSlot(MerchantInventory inventory) =>
        inventory.BlitzEntries.Count == 7 && inventory.BlitzEntries[6] is ShinGetterBlitzEntry;

    private static bool GiftOnly(MerchantInventory? inventory) =>
        inventory is { BlitzChoicesRemaining: 0 } && HasExtraSlot(inventory) && inventory.BlitzEntries[6].IsStocked;

    [HarmonyPostfix]
    [HarmonyPatch(typeof(NMerchantInventory), "UpdateBlitzSelectionText")]
    private static void ShowPendingGift(NMerchantInventory __instance)
    {
        if (GiftOnly(__instance.Inventory))
            __instance.GetNodeOrNull<MegaRichTextLabel>("%BlitzSelectionText")?.SetTextAutoSize(
                new LocString("merchant_room", "SHIN_GETTER_BLITZ.gift_only").GetFormattedText());
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(NMerchantDialogue), nameof(NMerchantDialogue.ShowForBlitzFinished))]
    private static bool DelayFarewell(NMerchantDialogue __instance)
    {
        var screen = NMerchantRoom.Instance?.Inventory;
        return !GiftOnly(screen?.Inventory) || screen!.GetNodeOrNull<NMerchantDialogue>("%Dialogue") != __instance;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(NBlitzMerchantButton), nameof(NBlitzMerchantButton.CompleteShop))]
    private static bool DelayCompletion(MerchantInventory? ____inventory) => !GiftOnly(____inventory);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(NMerchantInventory), nameof(NMerchantInventory.Initialize))]
    private static void PrepareSlots(NMerchantInventory __instance, MerchantInventory inventory)
    {
        if (!HasExtraSlot(inventory))
            return;

        // Initialize indexes the six scene children directly. Keep its three-column focus navigation.
        var container = __instance.GetNode<Control>("%BlitzSlots");
        if (container.GetChildCount() == 6)
        {
            var scene = GD.Load<PackedScene>("res://scenes/merchant/blitz_merchant_entry.tscn");
            var extra = scene.Instantiate<NBlitzMerchantSlot>();
            extra.Name = "ShinGetterBlitzEntry";
            container.AddChild(extra);
        }
        // NMerchantSlot tweens its own absolute scale (1.0 / 1.1) on focus changes.
        // Scale the dedicated Blitz parent instead, preserving native hitboxes and neighbors.
        const float layoutScale = 0.8f;
        container.PivotOffset = Vector2.Zero;
        container.Scale = Vector2.One * layoutScale;
        for (int i = 0; i < 7; i++)
        {
            var slot = container.GetChild<NBlitzMerchantSlot>(i);
            slot.Position = new Vector2(i == 6 ? 860 : 440 + 420 * (i % 3), 225 + 250 * (i / 3)) / layoutScale;
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(NBlitzMerchantButton), nameof(NBlitzMerchantButton.Setup))]
    private static void PrepareTokens(NBlitzMerchantButton __instance, MerchantInventory inventory,
        ref Sprite2D[] ___TokenSlots)
    {
        // UpdateTokens indexes this second array both on room entry and after every purchase.
        if (!HasExtraSlot(inventory) || ___TokenSlots.Length != 6)
            return;
        // Anchor below the two animated rows, not on any one token's moving Spine slot.
        var token = new Sprite2D { Name = "ShinGetterToken", Position = new Vector2(-397f, -190f) };
        __instance.GetNode("%MerchantVisual").AddChild(token);
        Array.Resize(ref ___TokenSlots, 7);
        ___TokenSlots[6] = token;
    }
}
