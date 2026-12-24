#nullable enable
using System;
using Godot;

namespace ShinGetterMod.Nodes.Screens;

internal sealed partial class NShinGetterMechanics : Node2D
{
    internal float[][]? Jets;
    internal float[][]? Wheels;
    internal float[][]? FrontWheels;
    internal float[][][]? Tracks;
    private static readonly Color Ink = new("09080d");
    private static readonly Color Paper = new("fffef6");
    private readonly Vector2[] _band = new Vector2[4];
    private const int HalfTurnSegments = 32;
    private readonly Vector2[] _helix = new Vector2[2 * (HalfTurnSegments + 1)];
    private float _phase;

    internal void Advance(float phase)
    {
        _phase = phase;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Jets != null)
        {
            for (int i = 0; i < Jets.Length; i++) Jet(Jets[i], i);
            Drill();
        }
        if (Tracks != null)
            foreach (var path in Tracks) Belt(path);
        if (Wheels != null)
            foreach (var wheel in Wheels) Wheel(wheel);
        // Both front hubs sit in front of the track assemblies, including their road wheels.
        if (FrontWheels != null)
            foreach (var wheel in FrontWheels) FrontWheel(wheel);
    }

    private void Jet(float[] p, int side)
    {
        var left = new Vector2(p[0], p[1]);
        var right = new Vector2(p[2], p[3]);
        var nozzle = (left + right) / 2;
        var end = new Vector2(p[4], p[5]);
        float beat = 0.926f + 0.054f * Mathf.Sin(37 * _phase + side) + 0.02f * Mathf.Sin(57 * _phase + side);
        var tip = nozzle.Lerp(end, beat);
        var waist = nozzle.Lerp(tip, 0.36f);
        var wide = (right - left) * 0.63f;
        var notch = new Vector2(p[6], p[7]);
        _band[0] = left;
        _band[1] = notch;
        _band[2] = waist;
        _band[3] = waist - wide;
        DrawColoredPolygon(_band, Paper);
        _band[0] = notch;
        _band[1] = right;
        _band[2] = waist + wide;
        _band[3] = waist;
        DrawColoredPolygon(_band, Paper);
        _band[0] = waist - wide;
        _band[1] = waist + wide;
        _band[2] = tip;
        _band[3] = waist.Lerp(tip, 0.42f) - wide * 0.7f;
        DrawColoredPolygon(_band, Paper);
        Vector2 edge = (right - left) * 0.15f;
        DrawLine(right, tip, new Color(0.64f, 0.96f, 1f, 0.8f), 2f, true);
        DrawLine(left + edge, left.Lerp(tip, 0.65f), new Color(0.82f, 1f, 1f), 2f, true);
    }

    // Project a conical helix. Only the front half-turn is visible; the tip and hub stay fixed.
    private void Drill()
    {
        var tip = new Vector2(718, 102);
        var hub = new Vector2(788, 447);
        var radial = (hub - tip).Normalized().Orthogonal();
        _band[0] = tip;
        _band[1] = hub.Lerp(tip, 0.08f) + radial * 33;
        _band[2] = hub;
        _band[3] = hub.Lerp(tip, 0.08f) - radial * 33;
        DrawColoredPolygon(_band, Ink);
        float offset = Mathf.PosMod(9 * _phase / Mathf.Tau, 1f);
        for (int turn = -1; turn <= 8; ++turn)
        {
            float start = Math.Max(-0.25f, 0.015f * 9.2f - turn - offset);
            float end = Math.Min(0.25f, 0.89f * 9.2f - turn - offset);
            if (start >= end - 0.001f) continue;
            // Keep the angular sampling density when only a sliver of the flight is visible.
            int segments = Mathf.CeilToInt((end - start) * 2 * HalfTurnSegments);
            var flight = _helix.AsSpan(0, 2 * (segments + 1));
            for (int i = 0; i <= segments; ++i)
            {
                float theta = Mathf.Lerp(start, end, (float)i / segments) * Mathf.Tau;
                float z = Mathf.Clamp((turn + offset + theta / Mathf.Tau) / 9.2f, 0.015f, 0.89f);
                // The raised flight projects past the shaft, as in the artwork.
                float radius = z * 45f;
                Vector2 point = tip.Lerp(hub, z) + radial * (radius * Mathf.Sin(theta))
                    + new Vector2(0f, (0.32f * Mathf.Sin(theta) - 0.24f * Mathf.Cos(theta)) * radius);
                flight[i] = point;
                float bevel = Mathf.Cos(theta);
                flight[flight.Length - 1 - i] = point + new Vector2(0, 0.5f + z * 8f * bevel);
            }
            DrawFlight(flight);
        }
        float reflection = Mathf.Sin(_phase * 9f);
        float light = 0.25f + 0.7f * Mathf.Pow(Mathf.Max(0, Mathf.Cos(_phase * 9f)), 2f);
        DrawLine(tip.Lerp(hub, 0.28f) + radial * (reflection * 7f),
            tip.Lerp(hub, 0.88f) + radial * (reflection * 22f), new Color(Paper, light), 4, true);
    }

    private void DrawFlight(ReadOnlySpan<Vector2> flight)
    {
        DrawPolyline(flight, Ink, 2f, true);
        // The two edges share X samples in reverse order. Join each pair directly:
        // a clipped turn can be too thin for polygon area tests at the hub coordinates.
        int segments = flight.Length / 2 - 1;
        Span<int> indices = stackalloc int[6 * segments];
        for (int i = 0; i < segments; ++i)
        {
            int j = flight.Length - 1 - i;
            int k = 6 * i;
            indices[k] = i;
            indices[k + 1] = i + 1;
            indices[k + 2] = j - 1;
            indices[k + 3] = i;
            indices[k + 4] = j - 1;
            indices[k + 5] = j;
        }
        RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(), indices, flight, [Paper],
            default, default, default, default, -1);
    }

    private static Vector2 Rail(float[][] path, int side, float t)
    {
        float p = Mathf.Clamp(t, 0f, 1f) * (path.Length - 1);
        int i = Math.Min((int)p, path.Length - 2);
        var a = path[i];
        var b = path[i + 1];
        return new Vector2(a[side], a[side + 1]).Lerp(new Vector2(b[side], b[side + 1]), p - i);
    }

    private void Belt(float[][] path)
    {
        for (int i = 0; i < 4; ++i)
            Strip(path, i / 4f, (i + 1) / 4f, Ink);
        // Constant belt speed shared by both sides. The offset wraps by one link.
        float offset = Mathf.PosMod(_phase * 24 / Mathf.Tau, 1f);
        for (int i = -1; i < 10; ++i)
        {
            float t = (i + offset) / 10f;
            float start = Math.Max(0f, t);
            float end = Math.Min(1f, t + 0.073f);
            // At wrap, float rounding can collapse both rails to their endpoints.
            // Skip the paper and its inset together below 0.04 model pixels of travel.
            if (end - start < 0.0001f) continue;
            Strip(path, start, end, Paper);
            _band[0] = _band[0].Lerp(_band[1], 0.16f);
            _band[1] = _band[0].Lerp(_band[1], 0.55f);
            _band[3] = _band[0].Lerp(_band[3], 0.34f);
            _band[2] = _band[1].Lerp(_band[2], 0.34f);
            DrawColoredPolygon(_band, Ink);
        }
    }

    private void Strip(float[][] path, float start, float end, Color color)
    {
        _band[0] = Rail(path, 0, start);
        _band[1] = Rail(path, 2, start);
        _band[2] = Rail(path, 2, end);
        _band[3] = Rail(path, 0, end);
        DrawColoredPolygon(_band, color);
    }

    private float WheelAngle => -_phase * 3f;

    private void FrontWheel(float[] wheel)
    {
        // Keep the axle and projected rim stationary. Cover the painted slash before
        // drawing the turning crossbar inside the same foreshortened wheel plane.
        float r = wheel[2];
        DrawSetTransform(new Vector2(wheel[0], wheel[1]), wheel[4], new Vector2(wheel[3], 1f));
        // Only the inboard tire needs a white underside against the black track housing.
        float lip = wheel[5];
        DrawCircle(Vector2.Zero, r + lip + 4f, Ink, true, -1f, true);
        if (lip > 0)
            DrawArc(Vector2.Zero, r + lip, 0.55f, 1.94f, 24, Paper, 2.65f, true);
        DrawCircle(Vector2.Zero, r, Paper, true, -1f, true);
        DrawCircle(Vector2.Zero, r * 0.69f, Ink, true, -1f, true);
        DrawCircle(Vector2.Zero, r * 0.51f, Paper, true, -1f, true);
        Vector2 spoke = Vector2.Right.Rotated(WheelAngle - 0.8f - wheel[4]) * (r * 0.56f);
        DrawLine(-spoke, spoke, Ink, r * 0.34f, true);
        DrawCircle(spoke * 0.75f, r * 0.075f, Paper, true, -1f, true);
        DrawSetTransform(Vector2.Zero);
    }

    private void Wheel(float[] wheel)
    {
        // The near face is foreshortened. Keep its ellipse fixed while the spokes turn.
        DrawSetTransform(new Vector2(wheel[0], wheel[1]), -0.38f, new Vector2(0.65f, 1f));
        float r = wheel[2];
        DrawCircle(Vector2.Zero, r, Ink);
        DrawArc(Vector2.Zero, r * 0.86f, 0, Mathf.Tau, 40, new Color("504c59"), 2f, true);
        for (int spoke = 0; spoke < 3; ++spoke)
        {
            float a = WheelAngle + spoke * Mathf.Tau / 3f;
            DrawArc(Vector2.Zero, r * 0.78f, a, a + 1.02f, 12, spoke == 0 ? Paper : new Color("888498"), 3f, true);
        }
        DrawCircle(Vector2.Zero, r * 0.2f, new Color("84818a"));
        DrawSetTransform(Vector2.Zero);
    }
}
