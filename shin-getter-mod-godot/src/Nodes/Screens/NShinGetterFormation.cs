#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using MegaCrit.Sts2.Core.Logging;

namespace ShinGetterMod.Nodes.Screens;

/// <summary>Independent cutout rigs. All joints and UVs use the approved 1920 × 1080 canvas.</summary>
internal sealed partial class NShinGetterFormation : Node2D
{
    private const string Root = "res://animations/character_select/shin_getter/";
    private readonly Dictionary<string, Node2D> _models = new();
    private readonly List<(Node2D Wing, float Degrees)> _wings = new();
    private Control _screen = null!;
    private NShinGetterMechanics _drill = null!;
    private NShinGetterMechanics _tracks = null!;
    private Sprite2D _axe = null!;
    private float _bodyMotion;
    private double _elapsed;

    internal static void Install(Control screen)
    {
        if (screen.GetNodeOrNull<Node>("Formation") != null) return;
        var formation = new NShinGetterFormation { Name = "Formation", _screen = screen };
        try
        {
            formation.Build();
            screen.AddChild(formation);
            screen.GetNode<TextureRect>("Portrait").Visible = false;
            formation.Pose();
        }
        catch (Exception error)
        {
            formation.Free();
            Log.Error($"Getter formation unavailable, keeping full illustration: {error.Message}");
        }
    }

    private void Build()
    {
        using var file = JsonDocument.Parse(FileAccess.GetFileAsString(Root + "formation.json"));
        var plan = file.RootElement;
        _bodyMotion = plan.GetProperty("bodyMotion").GetSingle();
        var ink = GD.Load<Texture2D>(Root + "formation.png") ?? throw new InvalidOperationException("formation");
        var blade = GD.Load<Texture2D>(Root + "tomahawk.svg") ?? throw new InvalidOperationException("tomahawk");
        var matte = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://shaders/shin_getter_formation.gdshader")
                ?? throw new InvalidOperationException("ink matte")
        };
        foreach (var name in new[] { "two", "three", "one" })
        {
            var spec = plan.GetProperty(name);
            var model = new Node2D { Name = name, Position = Point(spec, 2), Scale = Vector2.One * spec[4].GetSingle() };
            _models.Add(name, model);
            AddChild(model);
            model.AddChild(new Node2D { Name = "Pivot", Position = -Point(spec, 0) });
        }
        var two = _models["two"].GetChild<Node2D>(0);
        var three = _models["three"].GetChild<Node2D>(0);
        var one = _models["one"].GetChild<Node2D>(0);
        _drill = new NShinGetterMechanics { Name = "DrillAndJets", Jets = plan.GetProperty("jets").Deserialize<float[][]>()! };
        two.AddChild(_drill);
        foreach (var part in plan.GetProperty("parts").EnumerateArray())
        {
            var parent = _models[part[1].GetString()!].GetChild<Node2D>(0);
            var pivot = Point(part, 2);
            var uv = Points(part[5]);
            var polygon = new Vector2[uv.Length];
            for (int i = 0; i < uv.Length; ++i)
                polygon[i] = uv[i] - pivot;
            var mesh = new Polygon2D
            {
                Name = part[0].GetString()!, Position = pivot, Texture = ink, Material = matte,
                Polygon = polygon, UV = uv
            };
            parent.AddChild(mesh);
            if (part[4].GetSingle() != 0f) _wings.Add((mesh, part[4].GetSingle()));
        }
        _axe = new Sprite2D { Name = "Tomahawk", Texture = blade, Centered = false, Position = new Vector2(610, -140) };
        one.AddChild(_axe);
        // Mask the painted tread highlights, leaving the fork of the near wheel exposed.
        three.AddChild(new Polygon2D
        {
            Name = "TrackBacking", Color = new Color("09080d"), Polygon = Points(plan.GetProperty("trackBacking"))
        });
        _tracks = new NShinGetterMechanics
        {
            Name = "RunningGear", Tracks = plan.GetProperty("tracks").Deserialize<float[][][]>()!,
            Wheels = plan.GetProperty("wheels").Deserialize<float[][]>()!,
            FrontWheels = plan.GetProperty("frontWheels").Deserialize<float[][]>()!
        };
        three.AddChild(_tracks);
    }

    private static Vector2 Point(JsonElement array, int index) =>
        new(array[index].GetSingle(), array[index + 1].GetSingle());

    private static Vector2[] Points(JsonElement array)
    {
        var points = new Vector2[array.GetArrayLength() / 2];
        for (int i = 0; i < points.Length; ++i)
            points[i] = Point(array, 2 * i);
        return points;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        _elapsed = (_elapsed + delta) % 12.0;
        Pose();
    }

    private void Pose()
    {
        // The plate uses cover. The formation uses contain, biased right to clear the character text.
        Vector2 size = _screen.Size;
        float factor = Math.Min(size.X / 1920f, size.Y / 1080f);
        Scale = Vector2.One * factor;
        Position = (size - new Vector2(1920, 1080) * factor) * new Vector2(0.72f, 0.5f);
        float phase = (float)_elapsed * Mathf.Tau / 12f;
        float rise = Mathf.Sin(phase * 3f);
        _models["one"].Position = new Vector2(1444, 338) + _bodyMotion * new Vector2(5 * Mathf.Cos(phase * 3f), -8 * rise);
        _models["one"].Rotation = _bodyMotion * 0.009f * Mathf.Sin(3f * phase + 0.5f);
        foreach (var (wing, angle) in _wings)
            wing.RotationDegrees = angle * Mathf.Sin(phase * 3f - 0.65f);
        _models["two"].Position = new Vector2(851, 546) + _bodyMotion * new Vector2(3f * rise, 7f * Mathf.Sin(phase * 4f + 0.2f));
        _models["three"].Position = new Vector2(1546, 793 + _bodyMotion * 1.4f * Mathf.Sin(phase * 12f));
        _drill.Advance(phase);
        _tracks.Advance(phase);
        QueueRedraw();
    }

    public override void _Draw()
    {
        // A fleeting pair of green glints in the convergence, never a fourth silhouette.
        float pulse = Math.Max(0f, Mathf.Cos((float)_elapsed * Mathf.Tau / 12f));
        float alpha = 0.54f * Mathf.Pow(pulse, 18f);
        if (alpha < 0.003f) return;
        foreach (var side in new[] { -1, 1 })
        {
            Vector2 nose = new(1270f + side * 5f, 579f);
            Vector2 tip = nose + new Vector2(side * 45f, -17f);
            DrawLine(nose, tip, new Color(0.1f, 1f, 0.55f, alpha * 0.3f), 10f, true);
            DrawColoredPolygon(new[] { nose, tip, nose + new Vector2(side * 19f, 0) },
                new Color(0.21f, 1f, 0.63f, alpha));
        }
    }
}
