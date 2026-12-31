#nullable enable
using System;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;
using ShinGetterMod.Models.Cards;

namespace ShinGetterMod.Nodes.Combat;

internal sealed partial class NShinGetterSpine
{
    private const string DivinePrefix = "divine_";
    private RayPlayback? _ray;

    private static string? RayClip(AnimatedSprite2D host, string card)
    {
        if (host.Name != "GetterOne" && host.Name != "ShinDragon") return null;
        string? clip = card switch
        {
            nameof(SGC_SaintDragonRoar) => "saint_dragon_roar",
            nameof(SGC_GetterWill) => "getter_will",
            nameof(SGC_GetterRayOverflow) => "getter_ray_overflow",
            nameof(SGC_GetterNova) => "getter_nova",
            _ => null
        };
        // Divine shares the One host. Its existing per-instance coating, when
        // present, selects its own tracks without loading a form or granting it.
        if (clip != null && host.Name == "GetterOne" && host.Material is ShaderMaterial material
            && material.Shader?.ResourcePath == "res://shaders/shin_getter_divine.gdshader")
            return DivinePrefix + clip;
        return clip;
    }

    internal static RayPlayback? PlayRayCard(ShinGetterCardBase card)
    {
        if (NonInteractiveMode.IsActive || SaveManager.Instance.PrefsSave.FastMode == FastModeType.Instant)
            return null;

        Creature owner = card.Owner.Creature;
        string name = card.GetType().Name;
        // Even Two and Three need a *new card* Cast, not a continuation of the
        // previous protected attack. Never claim a still-running manual track.
        var room = NCombatRoom.Instance;
        if (!IsInstanceValid(room) || room.IsQueuedForDeletion() || !room.IsInsideTree() || !owner.IsAlive)
            return null;
        var node = room.GetCreatureNode(owner);
        if (!IsInstanceValid(node) || node.IsQueuedForDeletion() || !IsInstanceValid(node.Visuals)
            || !NShinGetterStaticVisuals.TryPlayCardAction(owner, "Cast", name)) return null;
        foreach (string host in Hosts)
        {
            var sprite = node.Visuals.GetNodeOrNull<AnimatedSprite2D>("Visuals/" + host);
            if (sprite == null || !sprite.IsVisibleInTree() || sprite.Modulate.A <= 0.01f
                || RayClip(sprite, name) is not { } clip || sprite.Animation != clip || !sprite.IsPlaying()
                || sprite.GetNodeOrNull<NShinGetterSpine>(DriverName) is not { } driver)
                continue;

            var playback = new RayPlayback(driver, room, owner, node, clip);
            driver._ray = playback;
            playback.AttachEffects();
            return playback;
        }
        return null;
    }

    private void ClearRay()
    {
        var previous = _ray;
        _ray = null;
        previous?.Close();
    }

    // Each play owns a separate FX skeleton. Its time is always sampled from
    // track 0 of this caster, including pauses, speed changes and interruptions.
    internal sealed class RayPlayback
    {
        private readonly NShinGetterSpine _driver;
        private readonly NCombatRoom _room;
        private readonly Creature _owner;
        private readonly NCreature _actor;
        private readonly string _clip;
        private readonly string _action;
        private readonly bool _chestNova;
        private Node2D? _fx;
        private GodotObject? _entry, _core, _hand, _path, _enemy;
        private Vector2? _destination;
        private float _seconds;
        private float? _pausedSpeed;

        internal RayPlayback(NShinGetterSpine driver, NCombatRoom room, Creature owner,
            NCreature actor, string clip)
        {
            _driver = driver;
            _room = room;
            _owner = owner;
            _actor = actor;
            _clip = clip;
            _action = clip.StartsWith(DivinePrefix, StringComparison.Ordinal) ? clip[DivinePrefix.Length..] : clip;
            _chestNova = clip == "getter_nova";
        }

        internal bool CheckOwner()
        {
            var sprite = _driver._host;
            if (!ReferenceEquals(_driver._ray, this) || !IsInstanceValid(sprite)
                || sprite.Animation != _clip || !sprite.IsPlaying() || !sprite.IsVisibleInTree()
                || sprite.Modulate.A <= 0.01f || sprite.IsQueuedForDeletion() || !_owner.IsAlive
                || !ReferenceEquals(_room, NCombatRoom.Instance) || !IsInstanceValid(_room)
                || !_room.IsInsideTree() || _room.IsQueuedForDeletion()
                || !IsInstanceValid(_actor) || _actor.IsQueuedForDeletion()
                || !ReferenceEquals(_room.GetCreatureNode(_owner), _actor)
                || NonInteractiveMode.IsActive || CombatManager.Instance.IsOverOrEnding
                || SaveManager.Instance.PrefsSave.FastMode == FastModeType.Instant)
                return false;

            if (CombatManager.Instance.IsPaused)
            {
                _pausedSpeed ??= sprite.SpeedScale;
                sprite.SpeedScale = 0f;
            }
            else RestoreSpeed();
            return true;
        }

        private void RestoreSpeed()
        {
            if (_pausedSpeed is not { } speed) return;
            var host = _driver._host;
            if (IsInstanceValid(host) && host.Animation == _clip && host.SpeedScale == 0f)
                host.SpeedScale = speed;
            _pausedSpeed = null;
        }

        internal void Cancel()
        {
            if (!ReferenceEquals(_driver._ray, this)) return;
            _driver.ClearRay();
            var host = _driver._host;
            // Release a stopped or hidden clip, never a newer card (including
            // another play of the same card), death pose or transformation.
            if (IsInstanceValid(host) && !host.IsQueuedForDeletion() && host.IsInsideTree()
                && host.Animation == _clip && _owner.IsAlive)
                NShinGetterSpriteAnimationStateMachine.PlayIdle(host, static _ => { });
        }

        internal void Close()
        {
            RestoreSpeed();
            if (IsInstanceValid(_fx))
            {
                _fx.Visible = false;
                _fx.QueueFree();
            }
            _fx = null;
        }

        // Visual waits only. The card always runs its original commands once,
        // even without sound, a valid target socket or a rendered frame.
        internal Task WaitForImpact() => WaitUntil(_action == "getter_nova" ? 3.06f : 2.13f);
        internal Task WaitForEnd() => WaitUntil(float.PositiveInfinity);

        private async Task WaitUntil(float marker)
        {
            float budget = 5f;
            while (_seconds < marker && budget > 0f && CheckOwner())
            {
                await Cmd.Wait(0.02f, ignoreCombatEnd: true);
                if (!CombatManager.Instance.IsPaused) budget -= 0.02f;
            }
            if (_seconds < marker) Cancel();
        }

        internal void AttachEffects()
        {
            try
            {
                var data = LoadRig(_chestNova ? "card_rays/nova" : "card_rays/rays", "card_rays/rays");
                _fx = (Node2D)ClassDB.Instantiate("SpineSprite").AsGodotObject();
                _fx.Name = "CardRays";
                _fx.Visible = false;
                _fx.ZIndex = 2;
                _fx.Call("set_update_mode", Manual);
                _fx.Call("set_skeleton_data_res", data);
                _driver.AddChild(_fx);
                var skeleton = _fx.Call("get_skeleton").AsGodotObject();
                GodotObject Bone(string name) => skeleton.Call("find_bone", name).AsGodotObject()
                    ?? throw new InvalidOperationException("Missing FX bone " + name);
                _core = Bone("core");
                if (!_chestNova) _hand = Bone("hand");
                _enemy = Bone("enemy");
                _path = Bone("path");
                var state = _fx.Call("get_animation_state").AsGodotObject();
                _entry = state.Call("set_animation", _action, false, 0).AsGodotObject()
                    ?? throw new InvalidOperationException("Missing FX track " + _action);
                if (_fx.Connect("before_world_transforms_change", Callable.From<GodotObject>(Place)) != Error.Ok)
                    throw new InvalidOperationException("Missing Spine pose callback");
            }
            catch (Exception ex) { DisableEffects(ex); }
        }

        private void DisableEffects(Exception ex)
        {
            Close();
            Log.Warn($"ShinGetter {_clip} FX: {ex.Message}");
        }

        internal void Sample(float seconds)
        {
            _seconds = seconds;
            if (_fx == null) return;
            try
            {
                _fx.Visible = true;
                _entry!.Call("set_track_time", seconds);
                _fx.Call("update_skeleton", 0f);
            }
            catch (Exception ex) { DisableEffects(ex); }
        }

        private Vector2? EnemyCenter()
        {
            if (_owner.CombatState is not { } combat || !combat.ContainsCreature(_owner)) return null;
            Vector2 sum = Vector2.Zero;
            int count = 0;
            foreach (Creature enemy in combat.GetOpponentsOf(_owner))
            {
                if (!enemy.IsAlive || !enemy.IsHittable || !combat.ContainsCreature(enemy)) continue;
                var node = _room.GetCreatureNode(enemy);
                if (!IsInstanceValid(node) || !node.IsVisibleInTree() || node.IsQueuedForDeletion()
                    || !IsInstanceValid(node.Hitbox) || !node.Hitbox.IsInsideTree()
                    || !node.Hitbox.GetRect().HasArea()) continue;
                var center = node.Hitbox.GetGlobalTransform() * (node.Hitbox.Size * 0.5f);
                if (!center.IsFinite()) continue;
                sum += center;
                count++;
            }
            return count == 0 ? null : sum / count;
        }

        private static void Pin(GodotObject bone, Vector2 position)
        {
            bone.Call("set_x", position.X);
            bone.Call("set_y", -position.Y);
        }

        private void Place(GodotObject sender)
        {
            if (_fx == null || !ReferenceEquals(_driver._ray, this)) return;
            try { PositionEffects(_fx); }
            catch (Exception ex) { DisableEffects(ex); }
        }

        private void PositionEffects(Node2D fx)
        {
            var rig = _driver._rig!;
            Vector2 Socket(string name) => rig.Call("get_global_bone_transform", name).AsTransform2D().Origin;
            Vector2 core = Socket("fx_chest");
            var view = fx.GetViewportRect();
            float scale = view.Size.Y / 720f;
            if (scale <= 0f) return;
            var canvas = rig.GetCanvasTransform();
            var screen = canvas * core;
            // Lock one valid enemy-group center in world space through impact.
            // Conversion to the 1280x720 authoring plane follows camera motion.
            _destination ??= EnemyCenter();
            float facing = (canvas * rig.GlobalTransform).X.X < 0f ? -1f : 1f;
            Vector2 aim = _destination is { } target
                ? canvas * target : screen + new Vector2(facing * 600f * scale, 0f);
            float direction = aim.X < screen.X ? -1f : 1f;
            fx.GlobalTransform = canvas.AffineInverse() * new Transform2D(
                new Vector2(direction * scale, 0), new Vector2(0, scale), screen);
            Vector2 enemy = new(direction * (aim.X - screen.X) / scale, (aim.Y - screen.Y) / scale);
            Vector2 start = _chestNova ? Vector2.Zero :
                fx.ToLocal(Socket(_driver._actorName == "ShinDragon" ? "grip_near" : "grip_far"));
            Pin(_core!, Vector2.Zero);
            if (_hand != null) Pin(_hand, start);
            Pin(_enemy!, enemy);
            Pin(_path!, start);
            Vector2 flight = enemy - start;
            _path!.Call("set_rotation", -Mathf.RadToDeg(flight.Angle()));
            _path.Call("set_scale_x", flight.Length());
            if (_action == "saint_dragon_roar")
            {
                _core!.Call("set_rotation", 3.55f - Mathf.RadToDeg(enemy.Angle()));
                float reach = direction > 0 ? view.End.X - screen.X : screen.X - view.Position.X;
                _core.Call("set_scale_x", Math.Max(1f, reach / (1110f * scale)));
            }
        }
    }
}
