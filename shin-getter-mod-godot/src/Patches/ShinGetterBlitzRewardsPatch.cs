#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using ShinGetterMod.Models.Characters;
using ShinGetterMod.Models.Relics;
using ShinGetterMod.Nodes.Screens.Shops;

namespace ShinGetterMod.Patches;

[HarmonyPatch]
internal static class ShinGetterBlitzRewardsPatch
{
    private static bool IsEligible(Player player) =>
        player.Character is ShinGetter && player.RunState.GameMode == GameMode.Blitz;

    // Seeded per player and floor, without advancing the native shop or shared chest streams.
    private static Rng ForRoom(Player player, string purpose) =>
        new(player.RunState.Rng.Seed,
            $"ShinGetter.Blitz.{purpose}.{player.RunState.GetPlayerSlotIndex(player)}.{player.RunState.CurrentActIndex}.{player.RunState.TotalFloor}");

    [HarmonyPatch(typeof(MerchantInventory), "GetBlitzEntries")]
    [HarmonyPostfix]
    private static void AddChoice(Player player, List<BlitzMerchantEntry> __result)
    {
        // Before Setup assigns synchronized IDs and subscribes to successful purchases.
        if (!IsEligible(player) || __result.Count != 6)
            return;

        var options = ShinGetterBlitzEntry.Options(player, ForRoom(player, "potions")).ToList();
        if (options.Count > 0)
            __result.Add(options[ForRoom(player, "merchant").NextInt(options.Count)]);
    }

    // A temporarily targetless gift keeps Available so a later purchase can restore it.
    // Native input still reaches PurchaseLocalEntry and would send even without stock.
    [HarmonyPatch(typeof(MerchantSynchronizer), nameof(MerchantSynchronizer.PurchaseLocalEntry))]
    [HarmonyPrefix]
    private static bool CheckLocalGift(MerchantEntry entry, ref Task<bool> __result)
    {
        if (entry is not ShinGetterBlitzEntry { Id: not null, IsWaitingForTarget: true })
            return true;

        __result = Task.FromResult(false);
        return false;
    }

    // Recheck on each peer after the vote await, before the unsupported out-of-stock dialogue.
    // Actual Used/Disabled entries and other purchases retain the original native checks.
    [HarmonyPatch(typeof(MerchantEntry), nameof(MerchantEntry.OnTryPurchaseUnsynchronized),
        new[] { typeof(MerchantInventory), typeof(bool) })]
    [HarmonyPrefix]
    private static bool CheckSyncedGift(MerchantEntry __instance, MerchantInventory? inventory, ref Task<bool> __result)
    {
        if (__instance is not ShinGetterBlitzEntry { IsWaitingForTarget: true } gift
            || inventory?.BlitzEntries.Contains(gift) != true)
            return true;

        __result = Task.FromResult(false);
        return false;
    }

    // Native UpdateEntries spends a choice for every Blitz purchase before refreshing the UI.
    // Keep the synchronized purchase, history and completion subscribers, but skip that debit.
    [HarmonyPatch(typeof(MerchantInventory), "UpdateEntries")]
    [HarmonyPrefix]
    private static bool RefreshGift(MerchantInventory __instance, MerchantEntry boughtEntry)
    {
        if (boughtEntry is not ShinGetterBlitzEntry)
        {
            // The last normal purchase would disable every remaining slot, including the gift.
            // TwoMoreChoices has already credited its bonus before this callback.
            if (boughtEntry is not BlitzMerchantEntry || __instance.BlitzChoicesRemaining != 1
                || !__instance.BlitzEntries.Any(e => e is ShinGetterBlitzEntry && e.IsStocked))
                return true;

            __instance.BlitzChoicesRemaining--;
            foreach (var slot in __instance.BlitzEntries)
                if (slot is not ShinGetterBlitzEntry && slot.IsStocked)
                    slot.SetDisabled();
        }

        foreach (var entry in __instance.AllEntries)
            entry.OnMerchantInventoryUpdated();
        return false;
    }

    [HarmonyPatch(typeof(MerchantInventory), nameof(MerchantInventory.CreateForBlitzMerchant))]
    [HarmonyPostfix]
    private static void ApplyCertificate(Player player, MerchantInventory __result)
    {
        if (IsEligible(player) && player.GetRelic<SGR_GoodCitizenCard>() is { IsUsedUp: false } permit)
            permit.GrantBlitzChoice(__result);
    }

    // TreasureRoom.DoExtraRewardsIfNeeded generates one personal set per player before shared voting.
    [HarmonyPatch(typeof(RewardsSet), nameof(RewardsSet.WithRewardsFromRoom))]
    [HarmonyPostfix]
    private static void AddTreasure(RewardsSet __instance, AbstractRoom room)
    {
        Player player = __instance.Player;
        var run = player.RunState;
        if (room is not TreasureRoom || !IsEligible(player) || run.CurrentActIndex < 1)
            return;

        var rng = ForRoom(player, "treasure");
        if (rng.NextInt(2) != 0)
            return;

        var excluded = player.Relics.Select(relic => relic.Id).ToHashSet();
        foreach (var point in run.MapPointHistory.SelectMany(act => act))
        {
            foreach (var stats in point.PlayerStats.Where(stats => stats.PlayerId == player.NetId))
            {
                excluded.UnionWith(stats.RelicsRemoved);
                excluded.UnionWith(stats.RelicChoices.Where(choice => choice.wasPicked).Select(choice => choice.choice));
            }
        }
        foreach (var reward in __instance.Rewards.OfType<RelicReward>())
            if (reward.Relic != null)
                excluded.Add(reward.Relic.Id);
        if (RunManager.Instance.TreasureRoomRelicSynchronizer.CurrentRelics is { } shared)
            excluded.UnionWith(shared.Select(relic => relic.Id));

        // The normal pool repeats weighted relics. Here each unowned ID gets one ticket, including events.
        var furnace = player.GetRelic<SGR_GetterFurnace>();
        var candidates = player.Character.RelicPool.AllRelics
            .OfType<ShinGetterRelicBase>()
            .Where(relic => relic is not SGR_GetterFurnace && !excluded.Contains(relic.Id)
                && (relic is not SGR_EmperorsFragment || furnace != null))
            .DistinctBy(relic => relic.Id).ToList();
        if (candidates.Count == 0)
            return;

        var chosen = candidates[rng.NextInt(candidates.Count)];
        __instance.Rewards.Add(chosen is SGR_EmperorsFragment
            ? new FragmentReward(player, furnace!)
            : new RelicReward(chosen.ToMutable(), player));
    }

    // The fragment upgrades the furnace in place, preserving its saved progression.
    private sealed class FragmentReward(Player player, SGR_GetterFurnace furnace)
        : RelicReward(SGR_EmperorsFragment.CreateFrom(furnace), player)
    {
        protected override async Task<bool> OnSelect()
        {
            if (Player.GetRelic<SGR_GetterFurnace>() != furnace || Player.GetRelic<SGR_EmperorsFragment>() != null)
                return false;
            await RelicCmd.Replace(furnace, Relic!);
            return true;
        }

        public override void OnSkipped()
        {
            if (!SuccessfullySelected)
                base.OnSkipped();
        }
    }
}
