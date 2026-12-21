#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Runs.History;
using ShinGetterMod.Models.Cards;
using ShinGetterMod.Models.Enchantments;
using ShinGetterMod.Models.Events;
using ShinGetterMod.Models.Relics;

namespace ShinGetterMod.Nodes.Screens.Shops;

internal sealed class ShinGetterBlitzEntry : BlitzMerchantEntry
{
    private readonly Func<Task<bool>> _claim;
    private readonly Func<IEnumerable<IHoverTip>> _tips;
    private readonly Func<LocString> _description;
    private readonly ModelId? _modelId;

    public override BlitzMerchantEntryType MerchantEntryType { get; }
    public override LocString Title => new("merchant_room", "SHIN_GETTER_BLITZ.title");
    public override LocString Description => _description();
    protected override IEnumerable<IHoverTip> ExtraHoverTips => _tips();

    private ShinGetterBlitzEntry(Player player, BlitzMerchantEntryType type, Func<LocString> description,
        Func<Task<bool>> claim, Func<IEnumerable<IHoverTip>> tips, ModelId? modelId = null) : base(player)
    {
        MerchantEntryType = type;
        _description = description;
        _claim = claim;
        _tips = tips;
        _modelId = modelId;
    }

    protected override Task<bool> OnTrySelect() => _claim();

    public override BlitzMerchantHistoryEntry GenerateHistoryEntry(bool wasPicked) =>
        new(MerchantEntryType, wasPicked) { modelId = _modelId };

    internal static IEnumerable<ShinGetterBlitzEntry> Options(Player player)
    {
        switch (player.RunState.CurrentActIndex)
        {
            case 0:
                // Only direct event-invasion awards, not relic grants or transformed status cards.
                yield return Card<SGC_RescheduleTicket>(player);
                yield return Card<SGC_PressureBreath>(player);
                yield return Card<SGC_WispCoordinate>(player);
                yield return Card<SGC_PetalBreakthrough>(player);
                yield return Card<SGC_TripleCyclone>(player);
                yield return Card<SGC_DrillMissile>(player);
                yield return Card<SGC_TabletOfTruth>(player);
                yield return Card<SGC_Annotations>(player);
                break;
            case 1:
                yield return Card<SGC_SaintDragonRoar>(player);
                yield return Card<SGC_AntiEvolution>(player);
                yield return Card<SGC_BackupPlan>(player);
                if (Enchant<SGE_Devolution>(player, "PRIMAL_GETTER", card => card.Type == CardType.Attack) is { } primal)
                    yield return primal;
                if (Enchant<SGE_Adaptation>(player, "FIRST_EVOLUTION",
                        card => card.Type is CardType.Attack or CardType.Skill or CardType.Power) is { } evolution)
                    yield return evolution;
                if (GetterUpgrades(player).Any())
                    yield return new(player, BlitzMerchantEntryType.CardUpgrade, () => Mandala("GUARDIAN_GOD"),
                        () => UpgradeGetters(player), () => Array.Empty<IHoverTip>());
                break;
            case 2:
                if (!player.Deck.Cards.Any(card => card is SGC_ShinForm))
                    yield return Card<SGC_ShinForm>(player);
                if (player.GetRelic<SGR_GetterFurnace>() != null && player.GetRelic<SGR_EmperorsFragment>() == null)
                    yield return new(player, BlitzMerchantEntryType.Relic, () => Mandala("SOLAR_BATTLESHIP"),
                        () => ReplaceFurnace(player), () => HoverTipFactory.FromRelic<SGR_EmperorsFragment>(),
                        ModelDb.Relic<SGR_EmperorsFragment>().Id);
                break;
        }
    }

    private static LocString Mandala(string key) =>
        new("events", $"S_G_E_GETTER_MANDALA.pages.INITIAL.options.{key}.description");

    private static ShinGetterBlitzEntry Card<T>(Player player) where T : CardModel
    {
        LocString Describe()
        {
            var description = new LocString("merchant_room", "SHIN_GETTER_BLITZ.add_card");
            description.Add("Card", ModelDb.Card<T>().Title);
            return description;
        }

        async Task<bool> Add()
        {
            if (typeof(T) == typeof(SGC_ShinForm) && player.Deck.Cards.Any(card => card is SGC_ShinForm))
                return false;
            var result = await CardPileCmd.Add(player.RunState.CreateCard<T>(player), PileType.Deck);
            if (result.success)
                CardCmd.PreviewCardPileAdd(result, 2f);
            return result.success;
        }

        return new(player, BlitzMerchantEntryType.CardRewards, Describe, Add,
            () => new IHoverTip[] { HoverTipFactory.FromCard<T>() }, ModelDb.Card<T>().Id);
    }

    private static ShinGetterBlitzEntry? Enchant<T>(Player player, string key, Func<CardModel, bool> filter)
        where T : EnchantmentModel
    {
        var enchantment = ModelDb.Enchantment<T>();
        if (!player.Deck.Cards.Any(card => filter(card) && enchantment.CanEnchant(card)))
            return null;
        return new(player, BlitzMerchantEntryType.CardEnchant, () => Mandala(key),
            () => SGE_GetterMandala.EnchantCards<T>(player, filter, cancelable: true),
            () => HoverTipFactory.FromEnchantment<T>(), enchantment.Id);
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
