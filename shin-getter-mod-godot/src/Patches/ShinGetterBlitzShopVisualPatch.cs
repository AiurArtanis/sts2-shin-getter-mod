#nullable enable
using System;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using ShinGetterMod.Nodes.Screens.Shops;

namespace ShinGetterMod.Patches;

[HarmonyPatch]
internal static class ShinGetterBlitzShopVisualPatch
{
    private static bool HasExtraSlot(MerchantInventory inventory) =>
        inventory.BlitzEntries.Count == 7 && inventory.BlitzEntries[6] is ShinGetterBlitzEntry;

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
        for (int i = 0; i < 7; i++)
        {
            var slot = container.GetChild<NBlitzMerchantSlot>(i);
            slot.Scale = Vector2.One * 0.8f;
            slot.Position = new Vector2(i == 6 ? 860 : 440 + 420 * (i % 3), 225 + 250 * (i / 3));
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(NBlitzMerchantButton), nameof(NBlitzMerchantButton.Setup))]
    private static void PrepareTokens(MerchantInventory inventory, ref Sprite2D[] ___TokenSlots)
    {
        // UpdateTokens indexes this second array both on room entry and after every purchase.
        if (!HasExtraSlot(inventory) || ___TokenSlots.Length != 6)
            return;
        var first = ___TokenSlots[0];
        var token = new Sprite2D { Name = "ShinGetterToken", Position = new Vector2(-62f, 35f) };
        first.GetParent().AddChild(token);
        Array.Resize(ref ___TokenSlots, 7);
        ___TokenSlots[6] = token;
    }
}
