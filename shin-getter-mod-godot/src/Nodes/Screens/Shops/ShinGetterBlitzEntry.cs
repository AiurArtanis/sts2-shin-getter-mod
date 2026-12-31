#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs.History;
using ShinGetterMod.Models.Cards;
using ShinGetterMod.Models.Enchantments;
using ShinGetterMod.Models.Events;
using ShinGetterMod.Models.Potions;
using ShinGetterMod.Models.Relics;

namespace ShinGetterMod.Nodes.Screens.Shops;

internal sealed class ShinGetterBlitzEntry : BlitzMerchantEntry
{
    private readonly Func<Task<bool>> _claim;
    private readonly Func<IEnumerable<IHoverTip>> _tips;
    private readonly Func<LocString> _description;
    private readonly Func<bool>? _hasTarget;
    private readonly ModelId? _modelId;

    public override BlitzMerchantEntryType MerchantEntryType { get; }
    public override LocString Title => new("merchant_room", "SHIN_GETTER_BLITZ.title");
    // Recheck before UpdateEntries decides whether to preserve the last slot, not just on click.
    public override bool IsStocked => base.IsStocked && (_hasTarget?.Invoke() ?? true);
    internal bool IsWaitingForTarget => base.IsStocked && !IsStocked;
    public override LocString Description => IsWaitingForTarget
        ? new LocString("merchant_room", "SHIN_GETTER_BLITZ.no_target") : _description();
    protected override IEnumerable<IHoverTip> ExtraHoverTips => _tips();

    private ShinGetterBlitzEntry(Player player, BlitzMerchantEntryType type, Func<LocString> description,
        Func<Task<bool>> claim, Func<IEnumerable<IHoverTip>> tips, ModelId? modelId = null,
        Func<bool>? hasTarget = null) : base(player)
    {
        MerchantEntryType = type;
        _description = description;
        _hasTarget = hasTarget;
        _claim = claim;
        _tips = tips;
        _modelId = modelId;
    }

    protected override void UpdateEntry()
    {
        // A duplicate relic cannot be reclaimed. Deck targets can return on a later purchase;
        // leave their status reversible until native zero-choice cleanup disables them.
        if (MerchantEntryType == BlitzMerchantEntryType.Relic && IsWaitingForTarget)
            SetDisabled();
    }

    private bool _claiming;

    protected override async Task<bool> OnTrySelect()
    {
        if (_claiming || !IsStocked)
            return false;
        _claiming = true;
        try
        {
            return await _claim();
        }
        finally
        {
            _claiming = false;
        }
    }

    public override BlitzMerchantHistoryEntry GenerateHistoryEntry(bool wasPicked) =>
        new(MerchantEntryType, wasPicked) { modelId = _modelId };

    internal static IEnumerable<ShinGetterBlitzEntry> Options(Player player, Rng potionRng)
    {
        switch (player.RunState.CurrentActIndex)
        {
            case 0:
                // Direct invasion rewards only. Ordinary cards and generic random pools are not special awards.
                yield return Card<SGC_RescheduleTicket>(player);
                yield return Card<SGC_PressureBreath>(player);
                yield return Card<SGC_WispCoordinate>(player);
                yield return Card<SGC_PetalBreakthrough>(player);
                if (!player.Deck.Cards.Any(card => card is SGC_TripleCyclone))
                    yield return Card<SGC_TripleCyclone>(player, unique: true);
                if (!player.Deck.Cards.Any(card => card is SGC_DrillMissile))
                    yield return Card<SGC_DrillMissile>(player, unique: true);
                if (!player.Deck.Cards.Any(card => card is SGC_TabletOfTruth))
                    yield return Card<SGC_TabletOfTruth>(player, unique: true);
                if (!player.Deck.Cards.Any(card => card is SGC_Annotations))
                    yield return Card<SGC_Annotations>(player, unique: true);
                foreach (var relic in InvasionRelics(player))
                    if (relic != null)
                        yield return relic;
                if (Potions(player, potionRng) is { } potions)
                    yield return potions;
                break;
            case 1:
                yield return Card<SGC_SaintDragonRoar>(player);
                yield return Card<SGC_AntiEvolution>(player);
                yield return Card<SGC_BackupPlan>(player);
                yield return Card<SGC_DivineForm>(player);
                if (Enchant<SGE_Devolution>(player, "PRIMAL_GETTER", card => card.Type == CardType.Attack) is { } primal)
                    yield return primal;
                if (Enchant<SGE_Adaptation>(player, "FIRST_EVOLUTION",
                        card => card.Type is CardType.Attack or CardType.Skill or CardType.Power) is { } evolution)
                    yield return evolution;
                if (GetterUpgrades(player).Any())
                    yield return new(player, BlitzMerchantEntryType.CardUpgrade, () => Mandala("GUARDIAN_GOD"),
                        () => UpgradeGetters(player), () => Array.Empty<IHoverTip>(),
                        hasTarget: () => GetterUpgrades(player).Any());
                break;
            case 2:
                if (!player.Deck.Cards.Any(card => card is SGC_ShinForm))
                    yield return Card<SGC_ShinForm>(player, unique: true);
                if (player.GetRelic<SGR_GetterFurnace>() != null && player.GetRelic<SGR_EmperorsFragment>() == null)
                    yield return new(player, BlitzMerchantEntryType.Relic, () => Mandala("SOLAR_BATTLESHIP"),
                        () => ReplaceFurnace(player), () => HoverTipFactory.FromRelic<SGR_EmperorsFragment>(),
                        ModelDb.Relic<SGR_EmperorsFragment>().Id,
                        () => player.GetRelic<SGR_GetterFurnace>() != null && player.GetRelic<SGR_EmperorsFragment>() == null);
                break;
        }
    }

    private static LocString Mandala(string key) =>
        new("events", $"S_G_E_GETTER_MANDALA.pages.INITIAL.options.{key}.description");

    private static IEnumerable<ShinGetterBlitzEntry?> InvasionRelics(Player player)
    {
        yield return Relic<SGR_TripleWoodCarving>(player);
        yield return Relic<SGR_GoodCitizenCard>(player);
        yield return Relic<SGR_BeaconPrism>(player);
        yield return Relic<SGR_MycelialSilencer>(player);
        yield return Relic<SGR_SymbioticFilter>(player);
        yield return Relic<SGR_ActivatedSapphire>(player);
        yield return Relic<SGR_Ember>(player);
    }

    private static ShinGetterBlitzEntry? Relic<T>(Player player) where T : RelicModel
    {
        if (player.GetRelic<T>() != null)
            return null;
        LocString Describe()
        {
            var description = new LocString("merchant_room", "SHIN_GETTER_BLITZ.relic");
            description.Add("Relic", ModelDb.Relic<T>().Title);
            return description;
        }

        async Task<bool> Obtain()
        {
            if (player.GetRelic<T>() != null)
                return false;
            await RelicCmd.Obtain<T>(player);
            return true;
        }

        return new(player, BlitzMerchantEntryType.Relic, Describe, Obtain,
            () => HoverTipFactory.FromRelic<T>(), ModelDb.Relic<T>().Id, () => player.GetRelic<T>() == null);
    }

    private static ShinGetterBlitzEntry? Potions(Player player, Rng rng)
    {
        PotionModel[] pool =
        {
            ModelDb.Potion<SGR_GetterColdBrew>(), ModelDb.Potion<SGR_LuminescentPulse>(),
            ModelDb.Potion<SGR_PhaseCoolant>(), ModelDb.Potion<SGR_AdaptiveInk>(),
            ModelDb.Potion<SGR_MobilityCatalyst>()
        };
        var eligible = pool.Where(p => Hook.ShouldProcurePotion(player.RunState,
            player.Creature.CombatState, p.ToMutable(), player)).ToArray();
        if (eligible.Length == 0 || player.PotionSlots.Count == 0)
            return null;

        // Draw twice with replacement. Track each bottle separately even when the IDs match.
        var pending = new List<PotionModel>
        {
            eligible[rng.NextInt(eligible.Length)].ToMutable(),
            eligible[rng.NextInt(eligible.Length)].ToMutable()
        };
        async Task<bool> Offer()
        {
            var rewards = pending.Select(p => (Reward)new GiftPotion(p, player, pending)).ToList();
            await RewardsCmd.OfferCustom(player, rewards);
            return pending.Count == 0;
        }

        return new(player, BlitzMerchantEntryType.Potions,
            () => new LocString("merchant_room", pending.Count switch
            {
                0 => "SHIN_GETTER_BLITZ.potions_claimed",
                1 => "SHIN_GETTER_BLITZ.remaining_potion",
                _ => "SHIN_GETTER_BLITZ.potions"
            }),
            Offer, () => pending.Select(p => HoverTipFactory.FromPotion(p)));
    }

    private sealed class GiftPotion(PotionModel bottle, Player owner, List<PotionModel> pending)
        : PotionReward(bottle, owner)
    {
        protected override async Task<bool> OnSelect()
        {
            // Native PotionReward also returns true on NotAllowed. Only an actual grant counts.
            if (Potion is not { } current || !pending.Any(p => ReferenceEquals(p, current))
                || !await base.OnSelect() || !Player.PotionSlots.Any(p => ReferenceEquals(p, current)))
                return false;
            pending.RemoveAll(p => ReferenceEquals(p, current));
            return true;
        }

        // Closing the reward screen leaves unclaimed bottles in this merchant entry.
        public override void OnSkipped() { }
    }

    private static ShinGetterBlitzEntry Card<T>(Player player, bool unique = false) where T : CardModel
    {
        bool HasTarget() => !unique || !player.Deck.Cards.Any(card => card is T);

        LocString Describe()
        {
            var description = new LocString("merchant_room", "SHIN_GETTER_BLITZ.add_card");
            description.Add("Card", ModelDb.Card<T>().Title);
            return description;
        }

        async Task<bool> Add()
        {
            var result = await CardPileCmd.Add(player.RunState.CreateCard<T>(player), PileType.Deck);
            if (result.success)
                CardCmd.PreviewCardPileAdd(result, 2f);
            return result.success;
        }

        return new(player, BlitzMerchantEntryType.CardRewards, Describe, Add,
            () => new IHoverTip[] { HoverTipFactory.FromCard<T>() }, ModelDb.Card<T>().Id, HasTarget);
    }

    private static ShinGetterBlitzEntry? Enchant<T>(Player player, string key, Func<CardModel, bool> filter)
        where T : EnchantmentModel
    {
        var enchantment = ModelDb.Enchantment<T>();
        bool HasTarget() => player.Deck.Cards.Any(card => filter(card) && enchantment.CanEnchant(card));
        if (!HasTarget())
            return null;
        return new(player, BlitzMerchantEntryType.CardEnchant, () => Mandala(key),
            () => SGE_GetterMandala.EnchantCards<T>(player, filter, cancelable: true),
            () => HoverTipFactory.FromEnchantment<T>(), enchantment.Id, HasTarget);
    }

    // Match the Getter family by stable ID; a remote player's translated title must not alter the roll.
    private static IEnumerable<CardModel> GetterUpgrades(Player player) => player.Deck.Cards
        .Where(card => card.IsUpgradable && card.Id.Entry.Contains("GETTER", StringComparison.Ordinal));

    private static Task<bool> UpgradeGetters(Player player)
    {
        var cards = GetterUpgrades(player).ToList();
        if (cards.Count == 0)
            return Task.FromResult(false);
        CardCmd.Upgrade(cards, CardPreviewStyle.EventLayout);
        return Task.FromResult(true);
    }

    private static async Task<bool> ReplaceFurnace(Player player)
    {
        if (player.GetRelic<SGR_GetterFurnace>() is not { } furnace || player.GetRelic<SGR_EmperorsFragment>() != null)
            return false;
        await RelicCmd.Replace(furnace, SGR_EmperorsFragment.CreateFrom(furnace));
        return true;
    }
}
