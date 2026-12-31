#nullable enable
using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;
using ShinGetterMod.Audio;

namespace ShinGetterMod.Nodes.Combat;

public static partial class NShinGetterStaticVisuals
{
    internal const string DivineShader = "res://shaders/shin_getter_divine.gdshader";
    private const float DivineSeconds = 3.2f;

    internal static async Task PlayDivineForm(Creature creature)
    {
        if (NonInteractiveMode.IsActive) return;
        try
        {
            if (creature.Player?.RunState.CurrentRoom is CombatRoom room && room.CombatState == creature.CombatState)
                ShinGetterEncounterMusicService.PlayDivineStorm(room);
        }
        catch (Exception ex) { Log.Warn($"ShinGetter STORM unavailable: {ex.Message}"); }

        AnimatedSprite2D? actor = null;
        Node2D? back = null, front = null;
        NShinGetterSpine? driver = null;
        ShaderMaterial? coating = null;
        Action<float>? sample = null;
        float? pausedSpeed = null;
        int version = -1;
        try
        {
            var combatRoom = NCombatRoom.Instance;
            if (!TryGetFormSprites(creature, out var visuals, out var sprites)
                || sprites.GetterOne.Node is not AnimatedSprite2D host) return;
            actor = host;
            await SwitchTo(visuals, sprites, sprites.GetterOne, animate: false, 1f);
            if (!GodotObject.IsInstanceValid(host) || !host.IsInsideTree() || host.IsQueuedForDeletion()
                || !ReferenceEquals(combatRoom, NCombatRoom.Instance)
                || GD.Load<Shader>(DivineShader) is not { } shader) return;
            coating = new ShaderMaterial { Shader = shader };
            coating.SetShaderParameter("progress", 0f);
            NShinGetterSpine.SetDivineMaterial(host, coating);
            if (SaveManager.Instance.PrefsSave.FastMode == FastModeType.Instant) return;

            driver = NShinGetterSpine.Attach(host);
            if (driver == null || NShinGetterSpine.Prepare(host, "divine_form") == null)
            {
                // Only the legacy sprite path lacks a Spine track and bone sockets.
                using var tween = host.CreateTween();
                tween.TweenMethod(Callable.From<float>(p =>
                    NShinGetterSpine.UpdateDivineCoating(host, coating, p)), 0f, 1f, DivineSeconds);
                try { await Cmd.CustomScaledWait(DivineSeconds, DivineSeconds); }
                finally { if (tween.IsValid()) tween.Kill(); }
                return;
            }
            NShinGetterSpriteAnimationStateMachine.QueueNextActionSpeed(host, 1f);
            if (!TryPlayCardAction(creature, "Cast", "SGC_DivineForm") || host.Animation != "divine_form") return;
            version = NShinGetterSpriteAnimationStateMachine.ActionVersion(host);
            back = new Node2D { Name = "DivineRays", ShowBehindParent = true };
            front = new Node2D
            {
                Name = "DivineFlash",
                Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add }
            };
            host.AddChild(back);
            host.AddChild(front);
            var glow = DivineGlow(false);
            var aura = DivineGlow(true);
            float time = 0f;
            back.Draw += () => DrawDivineBurst(back, driver.DivineRig, host, time, aura, true);
            front.Draw += () => DrawDivineBurst(front, driver.DivineRig, host, time, glow, false);

            // The driver samples after update_skeleton. Pose, sockets, paint
            // and discharges all use track 0, including pauses and speed changes.
            sample = seconds =>
            {
                if (host.Material != coating || !GodotObject.IsInstanceValid(back)
                    || !GodotObject.IsInstanceValid(front)) return;
                time = seconds;
                NShinGetterSpine.UpdateDivineCoating(host, coating, seconds / DivineSeconds);
                back.QueueRedraw();
                front.QueueRedraw();
            };
            driver.DivineSample += sample;
            float budget = DivineSeconds + 1f;
            while (budget > 0f && GodotObject.IsInstanceValid(host) && !host.IsQueuedForDeletion()
                && host.IsVisibleInTree() && host.Modulate.A > 0.01f && host.Material == coating
                && host.Animation == "divine_form" && host.IsPlaying()
                && version == NShinGetterSpriteAnimationStateMachine.ActionVersion(host)
                && ReferenceEquals(combatRoom, NCombatRoom.Instance) && creature.IsAlive
                && !CombatManager.Instance.IsOverOrEnding && SaveManager.Instance.PrefsSave.FastMode != FastModeType.Instant)
            {
                if (CombatManager.Instance.IsPaused)
                {
                    pausedSpeed ??= host.SpeedScale;
                    host.SpeedScale = 0f;
                }
                else
                {
                    if (pausedSpeed is { } speed) host.SpeedScale = speed;
                    pausedSpeed = null;
                    budget -= 0.02f;
                }
                await Cmd.Wait(0.02f, ignoreCombatEnd: true);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warn($"ShinGetter Divine visual unavailable: {ex.Message}");
        }
        finally
        {
            if (driver != null && sample != null) driver.DivineSample -= sample;
            if (GodotObject.IsInstanceValid(front)) { front.Visible = false; front.QueueFree(); }
            if (GodotObject.IsInstanceValid(back)) { back.Visible = false; back.QueueFree(); }
            if (GodotObject.IsInstanceValid(actor) && GodotObject.IsInstanceValid(coating))
            {
                if (pausedSpeed is { } speed && actor.Animation == "divine_form" && actor.SpeedScale == 0f
                    && version == NShinGetterSpriteAnimationStateMachine.ActionVersion(actor))
                    actor.SpeedScale = speed;
                NShinGetterSpine.UpdateDivineCoating(actor, coating, 1f);
            }
        }
    }

    private static GradientTexture2D DivineGlow(bool aura) => new()
    {
        Width = 128, Height = 128,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
        Gradient = new Gradient
        {
            Offsets = aura ? new[] { 0f, 0.56f, 1f } : new[] { 0f, 0.19f, 0.44f, 1f },
            Colors = aura ? new[] { new Color("a8ffbd"), new Color("00ffc6"), new Color("00d59500") }
                : new[] { Colors.White, new Color("b9ffea"), new Color("00ffaeaa"), new Color("00eaa500") }
        }
    };

    private static float DivineUnit(float value) => Mathf.Clamp(value, 0f, 1f);

    private static void DrawDivineBurst(Node2D layer, Node2D? rig, AnimatedSprite2D host,
        float t, Texture2D glow, bool behind)
    {
        if (!GodotObject.IsInstanceValid(rig) || !rig.IsInsideTree() || !rig.Visible || t < 0.12f || t >= 2.85f) return;
        Transform2D inverse = layer.GlobalTransform.AffineInverse();
        Transform2D At(string bone) => inverse * rig.Call("get_global_bone_transform", bone).AsTransform2D();
        float sx = host.FlipH ? -1f : 1f;
        float sy = host.FlipV ? -1f : 1f;
        if (behind)
        {
            layer.DrawSetTransform(new Vector2(At("pelvis").Origin.X, host.Offset.Y + sy * 267f), 0, new Vector2(sx, sy));
            DrawDivineWake(layer, glow, t);
            layer.DrawSetTransform(Vector2.Zero);
            return;
        }
        if (t > 2.76f) return;
        float Pulse(float a, float b, float c) => DivineUnit((t - a) / (b - a)) * DivineUnit((c - t) / (c - b));
        void Star(Vector2 center, float x, float y, float alpha, float angle = 0f)
        {
            if (alpha <= 0f) return;
            layer.DrawSetTransform(center, angle);
            layer.DrawTextureRect(glow, new Rect2(-x, -y, 2f * x, 2f * y), false, new Color(Colors.White, alpha));
            layer.DrawSetTransform(Vector2.Zero);
        }
        var eye = At("fx_eye");
        var chest = At("fx_chest").Origin;
        float flash = Pulse(0.12f, 0.22f, 0.58f);
        Star(eye.Origin, 48, 6, flash, eye.Rotation);
        Star(eye.Origin, 18, 17, flash);
        Star(eye.Origin, 42, 48, 0.88f * Pulse(0.21f, 0.45f, 0.71f));
        Star(eye.Origin, 83, 2.2f, Pulse(0.43f, 0.48f, 0.63f));
        Star(chest, 51, 50, 0.75f * Pulse(0.67f, 0.86f, 1.04f));
        float bang = Pulse(1.99f, 2.11f, 2.37f);
        Star(chest, 76, 76, 0.66f * bang);
        Star(chest, 166, 4, bang);

        // Local 30 Hz discharge seed. Never consume combat or run randomness.
        uint seed = 191u + (uint)(t * 30f);
        float Next() => (seed = unchecked(1664525u * seed + 1013904223u)) / 4294967296f;
        void Arc(Vector2 a, Vector2 b, float spread, float light)
        {
            var q = new Vector2[7];
            q[0] = a;
            q[6] = b;
            for (int i = 1; i < 6; i++)
                q[i] = a.Lerp(b, i / 6f) + new Vector2(sx * (Next() - 0.5f), sy * (Next() - 0.5f)) * spread;
            layer.DrawPolyline(q, new Color("00ffa6", 0.26f * light), 10f, true);
            layer.DrawPolyline(q, new Color("32ffbc", 0.72f * light), 6f, true);
            layer.DrawPolyline(q, new Color(Colors.White, light), 2f, true);
        }
        void Side(string side, float sign)
        {
            foreach (var (from, to, start, peak, end) in DivineRoutes)
            {
                float level = Pulse(start, peak, end);
                if (level <= 0f) continue;
                var a = At(from.EndsWith('_') ? from + side : from).Origin;
                var b = a.Lerp(At(to + side).Origin, DivineUnit((t - start) / (peak - start)));
                bool release = start > 1.8f;
                float light = level * (release ? 0.92f : 0.64f);
                Arc(a, b, release ? 39f : 17f, light);
                Star(b, 17, 19, 0.8f * level);
                if (release)
                    Arc(b, b + new Vector2(sx * sign * (30f + Next() * 65f), -sy * Next() * 104f), 33f, light);
            }
        }
        Side("near", -1f);
        Side("far", 1f);
    }

    private static readonly (string From, string To, float Start, float Peak, float End)[] DivineRoutes =
    {
        ("fx_eye", "shoulder_", 0.61f, 0.78f, 0.98f),
        ("shoulder_", "forearm_", 0.85f, 1f, 1.25f),
        ("forearm_", "fx_", 1.04f, 1.22f, 1.39f),
        ("pelvis", "knee_", 1.22f, 1.4f, 1.58f),
        ("knee_", "foot_", 1.4f, 1.58f, 1.79f),
        ("shoulder_", "fx_wing_", 1.8f, 2.1f, 2.31f),
        ("shoulder_", "forearm_", 2.01f, 2.115f, 2.3f),
        ("forearm_", "fx_", 2.07f, 2.17f, 2.39f)
    };

    private static void DrawDivineWake(Node2D layer, Texture2D aura, float t)
    {
        if (t < 0.3f) return;
        float blast = DivineUnit((t - 1.985f) / 0.13f) * DivineUnit((2.85f - t) / 0.54f);
        float heat = DivineUnit((t - 0.45f) / 1.54f) * 0.45f * DivineUnit((2.46f - t) / 0.33f);
        void Triangle(Vector2 a, Vector2 b, Vector2 c, Color color)
        {
            if (Mathf.Abs((b - a).Cross(c - a)) < 0.001f) return;
            layer.DrawPrimitive(new[] { a, b, c }, new[] { color, color, color }, Array.Empty<Vector2>());
        }
        for (int i = 0; i < 44; i++)
        {
            float u = (t * (1.08f + i % 5 * 0.17f) + i * 0.618034f) % 1f;
            float alpha = DivineUnit((heat + blast) * Mathf.Sin(u * Mathf.Pi)) * 0.82f;
            if (alpha <= 0f) continue;
            var color = new Color(i % 3 != 0 ? "25ffab" : "cbfff4", alpha);
            float dx = (i % 2 == 1 ? 1 : -1) * (79 + i * 79 % 138);
            float r = 1.7f + i * 7 % 13 * 0.54f;
            float h = -u * (338f + blast * 312f), length = (54 + i * 67 % 83) * (1f + blast);
            float x = dx * (0.59f + 0.68f * u) + 8f * Mathf.Sin(i + u * 4f);
            Vector2 a = new(x - r, h), b = new(x + dx * 0.038f + r, h - length * 0.42f);
            Vector2 c = new(x + dx * 0.15f, h - length), d = new(x + r, h);
            // A narrow flame can cross itself. Split at the crossing, never
            // send a self-intersecting path to the canvas triangulator.
            float gap = 0.42f * r - 0.025f * dx;
            Vector2 split = gap > 0 ? a.Lerp(b, 2f * r / (2f * r + gap)) : b;
            Triangle(a, split, d, color);
            Triangle(b, c, gap > 0 ? split : d, color);
            Triangle(d, new Vector2(x - dx * 0.07f, h + r * 11f), a, color);
        }
        for (int i = 0; i < 32; i++)
        {
            float u = DivineUnit((t - 2.028f) / (0.29f + 0.038f * (i % 5)));
            if (u <= 0f || u >= 1f) continue;
            float x = (i % 2 == 1 ? -1f : 1f) * (90f + u * (173 + i * 79 % 188));
            float h = (35 + i * 47 % 124) * u * (1f - u);
            Triangle(new Vector2(x, -h), new Vector2(x * (0.2f + 0.56f * u), 0),
                new Vector2(x * 0.88f, -h - 1 - i % 6), new Color(i % 4 != 0 ? "3affac" : "eeffff", (1f - u) * 0.93f));
        }
        layer.DrawTextureRect(aura, new Rect2(-343, -602, 686, 686), false,
            new Color(Colors.White, DivineUnit(0.75f * blast + 0.32f * heat)));
    }

    internal static void ClearDivineForm(Creature owner)
    {
        if (!NonInteractiveMode.IsActive && TryGetRawFormSprites(owner, out _, out var sprites)
            && sprites.GetterOne.Node is AnimatedSprite2D host
            && host.Material is ShaderMaterial coating && coating.Shader?.ResourcePath == DivineShader)
            NShinGetterSpine.SetDivineMaterial(host, null);
    }
}
