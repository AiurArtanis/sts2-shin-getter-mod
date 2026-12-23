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

        AnimatedSprite2D? actor = null;
        Node2D? back = null, front = null;
        ShaderMaterial? coating = null;
        Tween? tween = null;
        try
        {
            if (!TryGetFormSprites(creature, out var visuals, out var sprites)
                || sprites.GetterOne.Node is not AnimatedSprite2D host) return;
            actor = host;
            await SwitchTo(visuals, sprites, sprites.GetterOne, animate: false, 1f);
            if (GD.Load<Shader>(DivineShader) is not { } shader) return;
            coating = new ShaderMaterial { Shader = shader };
            NShinGetterSpine.SetDivineMaterial(host, coating);
            if (SaveManager.Instance.PrefsSave.FastMode == FastModeType.Instant) return;

            // Use the actor's actual animation phase for all cues. A missing
            // Spine extension can still run the armor pass on the old sprite.
            const float seconds = 2.6f;
            NShinGetterSpine.UpdateDivineCoating(host, coating, 0f);
            var driver = NShinGetterSpine.Attach(host);
            if (driver != null && NShinGetterSpine.Prepare(host, "divine_form") != null)
            {
                NShinGetterSpriteAnimationStateMachine.QueueNextActionSpeed(host, 1f);
                TryPlayCardAction(creature, "Cast", "SGC_DivineForm");
            }
            int frames = host.Animation == "divine_form" ? host.SpriteFrames.GetFrameCount(host.Animation) : 0;
            back = new Node2D { Name = "DivineRays", ShowBehindParent = true };
            front = new Node2D
            {
                Name = "DivineFlash",
                Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add }
            };
            host.AddChild(back);
            host.AddChild(front);
            float time = 0f;
            var glow = DivineGlow();
            back.Draw += () => DrawDivineBurst(back, driver?.DivineRig, time, null);
            front.Draw += () => DrawDivineBurst(front, driver?.DivineRig, time, glow);
            tween = front.CreateTween();
            tween.TweenMethod(Callable.From<float>(progress =>
            {
                if (!GodotObject.IsInstanceValid(host) || !GodotObject.IsInstanceValid(back)) return;
                if (frames > 0)
                    progress = host.Animation == "divine_form" ? (host.Frame + host.FrameProgress) / frames : 1f;
                if (host.Material != coating) progress = 1f;
                NShinGetterSpine.UpdateDivineCoating(host, coating, progress);
                time = progress * seconds;
                back.QueueRedraw();
                front.QueueRedraw();
            }), 0f, 1f, seconds);
            await Cmd.CustomScaledWait(seconds, seconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warn($"ShinGetter Divine visual unavailable: {ex.Message}");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(tween) && tween.IsValid()) tween.Kill();
            if (GodotObject.IsInstanceValid(front)) front.QueueFree();
            if (GodotObject.IsInstanceValid(back)) back.QueueFree();
            if (GodotObject.IsInstanceValid(actor) && GodotObject.IsInstanceValid(coating))
                NShinGetterSpine.UpdateDivineCoating(actor, coating, 1f);
        }
    }

    // Both layers are children of this player's host. Use the same live
    // attachment transforms as the beam so movement, flipping and zoom agree.
    private static GradientTexture2D DivineGlow() => new()
    {
        Width = 128, Height = 128,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
        Gradient = new Gradient
        {
            Offsets = new[] { 0f, 0.19f, 0.44f, 1f },
            Colors = new[] { Colors.White, new Color("b9ffea"), new Color("00ffaeaa"), new Color("00eaa500") }
        }
    };

    private static void DrawDivineBurst(Node2D layer, Node2D? rig, float t, Texture2D? glow)
    {
        if (!GodotObject.IsInstanceValid(rig) || !rig.IsInsideTree() || !rig.Visible) return;
        Transform2D At(string bone) => layer.GlobalTransform.AffineInverse()
            * rig.Call("get_global_bone_transform", bone).AsTransform2D();
        static float Unit(float f) => Mathf.Clamp(f, 0f, 1f);
        float Pulse(float start, float peak, float end) =>
            Unit((t - start) / (peak - start)) * Unit((end - t) / (end - peak));

        if (glow == null)
        {
            if (t <= 1.55f || t >= 1.82f) return;
            Vector2 center = At("fx_chest").Origin;
            float u = Unit((t - 1.55f) / 0.27f);
            float intensity = Unit(u * 5f) * Unit((1f - u) * 1.6f);
            for (int i = 0; i < 22; i++)
            {
                bool bright = i % 3 == 0;
                Vector2 dir = Vector2.FromAngle(Mathf.Tau * (i + 1) / 22f);
                Vector2 root = center + dir * (35f + u * 244f);
                Vector2 edge = dir.Orthogonal() * ((1f - u) * (bright ? 11f : 6f));
                Vector2 tip = center + dir * (94f + i * 73 % 131 + u * 146f);
                layer.DrawColoredPolygon(new[] { root - edge, tip, root + edge },
                    new Color(bright ? "d9ffea" : "30ffbe", intensity * (bright ? 0.88f : 0.57f)));
            }
            return;
        }

        void Flare(Vector2 center, float x, float y, float alpha, float angle = 0f)
        {
            layer.DrawSetTransform(center, angle);
            layer.DrawTextureRect(glow, new Rect2(-x, -y, 2f * x, 2f * y), false, new Color(Colors.White, alpha));
            layer.DrawSetTransform(Vector2.Zero);
        }
        float eye = Pulse(0.14f, 0.18f, 0.34f);
        if (eye > 0f)
        {
            Transform2D face = At("fx_eye");
            Flare(face.Origin, 54f, 8f, eye, face.Rotation);
            Flare(face.Origin, 14f, 16f, eye);
        }
        if (t >= 0.18f && t < 1.79f)
            DrawDivineCharge(layer, glow, At("fx_chest").Origin, t);
        float arc = Pulse(1.52f, 1.605f, 1.74f);
        if (arc <= 0f) return;
        // Refresh the same six short discharges at 30 Hz, independent of run RNG.
        uint seed = 191u + (uint)(t * 30f);
        float Next() => (seed = unchecked(1664525u * seed + 1013904223u)) / 4294967296f;
        void Bolt(Vector2 a, Vector2 b, int count, float spread)
        {
            var points = new Vector2[count + 1];
            points[0] = a;
            points[count] = b;
            for (int i = 1; i < count; i++)
                points[i] = a.Lerp(b, (float)i / count) + new Vector2(Next() - 0.5f, Next() - 0.5f) * spread;
            layer.DrawPolyline(points, new Color("00ffa6", 0.26f * arc), 10f, true);
            layer.DrawPolyline(points, new Color("32ffbc", 0.72f * arc), 6f, true);
            layer.DrawPolyline(points, new Color(Colors.White, arc), 2f, true);
        }
        void Arm(string side, float sign)
        {
            Vector2 elbow = At("forearm_" + side).Origin;
            Bolt(At("shoulder_" + side).Origin, elbow, 5, 27f);
            Bolt(elbow, At("fx_" + side).Origin, 7, 34f);
            Bolt(elbow, elbow + new Vector2(sign * (52f + Next() * 55f), -Next() * 70f), 6, 32f);
        }
        Arm("near", -1f);
        Arm("far", 1f);
    }

    // Each ray has a fixed arrival time and accelerates into the moving chest.
    // Reconstruct the whole field from the current pose, even after a frame skip.
    private static void DrawDivineCharge(Node2D layer, Texture2D glow, Vector2 chest, float t)
    {
        static float Unit(float x) => Mathf.Clamp(x, 0f, 1f);
        void Flare(Vector2 p, float x, float y, float opacity)
        {
            if (opacity <= 0f) return;
            layer.DrawTextureRect(glow, new Rect2(p.X - x, p.Y - y, 2f * x, 2f * y),
                false, new Color(Colors.White, Unit(opacity)));
        }

        float power = Unit((t - 0.22f) / 1.14f);
        float pinch = Unit((t - 1.36f) / 0.165f);
        float blast = Unit((t - 1.525f) / 0.075f) * Unit((1.79f - t) / 0.19f);
        const int streams = 32, sparks = 68;
        for (int i = 0; i < streams + sparks; i++)
        {
            bool spark = i >= streams;
            float u = spark ? (i - streams) / (sparks - 1f) : i / (streams - 1f);
            float end = 0.68f + 0.845f * (1f - Mathf.Pow(1f - u, 1.46f));
            float life = 0.50f - 0.205f * u + i * 43 % 11 * 0.009f;
            float phase = 1f + (t - end) / life;
            if (phase <= 0f || phase >= 1f) continue;
            float angle = i * 2.3999632f + 0.22f * Mathf.Sin(i * 7.1f);
            float bend = (i * 19 % 17 - 8) * 0.061f;
            float distance = 262f + i * 73 % 174;
            Vector2 Point(float k)
            {
                Vector2 dir = Vector2.FromAngle(angle + bend * k);
                return chest + new Vector2(dir.X, 0.74f * dir.Y) * (distance * (1f - k * k));
            }

            float light = Unit(phase * 6f) * Unit((1f - phase) * 12f) * (0.62f + 0.38f * power);
            Vector2 head = Point(phase);
            if (spark)
            {
                float size = 3f + i % 5;
                Flare(head, size, size, 0.94f * light);
                if (i % 4 == 0) Flare(head, size * 1.9f, 1.5f, light);
                continue;
            }
            float width = 1.65f + 0.42f * (i % 5);
            Vector2 start = head;
            for (int k = 1; k <= 6; k++)
            {
                float age = Mathf.Max(0f, phase - k * (0.036f + 0.004f * (i % 4)));
                Vector2 next = Point(age);
                float fade = (7f - k) / 6f;
                Color core = k <= 2 ? new Color(0.835f, 1f, 0.941f) : new Color(0.204f, 1f, 0.714f);
                layer.DrawLine(start, next, new Color(0f, 1f, 0.596f, 0.32f * fade * light), width * fade * 3.5f, true);
                layer.DrawLine(start, next, new Color(core, fade * light), width * fade, true);
                if (age == 0f) break;
                start = next;
            }
            Flare(head, width * 5f, width * 5f, light);
        }

        // Compress the bright core before the armor changes, then vent outward.
        float heat = power * (0.9f + 0.1f * Mathf.Sin(17f * t + 5f * t * t)) * Unit((1.59f - t) / 0.065f);
        float radius = (14f + 54f * power) * (1f - 0.68f * pinch);
        Flare(chest, radius * 1.58f, radius * 1.58f, 0.64f * heat);
        Flare(chest, radius, radius, heat * (0.8f + 0.48f * pinch));
        Flare(chest, radius * 0.4f, radius * 0.4f, heat);
        Flare(chest, radius * 1.65f, 3f + power * 2f, heat * power);
        Flare(chest, 80f, 80f, blast);
        Flare(chest, 144f, 6f, blast * blast);
    }

    internal static void ClearDivineForm(Creature owner)
    {
        if (!NonInteractiveMode.IsActive && TryGetRawFormSprites(owner, out _, out var sprites)
            && sprites.GetterOne.Node is AnimatedSprite2D host
            && host.Material is ShaderMaterial coating && coating.Shader?.ResourcePath == DivineShader)
            NShinGetterSpine.SetDivineMaterial(host, null);
    }
}
