using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using ShinGetterMod.Models.Characters;
using SM = ShinGetterMod.Nodes.Combat.NShinGetterSpriteAnimationStateMachine;

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class)]
    sealed class HarmonyPatch : Attribute { public HarmonyPatch(Type type, string method) { } }
}
namespace MegaCrit.Sts2.Core.Combat.History
{
    class CombatHistory { public void CardPlayStarted(object combatState, CardPlay cardPlay) { } }
}
namespace MegaCrit.Sts2.Core.Combat
{
    class CombatManager
    {
        public static CombatManager Instance { get; } = new();
        public bool IsInProgress => true;
        public bool IsOverOrEnding { get; set; }
    }
}
namespace MegaCrit.Sts2.Core.Entities.Cards
{
    enum CardType { None, Attack, Skill, Power, Status, Curse, Quest }
    record CardPlay(CardModel Card, Player Player, int PlayIndex = 0, bool IsAutoPlay = false)
    {
        public bool IsFirstInSeries => PlayIndex == 0;
    }
}
namespace MegaCrit.Sts2.Core.Models
{
    class Player
    {
        public object Character { get; init; } = new ShinGetter();
        public AnimatedSprite2D Creature { get; } = new();
    }
    class EnchantmentModel { public bool GainsBlock { get; init; } }
    class CardModel
    {
        public Player Owner { get; init; } = new();
        public CardType Type { get; init; }
        public bool GainsBlock { get; init; }
        public EnchantmentModel? Enchantment { get; init; }
        public void OnPlayWrapper() { }
    }
}
namespace MegaCrit.Sts2.Core.Models.Cards { class Maul : CardModel { } }
namespace ShinGetterMod.Models.Characters { class ShinGetter { } }
namespace ShinGetterMod.Models.Cards { class ShinGetterCardBase : CardModel { } }
namespace ShinGetterMod.Audio
{
    static class ShinGetterVoiceService { public static void TryPlayCardVoiceAtCardPlayStart(CardModel card) { } }
}
namespace Godot
{
    static class GodotObject { public static bool IsInstanceValid(object o) => true; }
    static class Callable { public static Action From(Action a) => a; }
    class SpriteFrames { public bool HasAnimation(string name) => true; }
    class AnimatedSprite2D
    {
        public static class SignalName { public const string AnimationFinished = "finished"; }
        public AnimatedSprite2D Modulate => this;
        public float A => 1;
        public bool Manual { get; set; }
        public string Name { get; set; } = "GetterOne";
        public SpriteFrames SpriteFrames { get; } = new();
        public bool IsVisibleInTree() => true;
        public bool IsQueuedForDeletion() => false;
        public bool IsPlaying() => true;
        public float SpeedScale { get; set; } = 1;
        public int Frame { get; set; }
        public float FrameProgress { get; set; }
        public string Animation { get; private set; } = "idle";
        public List<string> Starts { get; } = [];
        public Action Finish { get; private set; } = () => { };
        public void Connect(string signal, Action callback) => Finish = callback;
        public void SetFrameAndProgress(int frame, float progress) => (Frame, FrameProgress) = (frame, progress);
        public void Play(string name)
        {
            if (name != Animation) SetFrameAndProgress(0, 0);
            Starts.Add(name);
            Animation = name;
        }
    }
}
namespace ShinGetterMod.Nodes.Combat
{
    static class NShinGetterStaticVisuals
    {
        public static bool TryPlayCreatureActionAnimation(AnimatedSprite2D sprite, string trigger) =>
            SM.TryPlay(sprite, trigger);
        public static bool TryPlayCardAction(AnimatedSprite2D sprite, string trigger, string name) =>
            SM.TryPlay(sprite, trigger, NShinGetterSpriteSequence.EnsureLoaded, name);
    }
    static class NShinGetterSpriteSequence
    {
        public const string IdleAnimationName = "idle", AttackAnimationName = "attack", HeavyAttackAnimationName = "heavy_attack",
            CastAnimationName = "cast", BlockAnimationName = "block", DashAnimationName = "dash", DeathAnimationName = "death",
            StonerSunshineAnimationName = "stoner_sunshine", CycloneAnimationName = "cyclone", DashV2AnimationName = "dash_v2",
            DrillAttackAnimationName = "drill_attack", ShiningSparkAnimationName = "shining_spark", StarSlashAnimationName = "star_slash";
        public static void EnsureLoaded(AnimatedSprite2D sprite, string name) { }
        public static void EnsureIdleLoaded(AnimatedSprite2D sprite) { }
    }
    static class NShinGetterStarSlashSequence { public static bool IsControlling(AnimatedSprite2D s) => s.Manual; }
    static class NShinGetterShiningSparkSequence { public static bool IsControlling(AnimatedSprite2D s) => false; }
    static class NShinGetterSpine
    {
        public const float BeamRate = 1;
        public static void Begin(AnimatedSprite2D sprite) { }
        public static string? Select(AnimatedSprite2D sprite, string? name) =>
            name == "SGC_GetterBeam" ? "getter_beam" : null;
    }
}
