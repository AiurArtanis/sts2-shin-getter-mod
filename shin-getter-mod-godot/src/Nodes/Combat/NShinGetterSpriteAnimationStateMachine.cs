#nullable enable
using System;
using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Combat;

namespace ShinGetterMod.Nodes.Combat;

internal static class NShinGetterSpriteAnimationStateMachine
{
    private static readonly ConditionalWeakTable<AnimatedSprite2D, State> States = new();

    public static bool TryPlay(AnimatedSprite2D sprite, string trigger) =>
        TryPlay(sprite, trigger, NShinGetterSpriteSequence.EnsureLoaded);

    public static bool TryPlay(
        AnimatedSprite2D sprite,
        string trigger,
        Action<AnimatedSprite2D, string> ensureLoaded,
        string? cardName = null,
        bool fromDamageResult = false)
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
        if ((cardName == null && state.CardClip && sprite.IsPlaying()
                && sprite.Animation == state.ActiveOneShotAnimation
                && trigger is "Attack" or "HeavyAttack" or "Cast" or "Dash" or "Hit")
            || ShouldKeepActiveSpecialAnimation(sprite, state, trigger, newCard: cardName != null))
        {
            state.NextActionSpeedScale = 1f;
            return true;
        }

        state.PendingHit = null;
        state.NativeHitStarted = false;
        NShinGetterSpine.Begin(sprite);
        string? clip = NShinGetterSpine.Select(sprite, cardName);
        state.CardClip = clip != null;
        animationName = clip ?? animationName;
        if (clip is null or "cast" or "cyclone") ensureLoaded(sprite, animationName);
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

        state.ActiveOneShotAnimation = animationName;
        sprite.SpeedScale = clip switch
        {
            "getter_beam" => NShinGetterSpine.BeamRate,
            "daisetsuzan" => 1.91f / (1.27f + 0.32f),
            "plasma_drill_hurricane" when cardName == "SGC_TornadoDrill" => 1.8f / 1.02f,
            "plasma_drill_hurricane" when cardName == "SGC_HurricaneStrike" => 1.8f / 0.94f,
            "plasma_drill_hurricane" => 1.8f / 0.9f,
            "claw_slash" => 0.6f / (cardName == "SGC_Avalanche" ? 0.32f : 0.5f),
            "missile_storm" => 1.4833f / 0.75f,
            "grapple" => 0.8f / 0.45f,
            "drill_missile" => sprite.Name == "ShinDragon" ? 0.76f / 0.5f : 1.1167f / 0.5f,
            "shoulder_missile" => 1.0833f / 0.5f,
            _ => state.NextActionSpeedScale
        };
        state.NextActionSpeedScale = 1f;
        sprite.Play(animationName);
        // Hit and Block share the same clock. Play alone resumes that clock
        // when a second hit lands during a guard or a previous hit.
        if (cardName != null || trigger == "Hit") sprite.SetFrameAndProgress(0, 0f);
        state.NativeHitStarted = trigger == "Hit" && !fromDamageResult;
        return true;
    }

    internal static void ReactToDamage(AnimatedSprite2D sprite, Action<AnimatedSprite2D, string> ensureLoaded)
    {
        if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsOverOrEnding
            || !sprite.IsVisibleInTree() || sprite.IsQueuedForDeletion())
            return;

        State state = States.GetOrCreateValue(sprite);
        // A successful SetAnimationTrigger prefix is optional. Consume its
        // acknowledgement once, never infer a hit from a guard animation alone.
        bool started = state.NativeHitStarted && sprite.IsPlaying()
            && sprite.Animation == NShinGetterSpriteSequence.BlockAnimationName;
        state.NativeHitStarted = false;
        if (started)
            return;

        if (IsKeepingAttack(sprite))
            state.PendingHit = ensureLoaded;
        else
            TryPlay(sprite, "Hit", ensureLoaded, fromDamageResult: true);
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

    public static void QueueNextActionSpeed(AnimatedSprite2D sprite, float speedScale)
    {
        State state = States.GetOrCreateValue(sprite);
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
        state.NativeHitStarted = false;
        state.CardClip = false;
        state.ActiveOneShotAnimation = string.Empty;
        ensureIdle?.Invoke(sprite);
        if (pending != null && CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding
            && sprite.IsVisibleInTree() && sprite.Modulate.A > 0.01f
            && !sprite.IsQueuedForDeletion() && TryPlay(sprite, "Hit", pending, fromDamageResult: true))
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
        public bool SignalConnected;
        public bool CardClip;
        public bool NativeHitStarted;
        public Action<AnimatedSprite2D, string>? PendingHit;
        public string ActiveOneShotAnimation = string.Empty;
        public float NextActionSpeedScale = 1f;
    }
}
