using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;
using ShinGetterMod.Nodes.Screens.Shops;

namespace ShinGetterMod.Models.Relics;

public sealed class SGR_GoodCitizenCard : ShinGetterRelicBase
{
    private int _lastFreeFloor = -1;
    private List<int> _freePurchaseActIndices = new();

    public override RelicRarity Rarity => RelicRarity.Rare;

    public override bool IsUsedUp => IsUsedThisAct;

    private bool IsUsedThisAct => IsMutable && Owner != null
        && FreePurchaseActIndices.Contains(Owner.RunState.CurrentActIndex);

    [SavedProperty(SerializationCondition.SaveIfNotTypeDefault)]
    public int LastFreeFloor
    {
        get => _lastFreeFloor;
        set
        {
            AssertMutable();
            _lastFreeFloor = value;
            RefreshUsageStatus();
        }
    }

    public List<int> FreePurchaseActIndices => _freePurchaseActIndices;

    [SavedProperty]
    private int[] SavedFreePurchaseActIndices
    {
        get => _freePurchaseActIndices.ToArray();
        set
        {
            AssertMutable();
            _freePurchaseActIndices.Clear();
            _freePurchaseActIndices.AddRange(value);
            RefreshUsageStatus();
        }
    }

    protected override void AfterCloned()
    {
        base.AfterCloned();
        _freePurchaseActIndices = new List<int>();
        _fundedShop = null;
    }

    private WeakReference<MerchantInventory> _fundedShop;

    internal bool FundedBlitzShop(MerchantInventory inventory) =>
        _fundedShop != null && _fundedShop.TryGetTarget(out var funded) && funded == inventory;

    internal void GrantBlitzChoice(MerchantInventory inventory)
    {
        if (inventory.Player != Owner || IsUsedThisAct || !inventory.IsBlitzShop || FundedBlitzShop(inventory))
            return;
        _fundedShop = new WeakReference<MerchantInventory>(inventory);
        inventory.BlitzChoicesRemaining++;
    }

    public override decimal ModifyMerchantPrice(Player player, MerchantEntry entry, decimal originalPrice)
    {
        // Relic purchase reads Cost again after Obtain, before reporting goldSpent.
        if (player != Owner || player.RunState.CurrentRoom is not MerchantRoom
            || player.RunState.GameMode == GameMode.Blitz || entry is BlitzMerchantEntry
            || IsUsedThisAct || originalPrice <= 0m
            || entry is MerchantRelicEntry { Model: SGR_GoodCitizenCard })
            return originalPrice;

        return 0m;
    }

    public override Task AfterItemPurchased(Player player, MerchantEntry itemPurchased, int goldSpent)
    {
        if (player != Owner || player.RunState.CurrentRoom is not MerchantRoom || IsUsedThisAct || goldSpent != 0)
            return Task.CompletedTask;

        // Only consume a choice granted by this instance, never a permit just obtained in the shop.
        if (player.RunState.GameMode == GameMode.Blitz)
        {
            if (itemPurchased is ShinGetterBlitzEntry || itemPurchased is not BlitzMerchantEntry blitz || _fundedShop == null
                || !_fundedShop.TryGetTarget(out var inventory) || !inventory.BlitzEntries.Contains(blitz))
                return Task.CompletedTask;
        }
        else if (itemPurchased is BlitzMerchantEntry)
            return Task.CompletedTask;

        Flash();
        FreePurchaseActIndices.Add(Owner.RunState.CurrentActIndex);
        LastFreeFloor = Owner.RunState.TotalFloor;
        ShinGetterMerchantReactions.MarkFreePurchase(player, itemPurchased);
        ShinGetterMerchantVisuals.RefreshCurrentRoom();
        return Task.CompletedTask;
    }

    public override Task AfterRoomEntered(AbstractRoom room)
    {
        RefreshUsageStatus();

        return Task.CompletedTask;
    }

    private void RefreshUsageStatus()
    {
        if (IsMutable && Owner != null)
            Status = IsUsedThisAct ? RelicStatus.Disabled : RelicStatus.Normal;
    }
}
