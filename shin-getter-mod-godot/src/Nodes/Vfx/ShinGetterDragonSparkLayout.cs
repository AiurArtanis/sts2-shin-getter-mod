#nullable enable
using System;
using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using ShinGetterMod.Nodes.Combat;
using static ShinGetterMod.Nodes.Combat.NShinGetterShiningSparkSequence;

namespace ShinGetterMod.Nodes.Vfx;

// Geometry belongs to one native bubble. The original follower still handles
// pause, entry, font, the fixed 1.95 release multiplier and the native fade.
internal sealed class ShinGetterDragonSparkLayout(
    NCombatRoom room, AnimatedSprite2D actor, bool release, NSpeechBubbleVfx root, Func<Rect2> measure)
{
    internal const float Inset = 3f;
    private readonly Sprite2D? _bubble = root.GetNodeOrNull<Sprite2D>("%Bubble");
    private readonly Sprite2D? _shadow = root.GetNodeOrNull<Sprite2D>("%Shadow");
    private readonly Node2D? _contents = root.GetNodeOrNull<Node2D>("%Contents");
    private Polygon2D? _tail;
    private Vector2 _head;
    private bool _facingLeft;
    private bool? _right;
    private bool _bottom;
    private Rect2 _occupied;

    internal bool Owns(Creature owner) =>
        ShinGetterCombatVfx.IsCurrentRoom(room) && !actor.IsQueuedForDeletion()
        && room.GetCreatureNode(owner) is { } speaker && !speaker.IsQueuedForDeletion()
        && speaker.Visuals.GetNodeOrNull<AnimatedSprite2D>("Visuals/ShinDragon") == actor;

    internal Rect2 Update(Rect2 body, Rect2 occupied)
    {
        _occupied = occupied;
        var host = actor.GetGlobalTransformWithCanvas();
        _facingLeft = (host.X.X < 0f) ^ actor.FlipH;
        var head = NShinGetterSpine.SunshineSpeaker(actor);
        _head = head ?? body.GetCenter() - new Vector2(0, body.Size.Y * 0.25f);
        if (head == null || actor.Animation != NShinGetterSpriteSequence.ShiningSparkAnimationName)
            return body.Expand(_head);

        // The Spine dash also moves *inside* the host. The old 720px frame
        // alone misses the advancing head and arms by hundreds of local units.
        var flip = new Vector2(actor.FlipH ? -1 : 1, actor.FlipV ? -1 : 1);
        var pose = host * new Transform2D(0f, flip, 0f, actor.Offset);
        if (Mathf.Abs(pose.Determinant()) < 0.000001f) return body.Expand(_head);
        return TransformRect(SparkBounds((pose.AffineInverse() * _head).X), pose);
    }

    internal static Rect2 SparkBounds(float headX)
    {
        // Conservative visible body envelope sampled over 0.40–2.61 s in
        // host-local pixels. Exclude the dropped axe and full-screen particles.
        float back = Mathf.Max(-336f, headX - 516f);
        float front = Mathf.Max(272f, headX + 224f);
        float feet = 340f - 0.18f * headX;
        return new Rect2(back, -360f, front - back, feet + 360f);
    }

    internal bool TryPlace(Vector2 size, Rect2 body, Rect2 view, float gap, out Rect2 result, bool native = false)
    {
        result = default;
        if (!ShinGetterSubtitleLayout.IsUsable(view) || !ShinGetterSubtitleLayout.IsUsable(body)
            || !_head.IsFinite() || !size.IsFinite() || size.X > view.Size.X || size.Y > view.Size.Y) return false;
        // Rotation changes the drawn bounds slightly each pass. Reserve a
        // small rounding margin so edge contact doesn't force compact text.
        var inset = view.Grow(-Inset);
        // Keep each line on its chosen side across entry, rush and recovery.
        // Prefer the upper front for Shining, the trailing side for Spark.
        bool preferredRight = _right ?? (release ? _facingLeft : !_facingLeft);
        int attempts = native ? (_right.HasValue ? 1 : 2) : 4;
        for (int i = 0; i < attempts; i++)
        {
            // Try the same edge at the other height, then the opposite edge.
            bool right = preferredRight ^ (i >= 2);
            bool bottom = _bottom ^ (i % 2 == 1);
            var position = new Vector2(right ? inset.End.X - size.X : inset.Position.X,
                bottom ? inset.End.Y - size.Y : inset.Position.Y);
            var rect = new Rect2(position, size);
            if (!Fits(rect, body, view, gap)) continue;
            if (!native) (_right, _bottom) = (right, bottom);
            result = rect;
            return true;
        }
        return false;
    }

    private bool Fits(Rect2 rect, Rect2 body, Rect2 view, float gap) =>
        ShinGetterSubtitleLayout.Fits(rect, body, view, gap)
        && (!ShinGetterSubtitleLayout.IsUsable(_occupied) || !rect.Grow(16f).Intersects(_occupied));

    internal bool PlaceNative(Control text, Transform2D canvas, Rect2 body, Rect2 view,
        float gap, out Rect2 drawn)
    {
        drawn = default;
        if (_bubble == null || _shadow == null || _contents == null
            || !ShinGetterSubtitleLayout.IsUsable(view) || !_head.IsFinite()) return false;
        var inverse = canvas.AffineInverse();
        for (int i = 0; i < 6; i++)
        {
            Rect2 actual = measure();
            if (!TryPlace(actual.Size, body, view, gap, out var target, native: true)) return false;
            root.Position += inverse.BasisXform(target.Position - actual.Position);
            var center = text.GetRect().GetCenter();
            var aim = _contents.GetGlobalTransformWithCanvas().AffineInverse() * _head - center;
            bool right = aim.X > 0f, up = aim.Y < 0f;
            _shadow.FlipH = _bubble.FlipH = right;
            _shadow.FlipV = _bubble.FlipV = up;
            var axes = new Vector2(right ? 1f : -1f, up ? -1f : 1f) * _bubble.Scale;
            _bubble.Rotation = NShinGetterSunshineSubtitle.TailAngle(aim, axes);
            _bubble.Position = center + new Vector2(0f, 25.5f * axes.Y).Rotated(_bubble.Rotation);
            // Rotation changes the shadow and therefore the bounds. Measure
            // the result, never accept a placement using pre-rotation bounds.
            var after = measure();
            if (!Fits(after, body, view, gap)) continue;
            _right = after.GetCenter().X > view.GetCenter().X;
            _bottom = after.GetCenter().Y > view.GetCenter().Y;
            drawn = after;
            return true;
        }
        return false;
    }

    internal void PointCompact(Node2D caption, Color color, Rect2 rect, Vector2 scale)
    {
        if (_tail == null)
        {
            _tail = new Polygon2D { Color = color };
            caption.AddChild(_tail);
        }
        // Keep the fixed-font fallback readable. Its short pointer fits
        // within both the 16px viewport inset and the 24px body gap.
        var direction = (_head - rect.GetCenter()).Normalized();
        var half = rect.Size * 0.5f;
        float dx = half.X / Mathf.Max(0.0001f, Mathf.Abs(direction.X));
        float dy = half.Y / Mathf.Max(0.0001f, Mathf.Abs(direction.Y));
        var start = half + direction * Mathf.Min(dx, dy);
        var wing = (dx < dy ? Vector2.Down : Vector2.Right) * 8f;
        _tail.Polygon = new[] { (start - wing) / scale, (start + wing) / scale,
            (start + direction * 15f) / scale };
    }
}
