#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using ShinGetterMod.Nodes.Combat;
using ShinGetterMod.Models.Powers;

namespace ShinGetterMod.Nodes.Vfx;

internal partial class NShinGetterSparkSubtitleFollower : Node
{
    private NSpeechBubbleVfx _subtitle = null!;
    private AnimatedSprite2D _sprite = null!;
    private Creature _owner = null!;
    private const string FollowerName = "ShinGetterSparkSubtitleFollower";
    private const float BodyGap = 24f;
    private const float TextPadding = 12f;
    private MegaRichTextLabel? _nativeText;
    private Node2D? _compactRoot;
    private Label? _compactText;
    private ColorRect? _compactBackground;
    private bool _layoutWarning;
    private static readonly FieldInfo? NativeTweenField = AccessTools.Field(typeof(NSpeechBubbleVfx), "_tween");
    private Tween? _entryTween;
    private bool _entryTweenPaused;
    private bool _nativeProcessingSuspended;
    private bool _nativeWasProcessing;
    private bool _textProcessingSuspended;
    private ProcessModeEnum _textProcessMode;
    private bool _pauseLayoutReady;

    private ShinGetterDragonSparkLayout? _dragon;
    private NShinGetterSparkSubtitleFollower? _fading;
    private Rect2 _drawn;

    // Only the card's two successful voice calls opt in. Playing 018/019 via
    // the console or using the same cues in another form keeps the old layout.
    internal static void BindDragonCast(NSpeechBubbleVfx? subtitle, Creature owner, bool release,
        NSpeechBubbleVfx? fading = null)
    {
        if (subtitle == null || !owner.HasPower<SGP_ShinForm>()) return;
        var room = NCombatRoom.Instance;
        var speaker = room?.GetCreatureNode(owner);
        if (room == null || speaker?.Entity != owner) return;

        // Instant mode and the missing-action fallback don't start the manual clock.
        if (!release && !subtitle.HasNode(FollowerName))
            Attach(subtitle, owner, enlarge: false, dragonIntro: true);
        var follower = subtitle.GetNodeOrNull<NShinGetterSparkSubtitleFollower>(FollowerName);
        if (follower == null || follower._sprite.Name != "ShinDragon" || follower._owner != owner) return;
        follower._dragon = new ShinGetterDragonSparkLayout(
            room, follower._sprite, release, subtitle, follower.GetBubbleViewportRect);
        if (follower.IsNodeReady()) follower.CaptureEntryTween();
        if (GodotObject.IsInstanceValid(fading)
            && fading!.GetNodeOrNull<NShinGetterSparkSubtitleFollower>(FollowerName) is { _dragon: not null } old
            && old._sprite == follower._sprite && old._owner == owner)
            follower._fading = old;
    }

    internal static void Attach(NSpeechBubbleVfx subtitle, Creature owner, bool enlarge, bool dragonIntro = false)
    {
        if (subtitle.HasNode(FollowerName)) return;
        var creatureNode = NCombatRoom.Instance?.GetCreatureNode(owner);
        if (creatureNode == null) return;
        foreach (string form in new[] { "ShinDragon", "GetterOne", "GetterTwo", "GetterThree" })
        {
            var sprite = creatureNode.Visuals.GetNodeOrNull<AnimatedSprite2D>("Visuals/" + form);
            if (sprite == null || !NShinGetterShiningSparkSequence.IsActuallyVisible(sprite)) continue;
            if (dragonIntro && form != "ShinDragon") return;
            if (!enlarge && !dragonIntro && sprite.Animation != NShinGetterSpriteSequence.ShiningSparkAnimationName) return;
            Vector2 baseScale = subtitle.Scale;
            subtitle.Scale = baseScale * (enlarge ? 1.3f * 1.5f : 1f);
            // Do not show a frame at the old, stationary TalkPosition before layout is ready.
            subtitle.Hide();
            subtitle.AddChild(new NShinGetterSparkSubtitleFollower
            {
                Name = FollowerName,
                ProcessPriority = 100,
                _subtitle = subtitle,
                _sprite = sprite,
                _owner = owner,
            });
            return;
        }
    }

    public override void _Ready()
    {
        // AddChildSafely may defer the speech root, so capture its entry tween after its own Ready.
        _subtitle.Ready += CaptureEntryTween;
        CaptureEntryTween();
        RenderingServer.FramePreDraw += OnFramePreDraw;
    }

    public override void _ExitTree()
    {
        RenderingServer.FramePreDraw -= OnFramePreDraw;
        if (GodotObject.IsInstanceValid(_subtitle)) _subtitle.Ready -= CaptureEntryTween;
        RestoreNativePause();
    }

    private void OnFramePreDraw()
    {
        // Native bubble tweens run after _Process; measure their final transforms before drawing.
        if (!IsInsideTree() || IsQueuedForDeletion() || !GodotObject.IsInstanceValid(_subtitle)
            || _subtitle.IsQueuedForDeletion()) return;
        _Process(0d);
    }

    public override void _Process(double delta)
    {
        if (!GodotObject.IsInstanceValid(_sprite) || !_sprite.IsInsideTree()
            || !NShinGetterShiningSparkSequence.IsActuallyVisible(_sprite)
            || _owner.IsDead || CombatManager.Instance.IsOverOrEnding
            || (_dragon != null && !_dragon.Owns(_owner)))
        {
            RestoreNativePause();
            _subtitle.Hide();
            QueueFree();
            return;
        }
        FreezeFontSize();
        bool paused = CombatManager.Instance.IsPaused;
        if (paused)
        {
            SuspendNativeSpeech();
            if (_entryTween == null)
            {
                // Unknown native lifecycle: never claim a stable paused layout while its tween can run.
                HideUnplaceableSubtitle();
                return;
            }
            // Correct the transition frame once, then keep both native transforms and placement frozen.
            if (_pauseLayoutReady) return;
        }
        else
        {
            RestoreNativePause();
            _pauseLayoutReady = false;
        }
        if (_subtitle.GetParent() is not CanvasItem parent) return;
        Transform2D parentCanvas = parent.GetGlobalTransformWithCanvas();
        if (!parentCanvas.IsFinite() || Mathf.Abs(parentCanvas.Determinant()) < 0.000001f)
        {
            HideUnplaceableSubtitle();
            return;
        }
        Rect2 body = NShinGetterShiningSparkSequence.TransformRect(
            NShinGetterShiningSparkSequence.GetFrameLocalRect(_sprite), _sprite.GetGlobalTransformWithCanvas());
        Rect2 bubble = _dragon == null ? GetBubbleViewportRect() : default;
        Rect2 viewport = _subtitle.GetViewport().GetVisibleRect().Grow(-16f);
        if (_dragon != null)
        {
            _drawn = default;
            var occupied = GodotObject.IsInstanceValid(_fading) && !_fading!.IsQueuedForDeletion()
                ? _fading._drawn : default;
            body = _dragon.Update(body, occupied);
        }
        if (_dragon != null || _compactRoot != null || _nativeText == null || !ShinGetterSubtitleLayout.IsUsable(bubble)
            || !ShinGetterSubtitleLayout.TryPlace(bubble.Size, body, viewport, BodyGap, out Rect2 placed))
        {
            bool native = _dragon != null && _compactRoot == null && _nativeText != null
                && _dragon.PlaceNative(_nativeText, parentCanvas, body, viewport, BodyGap, out _drawn);
            if (native || TryCompactLayout(body, viewport)) _subtitle.Show();
            else HideUnplaceableSubtitle();
            _pauseLayoutReady = paused;
            return;
        }
        Vector2 shift = placed.Position - bubble.Position;
        Vector2 viewportPosition = _subtitle.GetGlobalTransformWithCanvas().Origin + shift;
        _subtitle.Position = parent.GetGlobalTransformWithCanvas().AffineInverse() * viewportPosition;
        _subtitle.Show();
        _pauseLayoutReady = paused;
    }

    private void CaptureEntryTween()
    {
        _entryTween ??= NativeTweenField?.GetValue(_subtitle) as Tween;
        if (_dragon != null) _entryTween ??= DragonEntry();
    }

    // 115 wraps the entry in OwnerFreeingTween -> OwnedTween. Do not
    // pause or resume a later fade just because it reuses the wrapper.
    private Tween? DragonEntry()
    {
        if (_dragon == null) return null;
        object? wrapper = NativeTweenField?.GetValue(_subtitle);
        if (wrapper?.GetType().Name != "OwnerFreeingTween") return null;
        object? owned = AccessTools.Field(wrapper.GetType(), "_tween")?.GetValue(wrapper);
        return owned == null ? null : AccessTools.Field(owned.GetType(), "_tween")?.GetValue(owned) as Tween;
    }

    private void SuspendNativeSpeech()
    {
        if (!_nativeProcessingSuspended)
        {
            _nativeWasProcessing = _subtitle.IsProcessing();
            _subtitle.SetProcess(false);
            _nativeProcessingSuspended = true;
        }
        if (_nativeText != null && !_textProcessingSuspended)
        {
            _textProcessMode = _nativeText.ProcessMode;
            _nativeText.ProcessMode = ProcessModeEnum.Disabled;
            _textProcessingSuspended = true;
        }
        // Only pause the captured entry tween. AnimOut replaces it; that fade must keep its lifetime.
        if (GodotObject.IsInstanceValid(_entryTween) && _entryTween!.IsValid()
            && (ReferenceEquals(NativeTweenField?.GetValue(_subtitle), _entryTween)
                || ReferenceEquals(DragonEntry(), _entryTween)) && _entryTween.IsRunning())
        {
            _entryTween.Pause();
            _entryTweenPaused = true;
        }
    }

    private void RestoreNativePause()
    {
        if (GodotObject.IsInstanceValid(_subtitle) && !_subtitle.IsQueuedForDeletion())
        {
            if (_nativeProcessingSuspended) _subtitle.SetProcess(_nativeWasProcessing);
            if (_textProcessingSuspended && GodotObject.IsInstanceValid(_nativeText))
                _nativeText!.ProcessMode = _textProcessMode;
            if (_entryTweenPaused && GodotObject.IsInstanceValid(_entryTween) && _entryTween!.IsValid()
                && (ReferenceEquals(NativeTweenField?.GetValue(_subtitle), _entryTween)
                    || ReferenceEquals(DragonEntry(), _entryTween))) _entryTween.Play();
        }
        _nativeProcessingSuspended = false;
        _textProcessingSuspended = false;
        _entryTweenPaused = false;
    }

    private void HideUnplaceableSubtitle()
    {
        _subtitle.Hide();
        if (_layoutWarning) return;
        GD.PushWarning("Shining/Spark subtitle: invalid canvas or no viewport space for the complete text at the requested font size.");
        _layoutWarning = true;
    }

    private void FreezeFontSize()
    {
        if (_nativeText != null) return;
        _nativeText = _subtitle.GetNodeOrNull<MegaRichTextLabel>("%Text");
        if (_nativeText == null) return;
        _nativeText.AutoSizeEnabled = false;
        foreach (string name in new[] { "normal", "bold", "italics", "bold_italics", "mono" })
            _nativeText.AddThemeFontSizeOverride(name + "_font_size", _nativeText.MaxFontSize);
    }

    private bool TryCompactLayout(Rect2 body, Rect2 viewport)
    {
        if (_nativeText == null || !ShinGetterSubtitleLayout.IsUsable(body)
            || !ShinGetterSubtitleLayout.IsUsable(viewport)) return false;
        Transform2D canvas = _subtitle.GetGlobalTransformWithCanvas();
        Vector2 scale = new(canvas.X.Length(), canvas.Y.Length());
        if (!canvas.IsFinite() || !scale.IsFinite() || scale.X < 0.001f || scale.Y < 0.001f
            || Mathf.Abs(canvas.Determinant()) < 0.000001f) return false;
        Font font = _nativeText.GetThemeFont("normal_font");
        int fontSize = _nativeText.MaxFontSize;
        string plainText = _nativeText.GetParsedText();
        if (string.IsNullOrWhiteSpace(plainText)) return false;
        if (_compactRoot == null)
        {
            // A compact, axis-aligned caption avoids the animated background's oversized margins.
            // It inherits the original bubble's fade/lifetime, but never reduces its font or root scale.
            _compactRoot = new Node2D { Name = "CompactSubtitle" };
            _compactBackground = new ColorRect
            {
                Color = new Color(0.03f, 0.03f, 0.03f, 0.9f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _compactText = new Label
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.Off,
            };
            _compactText.AddThemeFontOverride("font", font);
            _compactText.AddThemeFontSizeOverride("font_size", fontSize);
            _compactText.AddThemeColorOverride("font_color", _nativeText.GetThemeColor("default_color"));
            _compactText.AddThemeColorOverride("font_outline_color", Colors.Black);
            _compactText.AddThemeConstantOverride("outline_size", 2);
            _subtitle.AddChild(_compactRoot);
            _compactRoot.AddChild(_compactBackground);
            _compactRoot.AddChild(_compactText);
            _subtitle.GetNodeOrNull<CanvasItem>("%Container")?.Hide();
        }
        foreach (Rect2 band in ShinGetterSubtitleLayout.FreeBands(body, viewport, BodyGap))
        {
            if (!ShinGetterSubtitleLayout.IsUsable(band)) continue;
            // Leave the same rounding inset used by the edge placement.
            // On the narrower dragon caption reduce padding, never the glyph size.
            float padding = _dragon == null ? TextPadding : 5f;
            float width = (band.Size.X - (_dragon == null ? 0f : ShinGetterDragonSparkLayout.Inset))
                / scale.X - 2f * padding;
            if (!TryWrapText(plainText, font, fontSize, width, out string wrapped)) continue;
            _compactText!.Text = wrapped;
            Vector2 textSize = _compactText.GetMinimumSize();
            Vector2 localSize = textSize + Vector2.One * (2f * padding);
            Rect2 placed;
            if (_dragon != null)
            {
                if (!_dragon.TryPlace(localSize * scale, body, viewport, BodyGap, out placed)) continue;
            }
            else if (!ShinGetterSubtitleLayout.TryPlace(localSize * scale, body, viewport, BodyGap, out placed)) continue;
            _compactBackground!.Size = localSize;
            _compactText.Position = Vector2.One * padding;
            _compactText.Size = textSize;
            var desired = new Transform2D(new Vector2(scale.X, 0f), new Vector2(0f, scale.Y), placed.Position);
            _compactRoot.Transform = canvas.AffineInverse() * desired;
            if (_dragon != null)
            {
                _drawn = placed;
                _dragon.PointCompact(_compactRoot, _compactBackground.Color, placed, scale);
            }
            return true;
        }
        return false;
    }

    private static bool TryWrapText(string text, Font font, int fontSize, float width, out string wrapped)
    {
        wrapped = string.Empty;
        if (!float.IsFinite(width) || width <= 0f) return false;
        var lines = new List<string>();
        var line = new StringBuilder();
        var elements = StringInfo.GetTextElementEnumerator(text.Replace("\r", string.Empty));
        while (elements.MoveNext())
        {
            string element = elements.GetTextElement();
            if (element == "\n")
            {
                lines.Add(line.ToString());
                line.Clear();
                continue;
            }
            if (font.GetStringSize(element, HorizontalAlignment.Left, -1f, fontSize).X > width) return false;
            if (line.Length > 0 && font.GetStringSize(line.ToString() + element, HorizontalAlignment.Left, -1f, fontSize).X > width)
            {
                lines.Add(line.ToString());
                line.Clear();
            }
            line.Append(element);
        }
        lines.Add(line.ToString());
        wrapped = string.Join("\n", lines);
        return true;
    }

    private Rect2 GetBubbleViewportRect()
    {
        Rect2? result = null;
        foreach (string name in new[] { "%Bubble", "%Shadow", "%Text" })
        {
            var item = _subtitle.GetNodeOrNull<CanvasItem>(name);
            Rect2 local;
            if (item is Sprite2D sprite) local = sprite.GetRect();
            else if (item is Control control) local = new Rect2(Vector2.Zero, control.Size);
            else continue;
            if (!ShinGetterSubtitleLayout.IsUsable(local)) continue;
            Rect2 rect = NShinGetterShiningSparkSequence.TransformRect(local, item.GetGlobalTransformWithCanvas());
            if (!ShinGetterSubtitleLayout.IsUsable(rect)) continue;
            result = result?.Merge(rect) ?? rect;
        }
        return result ?? default;
    }
}
