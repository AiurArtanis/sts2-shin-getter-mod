using System.Reflection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using ShinGetterMod.Models.Cards;
using ShinGetterMod.Nodes.Combat;
using ShinGetterMod.Patches;
using SM = ShinGetterMod.Nodes.Combat.NShinGetterSpriteAnimationStateMachine;

// Link the production callbacks and clock. No game, real Harmony installation, rendering or audio.
const BindingFlags StaticPrivate = BindingFlags.NonPublic | BindingFlags.Static;
var begin = typeof(ShinGetterCardPlayVoicePatch).GetMethod("Prefix", StaticPrivate)!.CreateDelegate<Action<CardModel>>();
var commit = typeof(ShinGetterOtherCardCastPatch).GetMethod("Postfix", StaticPrivate)!.CreateDelegate<Action<CardPlay>>();
int checks = 0;
void Check(bool ok, string what)
{
    if (!ok) throw new InvalidOperationException(what);
    checks++;
}

foreach (var type in new[] { CardType.Status, CardType.Curse, CardType.Quest, CardType.None, (CardType)999 })
foreach (bool mod in new[] { false, true })
foreach (bool auto in new[] { false, true })
{
    CardModel card = mod ? new ShinGetterCardBase { Type = type } : new CardModel { Type = type };
    var sprite = card.Owner.Creature;
    begin(card);
    Check(sprite.Starts.Count == 0, "no pre-animation on an attempt");
    var play = new CardPlay(card, card.Owner, IsAutoPlay: auto);
    commit(play);
    commit(play with { PlayIndex = 1 });
    Check(sprite.Starts.SequenceEqual(["cast"]), $"single {type} mod={mod} auto={auto}");
    sprite.SetFrameAndProgress(8, .5f);
    commit(play with { PlayIndex = 0 });
    Check(sprite.Starts.Count == 2 && sprite.Frame == 0 && sprite.FrameProgress == 0, "new series restarts");
}

foreach (var (card, expected) in new (CardModel, string?)[]
{
    (new CardModel { Type = CardType.Attack }, "attack"),
    (new CardModel { Type = CardType.Power }, "cast"),
    (new CardModel { Type = CardType.Skill }, "cast"),
    (new CardModel { Type = CardType.Skill, GainsBlock = true }, "block"),
    (new Maul { Type = CardType.Attack }, null),
    (new ShinGetterCardBase { Type = CardType.Attack }, null),
    (new ShinGetterCardBase { Type = CardType.Skill }, null),
    (new ShinGetterCardBase { Type = CardType.Power }, null)
})
{
    begin(card);
    commit(new CardPlay(card, card.Owner));
    Check(card.Owner.Creature.Starts.SequenceEqual(expected == null ? [] : new[] { expected }), "original routing");
}

var player = new Player();
var other = new Player { Character = new object() };
var radiated = new ShinGetterCardBase { Type = CardType.Status, Owner = player };
var s = player.Creature;
commit(new CardPlay(radiated, other));
Check(s.Starts.Count == 0 && other.Creature.Starts.Count == 0, "non-Getter player");
commit(new CardPlay(new CardModel { Type = CardType.Curse, Owner = other }, player));
Check(s.Animation == "cast" && other.Creature.Starts.Count == 0, "player rather than transferred owner");

void Cast() => commit(new CardPlay(radiated, player));
void Named(string trigger, string name) => NShinGetterStaticVisuals.TryPlayCardAction(s, trigger, name);
Named("Cast", "SGC_GetterBeam");
Check(s.Animation == "getter_beam", "prior protected clip");
Cast();
SM.TryPlay(s, "Hit");
SM.TryPlay(s, "Hit");
Check(s.Animation == "cast", "self damage must not erase cast");
int count = s.Starts.Count;
s.Finish();
Check(s.Animation == "block" && s.Starts.Count == count + 1, "one pending hit");
s.Finish();
Check(s.Animation == "idle", "deferred hit drains");
foreach (var type in new[] { CardType.Power, CardType.Skill, CardType.Attack })
{
    Cast();
    SM.TryPlay(s, "Hit");
    s.SetFrameAndProgress(8, .5f);
    begin(new CardModel { Type = type, Owner = player });
    Check(s.Frame == 0 && s.FrameProgress == 0 && s.Animation == (type == CardType.Attack ? "attack" : "cast"),
        "next native action takes over");
    s.Finish();
    Check(s.Animation == "idle", "no stale hit");
}
Cast();
Check(SM.TryStartFreshAttack(s, NShinGetterSpriteSequence.EnsureLoaded), "fresh attack takes over");
Cast();
Named("Cast", "SGC_GetterBeam");
SM.TryPlay(s, "Cast");
Check(s.Animation == "getter_beam", "next protected clip still owns the track");
Named("StarSlash", "SGC_StarSlash");
s.Manual = true;
Cast();
Check(s.Animation == "star_slash", "manual sequence retained");
s.Manual = false;
Cast();
SM.TryPlay(s, "Hit");
CombatManager.Instance.IsOverOrEnding = true;
s.Finish();
Check(s.Animation == "idle", "no deferred hit after combat");
Console.WriteLine($"issue#355 PASS {checks} offline checks");
