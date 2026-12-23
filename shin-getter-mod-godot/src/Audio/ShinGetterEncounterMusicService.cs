#nullable enable
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Acts;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using ShinGetterMod.Models.Characters;
using ShinGetterMod.Config;

namespace ShinGetterMod.Audio;

internal static class ShinGetterEncounterMusicService
{
    private const float FadeInDurationSeconds = 0.5f;
    private const float SilentVolumeDb = -80f;

    private const string OvergrowthElite = "res://audio/music/shin_getter/encounters/elite_overgrowth.mp3";
    private const string UnderdocksElite = "res://audio/music/shin_getter/encounters/elite_underdocks.mp3";
    private const string HiveElite = "res://audio/music/shin_getter/encounters/elite_hive.mp3";
    private const string GloryElite = "res://audio/music/shin_getter/encounters/elite_glory.mp3";
    private const string OvergrowthBoss = "res://audio/music/shin_getter/encounters/boss_overgrowth.mp3";
    private const string UnderdocksBoss = "res://audio/music/shin_getter/encounters/boss_underdocks.mp3";
    private const string HiveBoss = "res://audio/music/shin_getter/encounters/boss_hive.mp3";
    private const string GloryBoss = "res://audio/music/shin_getter/encounters/boss_glory.mp3";

    private static EncounterMusicState? _activeState;

    static ShinGetterEncounterMusicService()
    {
        CombatManager.Instance.CombatEnded += OnCombatEnded;
    }

    internal static void TryStart(CombatRoom room, IRunState? runState)
    {
        StopActiveAndRestore();
        ShinGetterExecutionMusicService.StopImmediatelyAndRestore();

        if (!ShinGetterChunibyoConfigService.IsBgmEnabled || runState is null || NonInteractiveMode.IsActive)
            return;
        if (!ShouldReplaceForLocalPlayer(runState))
            return;
        if (!TryResolveTrack(runState.Act.CanonicalInstance, room, out string trackPath, out ShinGetterBgmCategory category))
            return;
        StartTrack(room, trackPath, category);
    }

    internal static void PlayDivineStorm(CombatRoom room)
    {
        if (NonInteractiveMode.IsActive || !ShinGetterChunibyoConfigService.IsBgmEnabled) return;
        string path = GetTrackPath(ShinGetterBgmCatalog.StormSts2TrackId);
        if (!ResourceLoader.Exists(path)) return;
        StopActiveAndRestore();
        ShinGetterExecutionMusicService.StopImmediatelyAndRestore();
        StartTrack(room, path, ShinGetterBgmCategory.NormalCombat);
    }

    private static void StartTrack(CombatRoom room, string trackPath, ShinGetterBgmCategory category)
    {
        if (ResourceLoader.Load<AudioStream>(trackPath) is not { } loadedStream)
            return;
        if (Engine.GetMainLoop() is not SceneTree sceneTree)
            return;

        AudioStream stream = loadedStream.Duplicate() as AudioStream ?? loadedStream;
        ShinGetterBgmPreviewService.EnableLoop(stream, trackPath);

        float configuredBgmVolume = SaveManager.Instance.SettingsSave.VolumeBgm;
        float encounterMusicVolume = Mathf.Max(
            Mathf.Pow(configuredBgmVolume, 2f) * ShinGetterBgmCatalog.GetRelativeVolume(category),
            0.0001f);
        var player = new AudioStreamPlayer
        {
            Stream = stream,
            Bus = "Master",
            VolumeDb = SilentVolumeDb,
        };
        var state = new EncounterMusicState(room.CombatState, player);
        _activeState = state;

        NAudioManager.Instance?.SetBgmVol(0f);
        sceneTree.Root.AddChild(player);
        player.Play();

        Tween tween = player.CreateTween();
        state.FadeTween = tween;
        tween.TweenProperty(
            player,
            "volume_db",
            Mathf.LinearToDb(encounterMusicVolume),
            FadeInDurationSeconds);
    }

    internal static bool SuspendForExecution()
    {
        if (_activeState is not { } state)
            return false;

        _activeState = null;
        Discard(state);
        return true;
    }

    internal static void StopActiveAndRestore()
    {
        if (_activeState is not { } state)
            return;

        _activeState = null;
        Discard(state);
        NAudioManager.Instance?.SetBgmVol(SaveManager.Instance.SettingsSave.VolumeBgm);
    }

    private static bool TryResolveTrack(
        ActModel act,
        CombatRoom room,
        out string trackPath,
        out ShinGetterBgmCategory category)
    {
        category = room.ParentEventId != null
            ? ShinGetterBgmCategory.EventCombat
            : room.RoomType switch
            {
                RoomType.Monster => ShinGetterBgmCategory.NormalCombat,
                RoomType.Elite => ShinGetterBgmCategory.EliteCombat,
                RoomType.Boss => ShinGetterBgmCategory.BossCombat,
                _ => ShinGetterBgmCategory.NormalCombat,
            };

        if (room.ParentEventId == null
            && room.RoomType is not (RoomType.Monster or RoomType.Elite or RoomType.Boss))
        {
            trackPath = string.Empty;
            return false;
        }

        ShinGetterBgmTrack configured = ShinGetterBgmCatalog.ResolveOrDefault(
            ShinGetterChunibyoConfigService.GetBgmTrackId(category));
        if (configured.Id != ShinGetterBgmCatalog.DefaultTrackId)
        {
            trackPath = ShinGetterBgmCatalog.ResolveForPlayback(configured).ResourcePath;
            return true;
        }

        trackPath = (act, category) switch
        {
            (_, ShinGetterBgmCategory.EventCombat) => GetTrackPath("onslaught"),
            (Overgrowth, ShinGetterBgmCategory.NormalCombat) => GetTrackPath(
                ShinGetterBgmCatalog.GetterRoboSts2TrackId),
            (Underdocks, ShinGetterBgmCategory.NormalCombat) => GetTrackPath(
                ShinGetterBgmCatalog.StormSts2TrackId),
            (Hive, ShinGetterBgmCategory.NormalCombat) => GetTrackPath(
                ShinGetterBgmCatalog.DragonSts2TrackId),
            (Glory, ShinGetterBgmCategory.NormalCombat) => GetTrackPath(
                ShinGetterBgmCatalog.HeatsSts2TrackId),
            (Overgrowth, ShinGetterBgmCategory.EliteCombat) => OvergrowthElite,
            (Underdocks, ShinGetterBgmCategory.EliteCombat) => UnderdocksElite,
            (Hive, ShinGetterBgmCategory.EliteCombat) => HiveElite,
            (Glory, ShinGetterBgmCategory.EliteCombat) => GloryElite,
            (Overgrowth, ShinGetterBgmCategory.BossCombat) => OvergrowthBoss,
            (Underdocks, ShinGetterBgmCategory.BossCombat) => UnderdocksBoss,
            (Hive, ShinGetterBgmCategory.BossCombat) => HiveBoss,
            (Glory, ShinGetterBgmCategory.BossCombat) => GloryBoss,
            _ => string.Empty,
        };
        return trackPath.Length > 0;
    }

    private static string GetTrackPath(string trackId) =>
        ShinGetterBgmCatalog.ResolveOrDefault(trackId).ResourcePath;

    private static bool ShouldReplaceForLocalPlayer(IRunState runState)
    {
        if (runState.CurrentMapPointHistoryEntry?.MapPointType == MapPointType.Ancient)
            return false;

        ShinGetterChunibyoConfigService.Load();
        return LocalContext.GetMe(runState)?.Character is ShinGetter
            || ShinGetterChunibyoConfigService.Current.BgmForOtherCharacters;
    }

    private static void OnCombatEnded(CombatRoom room)
    {
        if (_activeState is { } state && ReferenceEquals(state.CombatState, room.CombatState))
            StopActiveAndRestore();
    }

    private static void Discard(EncounterMusicState state)
    {
        state.FadeTween?.Kill();
        state.FadeTween = null;
        if (GodotObject.IsInstanceValid(state.Player))
        {
            state.Player.Stop();
            state.Player.QueueFree();
        }
    }

    private sealed class EncounterMusicState(CombatState combatState, AudioStreamPlayer player)
    {
        public CombatState CombatState { get; } = combatState;
        public AudioStreamPlayer Player { get; } = player;
        public Tween? FadeTween { get; set; }
    }
}
