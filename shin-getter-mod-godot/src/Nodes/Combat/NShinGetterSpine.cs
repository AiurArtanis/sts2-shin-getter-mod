#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Settings;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace ShinGetterMod.Nodes.Combat;

/// <summary>
/// The existing sprite remains the sole combat clock (including pause, seek,
/// speed changes and retreat cancellation). Only its own pixels are replaced.
/// The game supplies the Spine 4.2 extension, not the mod editor.
/// </summary>
internal sealed partial class NShinGetterSpine : Node2D
{
    private const string DriverName = "GetterRig";
    private const string Root = "res://animations/combat/shin_getter/";
    private const float Ground = 41.14f;
    internal static readonly float BeamRate = 1.2f / (0.5f + NHyperbeamVfx.hyperbeamAnticipationDuration
        + NHyperbeamVfx.hyperbeamLaserDuration + 0.32f);
    private const int Manual = 2;
    private static readonly Dictionary<string, WeakReference<Resource>> Cache = new();
    private AnimatedSprite2D _host = null!;
    private string _actorName = "";
    private Node2D? _rig;
    private ShaderMaterial? _wingMaterial;
    private readonly List<Node2D> _wingSlots = new();
    // block draws the far fold separately, fusion/separation swap both wings.
    private static readonly string[] WingSlots =
    {
        "wing_far", "wing_near", "rise_wing_far", "rise_wing_near",
        "art065_fold", "art012_fold_near", "art012_fold_far"
    };
    private Resource? _data;
    private GodotObject? _state;
    private GodotObject? _entry;
    private string _clip = "";
    private float _length;
    private float _scale;
    private Vector2 _feet;
    private Color _tint;
    private bool _failed;
    private bool _showing;
    private bool _separating;
    private const float ThunderRelease = 0.8833f;
    private bool _thunderReleased;

    internal static NShinGetterSpine? Attach(AnimatedSprite2D sprite, string? sourceName = null)
    {
        if (NonInteractiveMode.IsActive || !sprite.IsInsideTree() || sprite.IsQueuedForDeletion())
            return null;
        if (sprite.GetNodeOrNull<NShinGetterSpine>(DriverName) is { } existing)
            return existing;
        if (!ClassDB.ClassExists("SpineSprite")) return null;
        var driver = new NShinGetterSpine
        {
            Name = DriverName, _host = sprite, _actorName = sourceName ?? sprite.Name.ToString()
        };
        // Make the legacy action cache player-local even on the shared scene path.
        try
        {
            if (sourceName == null && sprite.SpriteFrames is { } original)
                sprite.SpriteFrames = (SpriteFrames)original.Duplicate();
            sprite.AddChild(driver);
            if (driver.GetParent() == sprite) return driver;
        }
        catch (Exception ex) { Log.Error($"ShinGetter Spine attach failed: {ex.Message}"); }
        driver.Free();
        return null;
    }

    internal static bool IsRendering(AnimatedSprite2D sprite) =>
        sprite.GetNodeOrNull<NShinGetterSpine>(DriverName)?._showing == true;

    internal static void SetSeparation(AnimatedSprite2D sprite, bool reverse)
    {
        if (Attach(sprite) is { } driver) driver._separating = reverse;
    }

    private static Resource LoadRig(string actor)
    {
        if (Cache.TryGetValue(actor, out var weak) && weak.TryGetTarget(out var shared)
            && IsInstanceValid(shared)) return shared;
        string path = Root + actor + "/" + actor;
        var atlas = (Resource)ClassDB.Instantiate("SpineAtlasResource").AsGodotObject();
        var file = (Resource)ClassDB.Instantiate("SpineSkeletonFileResource").AsGodotObject();
        var data = (Resource)ClassDB.Instantiate("SpineSkeletonDataResource").AsGodotObject();
        if (atlas.Call("load_from_atlas_file", path + ".atlas.txt").AsInt32() != (int)Error.Ok
            || file.Call("load_from_file", path + ".spjson").AsInt32() != (int)Error.Ok)
            throw new InvalidOperationException("Could not load " + path);
        data.Call("set_atlas_res", atlas);
        data.Call("set_skeleton_file_res", file);
        if (!data.Call("is_skeleton_data_loaded").AsBool())
            throw new InvalidOperationException("Could not parse " + path);
        Cache[actor] = new WeakReference<Resource>(data);
        return data;
    }

    // Spine renders its attachments with a separate material. Keep both paths
    // in sync without changing the cached skeleton/atlas shared by all players.
    internal static void SetDivineMaterial(AnimatedSprite2D sprite, ShaderMaterial? material)
    {
        sprite.Material = material;
        sprite.GetNodeOrNull<NShinGetterSpine>(DriverName)?.BindDivineMaterial(material);
    }

    // The wing slots swap attachments during dash and flash_cross. As in the
    // game's Ironclad SlashVfxSlot, the override belongs to the slot, not its UV.
    private void BindDivineMaterial(ShaderMaterial? material)
    {
        if (_rig is not { } rig) return;
        rig.Set("normal_material", material == null ? default(Variant) : material);
        foreach (var slot in _wingSlots)
        {
            if (!IsInstanceValid(slot)) continue;
            slot.Set("normal_material", default(Variant));
            slot.QueueFree();
        }
        _wingSlots.Clear();
        _wingMaterial = null;
        if (material == null || !ClassDB.ClassExists("SpineSlotNode")) return;
        _wingMaterial = (ShaderMaterial)material.Duplicate();
        _wingMaterial.SetShaderParameter("wing", true);
        foreach (var name in WingSlots)
        {
            var slot = (Node2D)ClassDB.Instantiate("SpineSlotNode").AsGodotObject();
            slot.Set("slot_name", name);
            slot.Set("normal_material", _wingMaterial);
            rig.AddChild(slot);
            _wingSlots.Add(slot);
        }
    }

    internal static void UpdateDivineCoating(AnimatedSprite2D host, ShaderMaterial body, float progress)
    {
        if (!IsInstanceValid(host) || host.Material != body) return;
        void Apply(ShaderMaterial coating)
        {
            coating.SetShaderParameter("center_y", host.GlobalPosition.Y);
            coating.SetShaderParameter("height", Mathf.Abs(host.GlobalScale.Y) * 610f);
            coating.SetShaderParameter("progress", progress);
        }
        Apply(body);
        if (host.GetNodeOrNull<NShinGetterSpine>(DriverName)?._wingMaterial is { } wings) Apply(wings);
    }

    internal Node2D? DivineRig => _showing && _clip == "divine_form" ? _rig : null;

    private bool ReadyRig()
    {
        if (_failed) return false;
        if (_rig != null) return true;
        try
        {
            // Match each legacy sprite's opaque idle height and floor, in its local space.
            (string actor, float scale, Vector2 feet) = _actorName switch
            {
                "GetterOne" => ("getter_one", 0.454f, new Vector2(-47.48f, 297.26f)),
                "GetterTwo" => ("getter_two", 0.582f, new Vector2(-54.23f, 336f)),
                "GetterThree" => ("getter_three", 0.458f, new Vector2(-30.3f, 320.66f)),
                "ShinDragon" => ("shin_getter_dragon", 0.479f, new Vector2(0f, 315.87f)),
                _ => throw new InvalidOperationException("Unknown Getter sprite")
            };
            _scale = scale;
            _feet = feet;
            _data = LoadRig(actor);
            _rig = (Node2D)ClassDB.Instantiate("SpineSprite").AsGodotObject();
            _rig.Call("set_update_mode", Manual);
            _rig.Call("set_skeleton_data_res", _data);
            AddChild(_rig);
            if (_host.Material is ShaderMaterial coating && coating.Shader?.ResourcePath == NShinGetterStaticVisuals.DivineShader)
                BindDivineMaterial(coating);
            _state = _rig.Call("get_animation_state").AsGodotObject()
                ?? throw new InvalidOperationException("No Spine animation state");
            return true;
        }
        catch (Exception ex) { Fail(ex); return false; }
    }

    private void Fail(Exception ex)
    {
        _failed = true;
        RestorePixels();
        if (IsInstanceValid(_rig)) _rig.QueueFree();
        _rig = null;
        _entry = _state = _data = null;
        SetProcess(false);
        Log.Error($"ShinGetter Spine fallback for {_host.Name}: {ex.Message}");
    }

    private void RestorePixels()
    {
        if (_showing && IsInstanceValid(_host)) _host.SelfModulate = _tint;
        _showing = false;
        if (IsInstanceValid(_rig)) _rig.Visible = false;
    }

    public override void _ExitTree() => RestorePixels();

    public override void _Process(double delta)
    {
        if (!_host.IsVisibleInTree() || _host.Modulate.A <= 0.001f || !ReadyRig()) return;
        try { SyncPose(); }
        catch (Exception ex) { Fail(ex); }
    }

    private void SyncPose()
    {
        string clock = _host.Animation.ToString();
        int count = _host.SpriteFrames?.GetFrameCount(_host.Animation) ?? 0;
        if (count == 0) { RestorePixels(); return; }
        string wanted = clock switch
        {
            "heavy_attack" => "attack",
            "fusion" when _separating => "separation",
            "star_slash" => "star_slash_combat",
            "shining_spark" => "shining_spark_combat",
            _ => clock
        };
        if (_clip != wanted)
        {
            if (wanted != "getter_beam") _beam = _center = null;
            var animation = _data!.Call("find_animation", wanted).AsGodotObject();
            if (animation == null) { RestorePixels(); return; }
            _length = animation.Call("get_duration").AsSingle();
            _entry = _state!.Call("set_animation", wanted, false, 0).AsGodotObject()
                ?? throw new InvalidOperationException("Missing track " + wanted);
            _clip = wanted;
        }
        if (!_showing)
        {
            _tint = _host.SelfModulate;
            _host.SelfModulate = new Color(_tint, 0f);
            _showing = true;
        }
        _rig!.Visible = true;
        _rig.Modulate = _tint;
        Vector2 flip = new(_host.FlipH ? -1 : 1, _host.FlipV ? -1 : 1);
        _rig.Scale = flip * _scale;
        _rig.Position = _host.Offset + flip * (_feet - new Vector2(0, Ground * _scale));
        float phase = Mathf.Clamp((_host.Frame + _host.FrameProgress) / count, 0f, 1f);
        if (wanted == "separation")
            phase = !_host.IsPlaying() && count > 1 ? 1f - _host.Frame / (float)(count - 1) : 1f - phase;
        if (!_host.IsPlaying() && _host.Frame == count - 1 && wanted == "death") phase = 1f;
        float seconds = phase * _length;
        if (_manualTime >= 0f && wanted is "shining_spark_combat" or "star_slash_combat")
            seconds = Math.Min(_manualTime, _length);
        // Cast has a 0.5 s lead. Keep charge, laser opening and beam end aligned
        // with the native Hyperbeam sequence without changing the damage command.
        if (wanted == "getter_beam")
        {
            float elapsed = seconds / BeamRate;
            float release = 0.5f + NHyperbeamVfx.hyperbeamAnticipationDuration;
            float end = release + NHyperbeamVfx.hyperbeamLaserDuration;
            seconds = elapsed < release ? elapsed * 0.48f / release
                : elapsed < end ? Mathf.Lerp(0.48f, 0.88f, (elapsed - release) / (end - release))
                : 0.88f + elapsed - end;
        }
        if (wanted == "thunder" && !_thunderReleased) seconds = Math.Min(seconds, ThunderRelease);
        _entry!.Call("set_track_time", seconds);
        _rig.Call("update_skeleton", 0f);
        if (wanted == "getter_beam") UpdateBeam();
        PlayCue(seconds);
    }

    // Clips not listed here retain the existing card trigger or scripted sequence.
    internal static string? Select(AnimatedSprite2D sprite, string? card)
    {
        if (card == null) return null;
        string? clip = (card, sprite.Name.ToString()) switch
        {
            ("SGC_GetterBeam" or "SGC_FinalGetterBeam", _) => "getter_beam",
            ("SGC_GetterFlash", "GetterOne" or "ShinDragon") => "flash_cross",
            ("SGC_GetterTomahawk", "GetterOne" or "ShinDragon") => "getter_tomahawk",
            ("SGC_GetterTomahawk", _) => "cast",
            ("SGC_Grapple", "GetterThree") => "grapple",
            ("SGC_DrillMissile", "GetterTwo" or "ShinDragon") => "drill_missile",
            ("SGC_FocusFire" or "SGC_DrillMissile", "GetterThree") => "shoulder_missile",
            ("SGC_GetterMissile", "GetterThree") => "missile_storm",
            ("SGC_Avalanche", "GetterThree") => "daisetsuzan",
            ("SGC_GetterClaw" or "SGC_GetterChop" or "SGC_Avalanche", "GetterTwo") => "claw_slash",
            ("SGC_HurricaneStrike" or "SGC_TornadoDrill" or "SGC_TripleCyclone", "GetterTwo") => "plasma_drill_hurricane",
            ("SGC_TripleCyclone", "GetterThree") => "cast",
            ("SGC_TripleCyclone", "ShinDragon") => "cyclone",
            ("SGC_PoseidonThunder", "ShinDragon") => "thunder",
            ("SGC_TomahawkFury" or "SGC_ExpansionStrike", _) => "combo_attack",
            ("SGC_ShinForm", "GetterOne" or "GetterTwo" or "GetterThree") => "evolve_dragon",
            ("SGC_DivineForm", "GetterOne") => "divine_form",
            _ => null
        };
        return clip is null or "cast" or "cyclone" ? clip : Prepare(sprite, clip);
    }

    private static readonly string[] Hosts = { "GetterOne", "GetterTwo", "GetterThree", "ShinDragon" };
    private float _manualTime = -1f;
    private bool _cuePlayed;
    private Node2D? _beam, _center;
    private Vector2 _aim;

    // Manual sequences already own cancellation, pause, voice waits and impact.
    // Sample their authored events instead of inferring a time from rounded frame numbers.
    internal static void Seek(AnimatedSprite2D sprite, float seconds)
    {
        if (Attach(sprite) is { } driver) driver._manualTime = seconds;
    }

    internal static void Begin(AnimatedSprite2D sprite)
    {
        if (Attach(sprite) is not { } driver) return;
        driver._manualTime = -1f;
        driver._cuePlayed = false;
        driver._thunderReleased = false;
        driver._beam = driver._center = null;
        driver._clip = "";
    }

    private static NShinGetterSpine? Active(NCreature? owner, string clip)
    {
        if (!IsInstanceValid(owner) || !owner.IsInsideTree() || owner.IsQueuedForDeletion()
            || !IsInstanceValid(owner.Visuals)) return null;
        foreach (string name in Hosts)
        {
            var host = owner.Visuals.GetNodeOrNull<AnimatedSprite2D>("Visuals/" + name);
            if (host == null || !host.IsVisibleInTree() || host.Modulate.A <= 0.01f
                || host.Animation != clip) continue;
            var driver = host.GetNodeOrNull<NShinGetterSpine>(DriverName);
            if (driver != null && driver.ReadyRig()) return driver;
        }
        return null;
    }

    internal static bool Playing(NCreature? owner, string clip) => Active(owner, clip) != null;

    // Voice 037 has a three-fifths lead only when played. In the silent
    // path seek directly to the release pose instead of introducing a wait.
    internal static void ChargeThunder(NCreature? owner, float lead)
    {
        if (Active(owner, "thunder") is not { } driver) return;
        driver._host.SpeedScale = lead > 0f ? ThunderRelease / lead : 1f;
    }

    internal static void ReleaseThunder(NCreature? owner)
    {
        if (Active(owner, "thunder") is not { } driver || driver._thunderReleased) return;
        try
        {
            var sprite = driver._host;
            float frame = (float)sprite.SpriteFrames.GetAnimationSpeed("thunder") * ThunderRelease;
            sprite.SetFrameAndProgress((int)frame, frame - (int)frame);
            sprite.SpeedScale = 1f;
            driver._thunderReleased = true;
            driver.SyncPose();
        }
        catch (Exception ex) { driver.Fail(ex); }
    }

    internal static void TrackBeam(NCreature? owner, Node2D beam, Vector2 aim, bool center = false)
    {
        if (Active(owner, "getter_beam") is not { } driver) return;
        if (center) driver._center = beam;
        else driver._beam = beam;
        driver._aim = aim;
        try { driver.SyncPose(); }
        catch (Exception ex) { driver.Fail(ex); }
    }

    private void UpdateBeam()
    {
        if (!IsInstanceValid(_beam) || !_beam.IsInsideTree()) return;
        var origin = _rig!.Call("get_global_bone_transform", "socket_beam").AsTransform2D().Origin;
        _beam.GlobalPosition = origin;
        _beam.GlobalRotation = (_aim - origin).Angle();
        if (IsInstanceValid(_center) && _center.IsInsideTree())
            _center.GlobalTransform = new Transform2D(_beam.GlobalRotation, new Vector2(1, 1.4f), 0f, origin);
    }

    private void PlayCue(float seconds)
    {
        if (_cuePlayed) return;
        const string kin = "event:/sfx/enemy/enemy_attacks/the_kin_minion/the_kin_minion_";
        string? cue = _clip switch
        {
            "getter_tomahawk" when seconds >= 0.4f => kin + "boomerang_slash",
            "flash_cross" when seconds >= 0.36f => kin + "quick_slash",
            "combo_attack" when seconds >= 0.31f => kin + "quick_slash",
            "thunder" when _thunderReleased => "event:/sfx/characters/defect/defect_lightning_evoke",
            "plasma_drill_hurricane" when seconds >= 1.5f => "event:/sfx/characters/defect/defect_lightning_channel",
            _ => null
        };
        if (cue == null) return;
        _cuePlayed = true;
        // A missing audio event must not tear down the visual track.
        try
        {
            if (SaveManager.Instance.PrefsSave.FastMode != FastModeType.Instant)
                SfxCmd.Play(cue);
        }
        catch (Exception ex) { Log.Warn($"ShinGetter Spine cue {cue}: {ex.Message}"); }
    }

    // A custom clip uses the same AnimationFinished / speed / phase contract
    // as ordinary actions. Never modify a SpriteFrames shared by two players.
    internal static string? Prepare(AnimatedSprite2D sprite, string clip)
    {
        var driver = Attach(sprite);
        if (driver == null || !driver.ReadyRig() || sprite.SpriteFrames is not { } frames) return null;
        try
        {
            var anim = driver._data!.Call("find_animation", clip).AsGodotObject();
            if (anim == null) return null;
            if (!frames.HasAnimation(clip))
            {
                float duration = anim.Call("get_duration").AsSingle();
                if (duration <= 0 || !frames.HasAnimation("idle") || frames.GetFrameCount("idle") == 0)
                    return null;
                int count = Math.Max(2, Mathf.RoundToInt(duration * 60f));
                Texture2D idle = frames.GetFrameTexture("idle", 0);
                frames.AddAnimation(clip);
                frames.SetAnimationSpeed(clip, count / (double)duration);
                frames.SetAnimationLoop(clip, false);
                for (int i = 0; i < count; i++) frames.AddFrame(clip, idle);
            }
            return clip;
        }
        catch (Exception ex) { driver.Fail(ex); return null; }
    }
}
