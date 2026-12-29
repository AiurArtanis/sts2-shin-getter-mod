#nullable enable
using System;
using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using ShinGetterMod.Models.Cards;

namespace ShinGetterMod.Nodes.Combat;

internal static class NShinGetterSpriteAnimationStateMachine
{
    // A named start takes over the previous card without matching a card-specific Spine clip.
    internal const string OtherCardCast = "<other-card-cast>";
    private static readonly ConditionalWeakTable<AnimatedSprite2D, State> States = new();

    internal static int ActionVersion(AnimatedSprite2D sprite) => States.GetOrCreateValue(sprite).ActionVersion;

    public static bool TryPlay(AnimatedSprite2D sprite, string trigger) =>
        TryPlay(sprite, trigger, NShinGetterSpriteSequence.EnsureLoaded);

    public static bool TryPlay(
        AnimatedSprite2D sprite,
        string trigger,
        Action<AnimatedSprite2D, string> ensureLoaded,
        string? cardName = null)
    {
        string? animationName = trigger switch
        {
            "Attack" => NShinGetterSpriteSequence.AttackAnimationName,
            "HeavyAttack" => NShinGetterSpriteSequence.HeavyAttackAnimationName,
            "Cast" => NShinGetterSpriteSequence.CastAnimationName,
            "StonerSunshine" => NShinGetterSpriteSequence.StonerSunshineAnimationName,
            "Cyclone" => NShinGetterSpriteSequence.CycloneAnimationName,
            "DashV2" => NShinGetterSpriteSequence.DashV2AnimationName,
            "DrillAttack" => NShinGetterSpriteSequence.DrillAttackAnimationName,
            "ShiningSpark" => NShinGetterSpriteSequence.ShiningSparkAnimationName,
            "StarSlash" => NShinGetterSpriteSequence.StarSlashAnimationName,
            "Dash" => NShinGetterSpriteSequence.DashAnimationName,
            "Hit" => NShinGetterSpriteSequence.BlockAnimationName,
            "Block" => NShinGetterSpriteSequence.BlockAnimationName,
            "Dead" => NShinGetterSpriteSequence.DeathAnimationName,
            "Death" => NShinGetterSpriteSequence.DeathAnimationName,
            "Idle" => NShinGetterSpriteSequence.IdleAnimationName,
            _ => null,
        };

        if (animationName == null)
            return false;

        State state = States.GetOrCreateValue(sprite);
        // Idle can precede the next hit. A new card cannot inherit that hit's speed.
        float actionSpeed = state.NextActionSpeedScale;
        if (state.FollowupSource != null)
        {
            if (cardName == null && trigger == "Attack")
                actionSpeed = state.FollowupSpeed;
            if (cardName != null || trigger is "Attack" or "Dead" or "Death")
                state.FollowupSource = null;
        }
        if ((cardName == null && state.CardClip && sprite.IsPlaying()
                && sprite.Animation == state.ActiveOneShotAnimation
                && trigger is "Attack" or "HeavyAttack" or "Cast" or "Dash" or "Hit")
            || ShouldKeepActiveSpecialAnimation(sprite, state, trigger, newCard: cardName != null))
        {
            state.NextActionSpeedScale = 1f;
            return true;
        }

        // Radiated can damage its player immediately. Defer only Hit, never
        // lock out an anonymous attack or cast belonging to the next card.
        if (state.DeferCastHit && sprite.IsPlaying() && sprite.Animation == state.ActiveOneShotAnimation)
        {
            if (trigger == "Hit")
            {
                state.PendingHit = ensureLoaded;
                return true;
            }

            // Play alone resumes the same clock on a following native cast.
            if (trigger == "Cast" && cardName == null)
                sprite.SetFrameAndProgress(0, 0f);
        }

        state.DeferCastHit = cardName == OtherCardCast;
        state.PendingHit = null;
        NShinGetterSpine.Begin(sprite);
        string? clip = NShinGetterSpine.Select(sprite, cardName);
        state.CardClip = clip != null;
        animationName = clip ?? animationName;
        if (clip is null or "attack" or "cast" or "cyclone") ensureLoaded(sprite, animationName);
        EnsureSignalConnected(sprite, state);

        SpriteFrames? frames = sprite.SpriteFrames;
        if (frames == null || !frames.HasAnimation(animationName))
        {
            PlayIdle(sprite, state);
            return false;
        }

        if (animationName == NShinGetterSpriteSequence.IdleAnimationName)
        {
            PlayIdle(sprite, state);
            return true;
        }

        if (animationName == NShinGetterSpriteSequence.DeathAnimationName)
        {
            state.ActiveOneShotAnimation = string.Empty;
            state.NextActionSpeedScale = 1f;
            sprite.SpeedScale = 1f;
            sprite.Play(animationName);
            return true;
        }

        // A protected no-op also returns true. Only a real start owns later phase updates.
        state.ActionVersion++;
        state.ActiveOneShotAnimation = animationName;
        sprite.SpeedScale = clip switch
        {
            "getter_beam" => NShinGetterSpine.BeamRate,
            "daisetsuzan" => 1.91f / (1.27f + 0.32f),
            "plasma_drill_hurricane" when cardName == "SGC_HurricaneStrike" => 1.8f / 0.94f,
            "plasma_drill_hurricane" => 1.8f / 0.9f,
            "claw_slash" => 0.6f / (cardName == "SGC_Avalanche" ? 0.32f : 0.5f),
            "missile_storm" => 1.4833f / 0.75f,
            "grapple" => 0.8f / 0.45f,
            "drill_missile" => sprite.Name == "ShinDragon" ? 0.76f / 0.5f : 1.1167f / 0.5f,
            "shoulder_missile" => 1.0833f / 0.5f,
            _ => actionSpeed
        };
        state.NextActionSpeedScale = 1f;
        sprite.Play(animationName);
        // Hit and Block share the same clock. Play alone resumes that clock
        // when a second hit lands during a guard or a previous hit.
        if (cardName != null || trigger == "Hit") sprite.SetFrameAndProgress(0, 0f);
        return true;
    }

    internal static void ReactToDamage(AnimatedSprite2D sprite, Action<AnimatedSprite2D, string> ensureLoaded)
    {
        if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsOverOrEnding
            || !sprite.IsVisibleInTree() || sprite.IsQueuedForDeletion())
            return;

        if (IsKeepingAttack(sprite))
            States.GetOrCreateValue(sprite).PendingHit = ensureLoaded;
        else
            TryPlay(sprite, "Hit", ensureLoaded);
    }

    internal static bool IsKeepingAttack(AnimatedSprite2D sprite)
    {
        State state = States.GetOrCreateValue(sprite);
        return state.CardClip && sprite.IsPlaying() && sprite.Animation == state.ActiveOneShotAnimation
            || ShouldKeepActiveSpecialAnimation(sprite, state, "Attack");
    }

    internal static bool TryStartFreshAttack(AnimatedSprite2D sprite,
        Action<AnimatedSprite2D, string> ensureLoaded)
    {
        // TryPlay also returns true when preserving an old special action; that is not a new attack.
        if (IsKeepingAttack(sprite)
            || !TryPlay(sprite, "Attack", ensureLoaded)
            || sprite.Animation != NShinGetterSpriteSequence.AttackAnimationName
            || !sprite.IsPlaying())
            return false;

        sprite.SetFrameAndProgress(0, 0f);
        return sprite.Frame == 0 && sprite.FrameProgress == 0f;
    }

    internal static void QueueFollowupSpeed(AnimatedSprite2D sprite, ShinGetterCardBase source, float speedScale)
    {
        State state = States.GetOrCreateValue(sprite);
        state.FollowupSource = source;
        state.FollowupSpeed = speedScale;
    }

    internal static void ClearFollowupSpeed(AnimatedSprite2D sprite, ShinGetterCardBase source)
    {
        if (States.TryGetValue(sprite, out var state) && ReferenceEquals(state.FollowupSource, source))
            state.FollowupSource = null;
    }

    public static void QueueNextActionSpeed(AnimatedSprite2D sprite, float speedScale)
    {
        State state = States.GetOrCreateValue(sprite);
        state.FollowupSource = null;
        state.NextActionSpeedScale = Math.Max(0.05f, speedScale);
    }

    public static void PlayIdle(AnimatedSprite2D sprite) =>
        PlayIdle(sprite, NShinGetterSpriteSequence.EnsureIdleLoaded);

    public static void PlayIdle(AnimatedSprite2D sprite, Action<AnimatedSprite2D> ensureLoaded)
    {
        State state = States.GetOrCreateValue(sprite);
        EnsureSignalConnected(sprite, state);
        PlayIdle(sprite, state, ensureLoaded);
    }

    private static void EnsureSignalConnected(AnimatedSprite2D sprite, State state)
    {
        if (state.SignalConnected)
            return;

        sprite.Connect(AnimatedSprite2D.SignalName.AnimationFinished, Callable.From(() => OnAnimationFinished(sprite)));
        state.SignalConnected = true;
    }

    private static void OnAnimationFinished(AnimatedSprite2D sprite)
    {
        if (!GodotObject.IsInstanceValid(sprite))
            return;

        State state = States.GetOrCreateValue(sprite);
        if (string.IsNullOrEmpty(state.ActiveOneShotAnimation))
            return;

        if (sprite.Animation.ToString() != state.ActiveOneShotAnimation)
            return;

        PlayIdle(sprite, state);
    }

    private static bool ShouldKeepActiveSpecialAnimation(
        AnimatedSprite2D sprite,
        State state,
        string trigger,
        bool newCard = false)
    {
        bool star = NShinGetterStarSlashSequence.IsControlling(sprite);
        bool manual = star || NShinGetterShiningSparkSequence.IsControlling(sprite);
        // The next card owns a fresh track. Only an explicitly controlled
        // sequence can outlive this boundary, not an earlier Dragon attack.
        if (newCard && !manual) return false;
        if (manual && trigger == "StonerSunshine") return true;
        return (sprite.IsPlaying() || manual)
            && (trigger is "Attack" or "HeavyAttack" or "Cast" or "Dash" or "Hit"
                || star && trigger is "Block" or "Idle")
            && IsSpecialAnimation(state.ActiveOneShotAnimation);
    }

    private static bool IsSpecialAnimation(string animationName) =>
        animationName is NShinGetterSpriteSequence.CycloneAnimationName
            or NShinGetterSpriteSequence.DashV2AnimationName
            or NShinGetterSpriteSequence.DrillAttackAnimationName
            or NShinGetterSpriteSequence.ShiningSparkAnimationName
            or NShinGetterSpriteSequence.StarSlashAnimationName;

    private static void PlayIdle(AnimatedSprite2D sprite, State state, Action<AnimatedSprite2D>? ensureIdle = null)
    {
        // Manual specials can be paused; loading idle can itself change Animation.
        var pending = sprite.Animation == state.ActiveOneShotAnimation ? state.PendingHit : null;
        state.PendingHit = null;
        state.CardClip = false;
        state.DeferCastHit = false;
        state.ActiveOneShotAnimation = string.Empty;
        ensureIdle?.Invoke(sprite);
        if (pending != null && CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding
            && sprite.IsVisibleInTree() && sprite.Modulate.A > 0.01f
            && !sprite.IsQueuedForDeletion() && TryPlay(sprite, "Hit", pending))
            return;

        if (sprite.SpriteFrames?.HasAnimation(NShinGetterSpriteSequence.IdleAnimationName) == true)
        {
            sprite.SpeedScale = 1f;
            sprite.Frame = 0;
            sprite.Play(NShinGetterSpriteSequence.IdleAnimationName);
        }
    }

    private sealed class State
    {
        public int ActionVersion;
        public ShinGetterCardBase? FollowupSource;
        public float FollowupSpeed;
        public bool SignalConnected;
        public bool CardClip;
        public bool DeferCastHit;
        public Action<AnimatedSprite2D, string>? PendingHit;
        public string ActiveOneShotAnimation = string.Empty;
        public float NextActionSpeedScale = 1f;
    }
}
