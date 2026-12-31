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

    // A fixed TalkPos misses the head as the caster rises. Read this sprite's
    // evaluated pose in viewport coordinates without changing its track or aim.
    internal static Vector2? SunshineSpeaker(AnimatedSprite2D sprite)
    {
        var driver = sprite.GetNodeOrNull<NShinGetterSpine>(DriverName);
        if (driver is not { _showing: true, _rig: { } rig } || !IsInstanceValid(rig)
            || !rig.IsInsideTree() || rig.IsQueuedForDeletion()) return null;
        Vector2 head = rig.Call("get_global_bone_transform", "head").AsTransform2D().Origin;
        return head.IsFinite() ? rig.GetCanvasTransform() * head : null;
    }

    internal static void SetSeparation(AnimatedSprite2D sprite, bool reverse)
    {
        if (Attach(sprite) is { } driver) driver._separating = reverse;
    }

    private static Resource LoadRig(string actor, string? atlasBase = null)
    {
        if (Cache.TryGetValue(actor, out var weak) && weak.TryGetTarget(out var shared)
            && IsInstanceValid(shared)) return shared;
        string path = Root + actor;
        var atlas = (Resource)ClassDB.Instantiate("SpineAtlasResource").AsGodotObject();
        var file = (Resource)ClassDB.Instantiate("SpineSkeletonFileResource").AsGodotObject();
        var data = (Resource)ClassDB.Instantiate("SpineSkeletonDataResource").AsGodotObject();
        if (atlas.Call("load_from_atlas_file", Root + (atlasBase ?? actor) + ".atlas.txt").AsInt32() != (int)Error.Ok
            || file.Call("load_from_file", path + ".spjson").AsInt32() != (int)Error.Ok)
            throw new InvalidOperationException("Could not load " + path);
        data.Call("set_atlas_res", atlas);
        data.Call("set_skeleton_file_res", file);
        if (!data.Call("is_skeleton_data_loaded").AsBool())
            throw new InvalidOperationException("Could not parse " + path);
        Cache[actor] = new WeakReference<Resource>(data);
        return data;
    }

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
            _data = LoadRig(actor + "/" + actor);
            _rig = (Node2D)ClassDB.Instantiate("SpineSprite").AsGodotObject();
            _rig.Call("set_update_mode", Manual);
            _rig.Call("set_skeleton_data_res", _data);
            AddChild(_rig);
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
        ClearRay();
        if (_showing && IsInstanceValid(_host)) _host.SelfModulate = _tint;
        _sunshineAim = null;
        _showing = false;
        if (IsInstanceValid(_rig)) _rig.Visible = false;
    }

    public override void _ExitTree() => RestorePixels();

    public override void _Process(double delta)
    {
        if (_ray is { } ray && !ray.CheckOwner()) ray.Cancel();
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
            if (wanted != "stoner_sunshine") _sunshineAim = null;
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
        _ray?.Sample(seconds);
        PlayCue(seconds);
    }

    // Clips not listed here retain the existing card trigger or scripted sequence.
    internal static string? Select(AnimatedSprite2D sprite, string? card)
    {
        if (card == null) return null;
        if (RayClip(sprite, card) is { } ray) return Prepare(sprite, ray);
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
            // Getter Two's drill is its regular attack. Keep the card lock through the native attack trigger.
            ("SGC_TornadoDrill", "GetterTwo") => "attack",
            ("SGC_HurricaneStrike" or "SGC_TripleCyclone", "GetterTwo") => "plasma_drill_hurricane",
            ("SGC_TripleCyclone", "GetterThree") => "cast",
            ("SGC_TripleCyclone", "ShinDragon") => "cyclone",
            ("SGC_PoseidonThunder", "ShinDragon") => "thunder",
            ("SGC_TomahawkFury" or "SGC_ExpansionStrike", _) => "combo_attack",
            ("SGC_ShinForm", "GetterOne" or "GetterTwo" or "GetterThree") => "evolve_dragon",
            _ => null
        };
        return clip is null or "attack" or "cast" or "cyclone" ? clip : Prepare(sprite, clip);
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
        driver.ClearRay();
        driver._sunshineAim = null;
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

    // One orbit owns the ball, glow, arcs and impact burst. Change only this
    // sprite's pose after Spine applies its keys, before it resolves child bones.
    private GodotObject? _sunshineOrbit;
    private Func<Vector2?>? _sunshineAim;
    private Vector2 _sunshineStart;
    private Vector2? _sunshineDestination;

    internal static bool TryAimSunshine(NCreature owner, Func<Vector2?> aim)
    {
        if (Active(owner, "stoner_sunshine") is not { } driver
            || driver._data!.Call("find_animation", "stoner_sunshine").AsGodotObject() == null)
            return false;
        if (driver._sunshineOrbit == null)
        {
            const string signal = "before_world_transforms_change";
            var rig = driver._rig!;
            var orbit = rig.Call("get_skeleton").AsGodotObject()?.Call("find_bone", "art070_orbit").AsGodotObject();
            if (orbit == null || !rig.HasSignal(signal)
                || rig.Connect(signal, Callable.From<GodotObject>(driver.AimSunshineOrbit)) != Error.Ok)
            {
                GD.PushWarning("Stoner Sunshine orbit unavailable, retaining the authored Spine flight.");
                return true; // A visible Spine ball must never trigger the legacy second ball.
            }
            driver._sunshineOrbit = orbit;
        }
        driver._sunshineDestination = null;
        driver._sunshineAim = aim;
        return true;
    }

    private void AimSunshineOrbit(GodotObject sprite)
    {
        if (_clip != "stoner_sunshine" || _sunshineAim == null || _sunshineOrbit == null) return;
        float seconds = _entry!.Call("get_track_time").AsSingle();
        if (seconds < 3.4048f) return;
        // Lock the target at release. Preserve the authored acceleration up to
        // the shock key and pin the afterglow there, even if the caster moves.
        (Vector2 start, float endX) = _actorName == "ShinDragon"
            ? (new Vector2(1203.9f, 317.28f), 3928.154f)
            : (new Vector2(1075.18f, 192.81f), 3345.9f);
        if (_sunshineDestination == null)
        {
            _sunshineStart = _rig!.ToGlobal(new Vector2(start.X, -start.Y));
            _sunshineDestination = _sunshineAim();
            if (_sunshineDestination == null) { _sunshineAim = null; return; }
        }
        float x = _sunshineOrbit.Call("get_x").AsSingle();
        float progress = seconds >= _length * 71f / 90f ? 1f : Mathf.Clamp((x - start.X) / (endX - start.X), 0f, 1f);
        // Rig transforms already include body facing, host flips and scale.
        Vector2 local = _rig!.ToLocal(_sunshineStart.Lerp(_sunshineDestination.Value, progress));
        _sunshineOrbit.Call("set_x", local.X);
        _sunshineOrbit.Call("set_y", -local.Y);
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
