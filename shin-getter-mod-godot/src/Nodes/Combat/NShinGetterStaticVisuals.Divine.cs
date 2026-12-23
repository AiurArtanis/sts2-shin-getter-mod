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
            const float seconds = 1.4f;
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
            if (t <= 0.45f || t >= 0.72f) return;
            Vector2 center = At("fx_chest").Origin;
            float u = Unit((t - 0.45f) / 0.27f);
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
        float heart = Pulse(0.37f, 0.50f, 0.64f);
        if (heart > 0f)
        {
            Vector2 chest = At("fx_chest").Origin;
            Flare(chest, 83f, 83f, heart);
            Flare(chest, 144f, 6f, heart * heart);
        }
        float arc = Pulse(0.42f, 0.49f, 0.62f);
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

    internal static void ClearDivineForm(Creature owner)
    {
        if (!NonInteractiveMode.IsActive && TryGetRawFormSprites(owner, out _, out var sprites)
            && sprites.GetterOne.Node is AnimatedSprite2D host
            && host.Material is ShaderMaterial coating && coating.Shader?.ResourcePath == DivineShader)
            NShinGetterSpine.SetDivineMaterial(host, null);
    }
}
