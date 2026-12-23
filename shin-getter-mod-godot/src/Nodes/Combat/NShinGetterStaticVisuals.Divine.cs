#nullable enable
using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;
using ShinGetterMod.Audio;

namespace ShinGetterMod.Nodes.Combat;

public static partial class NShinGetterStaticVisuals
{
    internal const string DivineShader = "res://shaders/shin_getter_divine.gdshader";

    internal static async Task PlayDivineForm(Creature creature)
    {
        if (NonInteractiveMode.IsActive) return;
        try
        {
            if (creature.Player?.RunState.CurrentRoom is CombatRoom room && room.CombatState == creature.CombatState)
                ShinGetterEncounterMusicService.PlayDivineStorm(room);
        }
        catch (Exception ex) { Log.Warn($"ShinGetter STORM unavailable: {ex.Message}"); }

        Node2D? aura = null;
        ShaderMaterial? coating = null;
        Tween? tween = null;
        try
        {
            if (!TryGetFormSprites(creature, out var visuals, out var sprites)
                || sprites.GetterOne.Node is not AnimatedSprite2D host) return;
            await SwitchTo(visuals, sprites, sprites.GetterOne, animate: false, 1f);
            if (GD.Load<Shader>(DivineShader) is not { } shader) return;
            coating = new ShaderMaterial { Shader = shader };
            coating.SetShaderParameter("center_y", host.GlobalPosition.Y);
            coating.SetShaderParameter("height", Mathf.Abs(host.GlobalScale.Y) * 610f);
            NShinGetterSpine.SetDivineMaterial(host, coating);
            if (SaveManager.Instance.PrefsSave.FastMode == FastModeType.Instant) return;

            // A rising pair of elliptical energy rings follows the armor wave.
            // Child of the original sprite, never a separate animated actor.
            const float seconds = 1.05f;
            coating.SetShaderParameter("progress", 0f);
            // The one-shot inherits the regular Spine playback clock, death
            // interruption and return to idle. Missing rigs keep the sprite FX.
            if (NShinGetterSpine.Prepare(host, "divine_form") != null)
            {
                NShinGetterSpriteAnimationStateMachine.QueueNextActionSpeed(host, 1f);
                TryPlayCardAction(creature, "Cast", "SGC_DivineForm");
            }
            aura = new Node2D { Name = "DivineAura" };
            host.AddChild(aura);
            tween = aura.CreateTween().SetParallel();
            tween.TweenMethod(Callable.From<float>(progress =>
            {
                if (!GodotObject.IsInstanceValid(host) || !GodotObject.IsInstanceValid(coating)) return;
                coating.SetShaderParameter("center_y", host.GlobalPosition.Y);
                coating.SetShaderParameter("height", Mathf.Abs(host.GlobalScale.Y) * 610f);
                coating.SetShaderParameter("progress", progress);
            }), 0f, 1f, seconds);
            for (int i = 0; i < 2; i++)
            {
                var ring = new Line2D
                {
                    Position = new Vector2(-35f, 300f),
                    Width = i == 0 ? 8f : 3f,
                    DefaultColor = i == 0 ? new Color(0.09f, 0.85f, 0.98f) : Colors.White,
                    Closed = true,
                    Modulate = Colors.Transparent,
                };
                aura.AddChild(ring);
                for (int j = 0; j < 64; j++)
                    ring.AddPoint(Vector2.FromAngle(Mathf.Tau * j / 64f) * new Vector2(335f, 62f));
                float delay = 0.16f + i * 0.06f;
                tween.TweenProperty(ring, "position:y", -310f, 0.66f).SetDelay(delay);
                tween.TweenProperty(ring, "modulate", Colors.White, 0.13f).SetDelay(delay);
                tween.TweenProperty(ring, "modulate", Colors.Transparent, 0.19f).From(Colors.White).SetDelay(delay + 0.47f);
            }
            await Cmd.CustomScaledWait(seconds, seconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warn($"ShinGetter Divine visual unavailable: {ex.Message}");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(tween) && tween.IsValid()) tween.Kill();
            if (GodotObject.IsInstanceValid(aura)) aura.QueueFree();
            if (GodotObject.IsInstanceValid(coating)) coating.SetShaderParameter("progress", 1f);
        }
    }

    internal static void ClearDivineForm(Creature owner)
    {
        if (!NonInteractiveMode.IsActive && TryGetRawFormSprites(owner, out _, out var sprites)
            && sprites.GetterOne.Node is AnimatedSprite2D host
            && host.Material is ShaderMaterial coating && coating.Shader?.ResourcePath == DivineShader)
            NShinGetterSpine.SetDivineMaterial(host, null);
    }
}
