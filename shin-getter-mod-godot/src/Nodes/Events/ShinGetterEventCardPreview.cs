#nullable enable
using System;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace ShinGetterMod.Nodes.Events;

// CardCmd.PreviewCardPileAdd returns no cancellation handle. Keep only the
// EventLayout entrance tween here so it cannot launch a flight in the next room.
internal static class ShinGetterEventCardPreview
{
    internal static void Show(CardPileAddResult added, EventRoom room)
    {
        CardModel card = added.cardAdded;
        if (!added.success || NonInteractiveMode.IsActive || !NGame.IsMainThread() || CombatManager.Instance.IsEnding
            || !LocalContext.IsMine(card) || card.Pile is not { Type: PileType.Deck } deck)
            return;

        var run = card.Owner.RunState;
        var manager = RunManager.Instance;
        var ui = NRun.Instance?.GlobalUi;
        if (ui == null || !ui.EventCardPreviewContainer.IsInsideTree() || !ui.EventCardPreviewContainer.IsNodeReady()
            || ui.EventCardPreviewContainer.IsQueuedForDeletion()
            || ui.CardPreviewContainer.GetChildCount() + ui.MessyCardPreviewContainer.GetChildCount()
             + ui.EventCardPreviewContainer.GetChildCount() + ui.GridCardPreviewContainer.GetChildCount() > 50)
            return;

        // Proceed opens the map immediately. RoomExited may be many seconds
        // later, after the player has chosen the next map point.
        var map = ui.MapScreen;
        if (map.IsOpen)
        {
            deck.InvokeCardAddFinished();
            return;
        }

        NCard? node = NCard.Create(card);
        if (node == null) return;
        Tween? entrance = null;
        bool detached = false;
        bool deckRefreshed = false;

        bool IsCurrent() => !detached && !manager.IsCleaningUp && !map.IsOpen
            && ReferenceEquals(manager.DebugOnlyGetState(), run) && ReferenceEquals(run.CurrentRoom, room)
            && ReferenceEquals(card.Pile, deck) && ReferenceEquals(node.Model, card)
            && node.IsInsideTree() && !node.IsQueuedForDeletion();

        void OnDeckRefreshed() => deckRefreshed = true;

        void Detach()
        {
            detached = true;
            manager.RoomExited -= Cancel;
            map.Opened -= Cancel;
            deck.CardAddFinished -= OnDeckRefreshed;
            node.TreeExiting -= Detach;
            // Pooled NCards can re-enter the tree. A paused, bound tween must
            // never resume with a different card on a later checkout.
            if (GodotObject.IsInstanceValid(entrance) && entrance.IsValid()) entrance.Kill();
        }

        void Cancel()
        {
            if (detached) return;
            try
            {
                Detach();
                // During flight the native NCardFlyVfx owns its trail and listens
                // for this exact card's TreeExited. Never clear shared containers.
                if (ReferenceEquals(node.Model, card)) node.QueueFreeSafely();
                // The native flight normally signals the top bar on arrival.
                if (!deckRefreshed && !manager.IsCleaningUp && ReferenceEquals(manager.DebugOnlyGetState(), run)
                    && ReferenceEquals(card.Pile, deck))
                    deck.InvokeCardAddFinished();
            }
            catch (Exception ex) { Log.Error($"ShinGetter event preview cleanup failed: {ex}"); }
        }

        void FlashModifiers()
        {
            if (!IsCurrent()) { Cancel(); return; }
            if (added.modifyingModels == null) return;
            foreach (var model in added.modifyingModels)
            {
                if (model is not RelicModel relic) continue;
                relic.Flash();
                if (!IsCurrent()) { Cancel(); return; }
                node.FlashRelicOnCard(relic);
            }
        }

        void Fly()
        {
            if (!IsCurrent()) { Cancel(); return; }
            var trails = ui.TopBar.TrailContainer;
            // Only attach synchronously. A deferred add could outlive this room.
            if (!trails.IsInsideTree() || !trails.IsNodeReady() || trails.IsQueuedForDeletion())
            {
                Cancel();
                return;
            }
            var flight = NCardFlyVfx.Create(node, PileType.Deck, true, card.Owner.Character.TrailPath);
            if (flight == null) { Cancel(); return; }
            trails.AddChildSafely(flight);
        }

        void Present(Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                Cancel();
                Log.Error($"ShinGetter event card preview failed: {ex}");
            }
        }

        Present(() =>
        {
            node.TreeExiting += Detach;
            manager.RoomExited += Cancel;
            map.Opened += Cancel;
            deck.CardAddFinished += OnDeckRefreshed;
            ui.EventCardPreviewContainer.AddChildSafely(node);
            if (!IsCurrent()) { Cancel(); return; }
            node.UpdateVisuals(PileType.Deck, CardPreviewMode.Normal);
            if (detached) return;

            // Same scale, timing and modifier order as native EventLayout.
            entrance = node.CreateTween();
            entrance.TweenProperty(node, "scale", Vector2.One, 0.25).From(Vector2.Zero)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            entrance.TweenCallback(Callable.From(() => Present(FlashModifiers)));
            entrance.TweenCallback(Callable.From(() => Present(Fly))).SetDelay(1.2f);
        });
    }
}
