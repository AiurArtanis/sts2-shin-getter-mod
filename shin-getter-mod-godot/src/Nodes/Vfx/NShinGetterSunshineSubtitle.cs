#nullable enable
using System;
using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using ShinGetterMod.Nodes.Combat;
using static ShinGetterMod.Nodes.Combat.NShinGetterShiningSparkSequence;

namespace ShinGetterMod.Nodes.Vfx;

// Only the original TalkCmd instance for line 017 owns this follower. The
// native entry, text, bob, fade and the per-player voice lifetime stay intact.
internal sealed partial class NShinGetterSunshineSubtitle : Node
{
    private NSpeechBubbleVfx _root = null!;
    private Node2D _contents = null!;
    private Sprite2D _bubble = null!, _shadow = null!;
    private Control _text = null!;
    private NCombatRoom _room = null!;
    private Creature _owner = null!;
    private NCreature _speaker = null!;
    private AnimatedSprite2D _actor = null!;
    private Func<bool> _current = null!;
    private Vector2 _nativeScale;

    internal static void Attach(NSpeechBubbleVfx subtitle, Creature owner, Func<bool> current)
    {
        var room = NCombatRoom.Instance;
        if (room?.GetCreatureNode(owner) is not { } speaker || speaker.Entity != owner
            || subtitle.GetNodeOrNull<Node2D>("%Contents") is not { } contents
            || subtitle.GetNodeOrNull<Sprite2D>("%Bubble") is not { } bubble
            || subtitle.GetNodeOrNull<Sprite2D>("%Shadow") is not { } shadow
            || subtitle.GetNodeOrNull<Control>("%Text") is not { } text) return;

        // The card starts the voice just before it switches the animation.
        // Bind to the visible host of this speaker, never the first player in the room.
        foreach (string name in new[] { "GetterOne", "ShinDragon" })
        {
            var actor = speaker.Visuals.GetNodeOrNull<AnimatedSprite2D>("Visuals/" + name);
            if (actor == null || !IsActuallyVisible(actor)) continue;
            subtitle.AddChild(new NShinGetterSunshineSubtitle
            {
                _root = subtitle, _contents = contents, _bubble = bubble, _shadow = shadow, _text = text,
                _room = room, _owner = owner, _speaker = speaker, _actor = actor, _current = current,
                _nativeScale = subtitle.Scale
            });
            return;
        }
    }

    // Run after both the native entry tween and the current Spine pose.
    public override void _Ready() => RenderingServer.FramePreDraw += Layout;
    public override void _ExitTree() => RenderingServer.FramePreDraw -= Layout;

    private void Layout()
    {
        if (!IsInsideTree() || IsQueuedForDeletion() || !IsInstanceValid(_root)
            || _root.IsQueuedForDeletion()) return;
        if (!_current() || !ShinGetterCombatVfx.IsCurrentRoom(_room)
            || !IsInstanceValid(_speaker) || _speaker.IsQueuedForDeletion() || _owner.IsDead
            || _room.GetCreatureNode(_owner) != _speaker
            || !IsInstanceValid(_actor) || _actor.IsQueuedForDeletion() || !IsActuallyVisible(_actor)
            || !IsInstanceValid(_contents) || !IsInstanceValid(_bubble) || !IsInstanceValid(_shadow) || !IsInstanceValid(_text))
        {
            QueueFree(); // Do not reposition a retiring line or touch its successor.
            return;
        }

        if (_root.GetParent() is not CanvasItem parent || !IsInstanceValid(_speaker.Hitbox)) return;
        var canvas = parent.GetGlobalTransformWithCanvas();
        if (!canvas.IsFinite() || Mathf.Abs(canvas.Determinant()) < 0.000001f) return;
        Rect2 viewport = _root.GetViewport().GetVisibleRect().Grow(-16f);
        Rect2 body = Bounds(_speaker.Hitbox);
        if (!ShinGetterSubtitleLayout.IsUsable(viewport) || !ShinGetterSubtitleLayout.IsUsable(body)) return;
        Vector2 head = NShinGetterSpine.SunshineSpeaker(_actor)
            ?? _speaker.Visuals.TalkPosition?.GetGlobalTransformWithCanvas().Origin
            ?? new Vector2(body.GetCenter().X, body.Position.Y);
        if (!head.IsFinite()) return;
        bool facingLeft = (_actor.GetGlobalTransformWithCanvas().X.X < 0f) ^ _actor.FlipH;

        // Reserve the full-size bubble at entry. Re-selecting a side from the
        // growing sprite's current size would jump across the cast mid-tween.
        Vector2 native = new Vector2(336f, 234f) * (_nativeScale * canvas.Scale).Abs();
        var (band, center, scale) = Place(viewport, body, native, facingLeft, _actor.Name == "ShinDragon");
        _root.Scale = _nativeScale * scale;
        bool pointUp = center.Y > body.Position.Y;
        center += _root.GetGlobalTransformWithCanvas().BasisXform(_contents.Position);
        var inverse = canvas.AffineInverse();
        Move(inverse, center - Bounds(_text).GetCenter());
        // Aiming changes the shadow's extents; fitting them can in turn
        // move the tail. Bound the correction and keep the final pixels inside.
        for (int pass = 0; pass < 6; pass++)
        {
            PointAt(head, pointUp);
            Rect2 drawn = VisibleBounds();
            float fit = Fit(drawn.Size, band.Size);
            if (fit < 1f)
            {
                Vector2 pivot = Bounds(_text).GetCenter();
                _root.Scale *= fit * 0.99f;
                Move(inverse, pivot - Bounds(_text).GetCenter());
                drawn = VisibleBounds();
            }
            Vector2 shift = ClampShift(band, drawn);
            Move(inverse, shift);
            if (fit >= 1f && shift.LengthSquared() < 0.0001f) return;
        }
        PointAt(head, pointUp);
        Move(inverse, ClampShift(band, VisibleBounds()));
    }

    private Rect2 VisibleBounds() => Bounds(_text).Merge(Bounds(_bubble)).Merge(Bounds(_shadow));

    private static Vector2 ClampShift(Rect2 band, Rect2 drawn) =>
        drawn.Position.Clamp(band.Position, (band.End - drawn.Size).Max(band.Position)) - drawn.Position;

    private static Rect2 Bounds(Control control) =>
        TransformRect(new Rect2(Vector2.Zero, control.Size), control.GetGlobalTransformWithCanvas());

    private static Rect2 Bounds(Sprite2D sprite) =>
        TransformRect(sprite.GetRect(), sprite.GetGlobalTransformWithCanvas());

    private void Move(Transform2D inverse, Vector2 delta) =>
        _root.Position += inverse.BasisXform(delta);

    private static float Fit(Vector2 size, Vector2 space) =>
        Mathf.Min(1f, Mathf.Min(space.X / size.X, space.Y / size.Y));

    internal static (Rect2 Band, Vector2 Center, float Scale) Place(
        Rect2 viewport, Rect2 body, Vector2 native, bool facingLeft, bool dragon)
    {
        // The authored wind-up sweeps up to 391/505 units in front of a
        // 380-unit body. Reserve that lane even before the ball appears.
        float reach = body.Size.X * (dragon ? 1.4f : 1.1f);
        body = body.Expand(body.GetCenter() + new Vector2(facingLeft ? -reach : reach, 0f));
        var bands = ShinGetterSubtitleLayout.FreeBands(body, viewport, 16f);
        Rect2 band = bands[facingLeft ? 1 : 2];
        Rect2 opposite = bands[facingLeft ? 2 : 1];
        if (Fit(native, band.Size) < 0.7f && Fit(native, opposite.Size) > Fit(native, band.Size))
            band = opposite;
        if (Fit(native, band.Size) < 0.6f)
        {
            foreach (Rect2 vertical in new[] { bands[0], bands[3] })
                if (Fit(native, vertical.Size) > Fit(native, band.Size)) band = vertical;
        }
        if (!ShinGetterSubtitleLayout.IsUsable(band)) band = viewport;
        float scale = Fit(native, band.Size);
        Vector2 half = native * (scale * 0.5f);
        bool left = band.GetCenter().X < body.GetCenter().X;
        float x = body.GetCenter().X + (left ? -1f : 1f) * (body.Size.X * 0.5f + half.X + 24f);
        // On a short screen the rising head would cross a top-clamped bubble,
        // flipping its tail mid-cast. Stay beside the lower half in that case.
        bool high = body.Position.Y - viewport.Position.Y >= half.Y + body.Size.Y * 0.35f + 32f;
        float y = body.Position.Y + body.Size.Y * (high ? -0.48f : 0.65f);
        return (band, new Vector2(x, y).Clamp(band.Position + half, (band.End - half).Max(band.Position + half)), scale);
    }

    private void PointAt(Vector2 head, bool up)
    {
        // Text and bubble are siblings. Turn the native art around the text,
        // never rotate the letters or change the parent's animation tween.
        Vector2 center = _text.GetRect().GetCenter();
        var contents = _contents.GetGlobalTransformWithCanvas();
        Vector2 target = contents.AffineInverse() * head - center;
        bool right = target.X > 0f;
        _shadow.FlipH = _bubble.FlipH = right;
        _shadow.FlipV = _bubble.FlipV = up;
        Vector2 axes = new Vector2(right ? 1f : -1f, up ? -1f : 1f) * _bubble.Scale;
        _bubble.Rotation = TailAngle(target, axes);
        _bubble.Position = center + new Vector2(0f, 25.5f * axes.Y).Rotated(_bubble.Rotation);
    }

    internal static float TailAngle(Vector2 target, Vector2 axes)
    {
        // Both releases use speech_bubble3.png (420 x 285). From the text
        // center (210,117), the native tail runs from (168,220) to (66,264).
        Vector2 tip = new Vector2(144f, 147f) * axes;
        Vector2 ray = (new Vector2(102f, 44f) * axes).Normalized();
        float offset = Mathf.Asin(Mathf.Clamp(ray.Cross(tip) / Mathf.Max(1f, target.Length()), -1f, 1f));
        return ray.AngleTo(target) - offset;
    }
}
