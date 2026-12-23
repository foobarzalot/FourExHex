// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using Godot;

/// <summary>
/// The shared shell of the two ladder screens (<see cref="CampaignPanel"/>,
/// <see cref="CalendarPanel"/>): a viewport-filling panel with a fixed header
/// (serif back button, «won / total» stat, thin progress bar) over a
/// vertically scrolling grid of sections (one or more per row), each a
/// header bar (name left, stat right) above a custom-drawn honeycomb of hex
/// tokens. Subclasses add their sections with <see cref="AddSection"/>, size
/// the tokens through the natural block width they pass to the constructor
/// (shrink-only, refit on every resize), and draw/hit-test cells through a
/// <see cref="HexGrid"/>. Orientation flips rebuild the panel (<see cref="MainMenuScene"/>); all state lives in the
/// stores, so a rebuild loses nothing.
///
/// Status visual language (<see cref="LadderCellStyle"/>): won = solid green
/// fill; underway = green outline + lower-half fill; lost = accent outline +
/// accent number; untried = muted outline + muted number; a game-mode marker
/// disc sits behind the number.
/// </summary>
public abstract partial class LadderPanel : Panel
{
    public event Action? BackPressed;

    protected static readonly Font SerifFont =
        GD.Load<FontFile>("res://fonts/DMSerifDisplay-Regular.ttf");

    // Base hex cell geometry. 56px wide comfortably clears the 44px minimum
    // touch target; height is the regular pointy-top ratio (w / sin60).
    // Scaled per instance (HexW/HexH/HexGap) so a block fits the viewport's
    // narrow side without clipping, and never upscaled.
    protected const float BaseHexW = 56f;
    protected const float BaseHexH = 64f;
    protected const float BaseHexGap = 4f;

    // Horizontal inset and header band height (px, unscaled).
    protected const float Pad = 28f;
    private const float HeaderHeight = 100f;
    private const float ScrollbarAllowance = 18f;
    // Horizontal gap between side-by-side sections (multi-column layout).
    private const float ColumnGap = 24f;

    protected float HexW { get; private set; }
    protected float HexH { get; private set; }
    protected float HexGap { get; private set; }
    protected float Fit { get; private set; }

    private readonly Log.LogCategory _category;
    private readonly string _tag;
    private Button _backButton = null!;
    private Label _totalStat = null!;
    private Panel _progressTrack = null!;
    private ColorRect _progressFill = null!;
    private ScrollContainer _scroll = null!;
    private GridContainer _sections = null!;
    private Vector2 _viewport;
    private LogicalSafeInsets _insets;
    private readonly float _naturalBlockWidth;
    private readonly int _sectionColumns;

    /// <param name="naturalBlockWidth">Width of the widest block at base hex
    /// size. With one section column the fit scale shrinks it into the
    /// viewport's narrow side (shrink-only, so tokens are identical portrait
    /// vs landscape).</param>
    /// <param name="sectionColumns">Sections laid side by side in row-major
    /// order. Above one, blocks shrink (never grow) to fit their share of
    /// the safe-area width, recomputed whenever the insets change.</param>
    protected LadderPanel(Log.LogCategory category, string tag, string backText, Vector2 viewport,
        float naturalBlockWidth, int sectionColumns = 1)
    {
        _category = category;
        _tag = tag;
        _viewport = viewport;
        _naturalBlockWidth = naturalBlockWidth;
        _sectionColumns = sectionColumns;
        _insets = SafeArea.Current;
        SetFit(ComputeFit());

        // Fill the whole viewport: a scrolling surface, not a fixed dialog,
        // so deliberately NOT in MainMenuScene's ScaleToFit set.
        AnchorLeft = 0f; AnchorTop = 0f; AnchorRight = 1f; AnchorBottom = 1f;

        BuildHeader(backText);
        BuildScroll();
    }

    /// <summary>Last step of a subclass constructor, after its own header
    /// extras exist: place everything inside the safe area and keep it there
    /// across rotations (the autoload recomputes insets on resize, sometimes
    /// after this panel is rebuilt).</summary>
    protected void FinishBuild()
    {
        ApplyInsets(SafeArea.Current);
        SafeArea.Changed += ApplyInsets;
        Log.Debug(_category,
            $"{_tag}: built (columns {_sectionColumns}, fit {Fit:0.00}, hex {HexW:0}×{HexH:0}, viewport-filling)");
    }

    /// <summary>The fit is a pure function of the current viewport and safe
    /// insets — never of build-time history — so any path to a given window
    /// size draws the same.</summary>
    private float ComputeFit()
    {
        LogicalSafeInsets s = _insets;
        if (_sectionColumns <= 1)
        {
            float narrowSide = Mathf.Min(_viewport.X, _viewport.Y);
            return CalendarGridMath.ColumnFitScale(
                narrowSide - Pad * 2f - ScrollbarAllowance, _naturalBlockWidth, 1, ColumnGap);
        }
        float width = _viewport.X - Pad * 2f - ScrollbarAllowance - s.Left - s.Right;
        return CalendarGridMath.ColumnFitScale(width, _naturalBlockWidth, _sectionColumns, ColumnGap);
    }

    private void SetFit(float fit)
    {
        Fit = fit;
        HexW = BaseHexW * fit;
        HexH = BaseHexH * fit;
        HexGap = BaseHexGap * fit;
    }

    /// <summary>The hex size changed after build (viewport resize or late
    /// safe-area insets): re-size and redraw the blocks.</summary>
    protected virtual void OnFitChanged() { }

    /// <summary>Recompute the fit for the current viewport + insets and, if
    /// it moved, relayout the blocks.</summary>
    private void Refit(string reason)
    {
        float fit = ComputeFit();
        if (Mathf.IsEqualApprox(fit, Fit)) return;
        SetFit(fit);
        Log.Debug(_category,
            $"{_tag}: refit ({reason}, viewport {_viewport.X:0}×{_viewport.Y:0}, fit {Fit:0.00}, hex {HexW:0}×{HexH:0})");
        OnFitChanged();
    }

    public override void _Notification(int what)
    {
        // Anchored full-rect, so our own resize IS the viewport resize —
        // including resizes that don't flip orientation (no rebuild then).
        if (what == NotificationResized && IsInsideTree())
        {
            _viewport = GetViewportRect().Size;
            Refit("resize");
        }
    }

    public override void _ExitTree()
    {
        // Unsubscribe so a rotation after this panel is freed doesn't call
        // ApplyInsets on a disposed node.
        SafeArea.Changed -= ApplyInsets;
    }

    /// <summary>Re-read the store and repaint everything. Called on every
    /// open and after any status change.</summary>
    public abstract void Refresh();

    /// <summary>Height of any header controls a subclass adds below the
    /// progress bar; the scroll surface starts under them.</summary>
    protected virtual float ExtraHeaderHeight => 0f;

    /// <summary>Position subclass header extras; <paramref name="top"/> is the
    /// y just below the progress bar, already inset for the safe area.</summary>
    protected virtual void ApplyExtraInsets(LogicalSafeInsets s, float top) { }

    private void ApplyInsets(LogicalSafeInsets s)
    {
        // Back button and total stat share one 48px-tall band (both
        // vertically centered) so they line up; the progress bar sits well
        // below it with clearance so neither label touches it.
        _backButton.OffsetLeft = Pad - 8f + s.Left;
        _backButton.OffsetRight = Pad - 8f + 280f + s.Left;
        _backButton.OffsetTop = 18f + s.Top;
        _backButton.OffsetBottom = 18f + 48f + s.Top;

        // Nudged 6px below the back button's band so it lines up with the
        // serif back label (whose optical center sits a touch lower).
        _totalStat.OffsetLeft = -Pad - 260f - s.Right;
        _totalStat.OffsetRight = -Pad - s.Right;
        _totalStat.OffsetTop = 24f + s.Top;
        _totalStat.OffsetBottom = 24f + 48f + s.Top;

        _progressTrack.OffsetLeft = Pad + s.Left;
        _progressTrack.OffsetRight = -Pad - s.Right;
        _progressTrack.OffsetTop = 82f + s.Top;
        _progressTrack.OffsetBottom = 92f + s.Top;

        ApplyExtraInsets(s, HeaderHeight + s.Top);

        _insets = s;
        Refit("insets");

        _scroll.OffsetLeft = Pad + s.Left;
        _scroll.OffsetRight = -Pad - s.Right;
        _scroll.OffsetTop = HeaderHeight + ExtraHeaderHeight + s.Top;
        _scroll.OffsetBottom = -Pad - s.Bottom;

        Log.Debug(_category,
            $"{_tag}: applied safe-area insets (t={s.Top:0} b={s.Bottom:0} l={s.Left:0} r={s.Right:0})");
    }

    // Offsets that depend on the safe area are set by ApplyInsets; build
    // only the anchors and static properties here.
    private void BuildHeader(string backText)
    {
        _backButton = new Button { Text = backText, Flat = true };
        _backButton.AddThemeFontOverride("font", SerifFont);
        // Font size 28 keeps the serif clear of the progress bar and
        // optically aligned with the 22px stat.
        _backButton.AddThemeFontSizeOverride("font_size", 28);
        _backButton.AnchorLeft = 0f; _backButton.AnchorTop = 0f;
        _backButton.AnchorRight = 0f; _backButton.AnchorBottom = 0f;
        _backButton.Alignment = HorizontalAlignment.Left;
        _backButton.Pressed += () => BackPressed?.Invoke();
        AudioBus.AttachClick(_backButton);
        AddChild(_backButton);

        // Top-right, pinned to the right edge so it tracks viewport width.
        _totalStat = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            AnchorLeft = 1f, AnchorRight = 1f, AnchorTop = 0f, AnchorBottom = 0f,
        };
        _totalStat.AddThemeColorOverride("font_color", UiPalette.InkSoft);
        _totalStat.AddThemeFontSizeOverride("font_size", 22);
        AddChild(_totalStat);

        // Thin full-width progress bar: bordered track spanning the inset
        // width, with a fill whose right anchor = won/total (SetTotal), so it
        // scales with viewport width for free.
        _progressTrack = new Panel
        {
            AnchorLeft = 0f, AnchorRight = 1f, AnchorTop = 0f, AnchorBottom = 0f,
        };
        var trackStyle = new StyleBoxFlat
        {
            BgColor = UiPalette.BgElev,
            BorderColor = UiPalette.Line,
            CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5,
            CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
        };
        trackStyle.SetBorderWidthAll(1);
        _progressTrack.AddThemeStyleboxOverride("panel", trackStyle);
        AddChild(_progressTrack);

        _progressFill = new ColorRect
        {
            Color = LadderCellStyle.WonFill,
            AnchorLeft = 0f, AnchorRight = 0f, AnchorTop = 0f, AnchorBottom = 1f,
            OffsetLeft = 1f, OffsetTop = 1f, OffsetBottom = -1f, OffsetRight = 0f,
        };
        _progressTrack.AddChild(_progressFill);
    }

    private void BuildScroll()
    {
        // Fills the viewport below the header and scrolls vertically. The
        // blocks render at full hex size, so the sections overflow and the
        // ScrollContainer pans (touch-drag on device).
        _scroll = new ScrollContainer
        {
            AnchorLeft = 0f, AnchorRight = 1f, AnchorTop = 0f, AnchorBottom = 1f,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        AddChild(_scroll);

        _sections = new GridContainer
        {
            Columns = _sectionColumns,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            // Ignore so a touch-drag starting in the gaps reaches the
            // ScrollContainer instead of being swallowed.
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _sections.AddThemeConstantOverride("h_separation", Mathf.RoundToInt(ColumnGap));
        _sections.AddThemeConstantOverride("v_separation", 10);
        _scroll.AddChild(_sections);
    }

    /// <summary>Header stat and progress fill: «won / total won».</summary>
    protected void SetTotal(int won, int total)
    {
        _totalStat.Text = $"{won} / {total} won";
        _progressFill.AnchorRight = total == 0 ? 0f : (float)won / total;
    }

    /// <summary>Append one section — a header bar (<paramref name="title"/>
    /// left, a stat label right) and its grid — as the next cell of the
    /// scrolling section grid (row-major; a row is as tall as its tallest
    /// section, each top-aligned).
    /// Returns the bar (for scroll targeting) and the stat label.</summary>
    protected (Control Header, Label Stat) AddSection(string title, Control grid)
    {
        var bar = new Panel
        {
            CustomMinimumSize = new Vector2(0f, 44f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            // Ignore so a touch-drag starting on a header scrolls the list (a
            // Panel defaults to Stop and would eat the gesture).
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var style = new StyleBoxFlat
        {
            BgColor = UiPalette.BgRow,
            BorderColor = UiPalette.Line,
            CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
        };
        style.SetBorderWidthAll(1);
        bar.AddThemeStyleboxOverride("panel", style);

        // Anchor top+bottom to the bar with pure offsets (no Position/Size:
        // those would bake offsets against the bar's unresolved 0-height at
        // build time and the text would sit off-center once the bar lays out).
        var name = new Label
        {
            Text = title,
            VerticalAlignment = VerticalAlignment.Center,
            AnchorTop = 0f, AnchorBottom = 1f,
            OffsetLeft = 14f, OffsetRight = 314f,
            OffsetTop = 0f, OffsetBottom = 0f,
        };
        name.AddThemeColorOverride("font_color", UiPalette.InkSoft);
        name.AddThemeFontSizeOverride("font_size", 20);
        bar.AddChild(name);

        var stat = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            AnchorLeft = 1f, AnchorRight = 1f, AnchorTop = 0f, AnchorBottom = 1f,
            OffsetLeft = -174f, OffsetRight = -14f,
        };
        stat.AddThemeColorOverride("font_color", UiPalette.Ink);
        stat.AddThemeFontSizeOverride("font_size", 20);
        bar.AddChild(stat);

        var section = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        section.AddThemeConstantOverride("separation", 10);
        section.AddChild(bar);
        section.AddChild(grid);
        _sections.AddChild(section);
        return (bar, stat);
    }

    /// <summary>Scroll so <paramref name="sectionHeader"/> sits at the top of
    /// the surface. Deferred: the column's layout resolves at end of frame.</summary>
    protected void ScrollTo(Control sectionHeader)
    {
        Callable.From(() =>
        {
            if (!IsInsideTree()) return;
            // Relative to the section grid: the header sits inside its
            // section box, so its own Position is box-local.
            _scroll.ScrollVertical = Mathf.RoundToInt(sectionHeader.GlobalPosition.Y - _sections.GlobalPosition.Y);
            Log.Debug(_category, $"{_tag}: scrolled to y={_scroll.ScrollVertical}");
        }).CallDeferred();
    }

    protected static Button FlatSerifButton(string text, int fontSize)
    {
        var button = new Button { Text = text, Flat = true, Alignment = HorizontalAlignment.Center };
        button.AddThemeFontOverride("font", SerifFont);
        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.AddThemeColorOverride("font_color", UiPalette.InkSoft);
        button.AddThemeColorOverride("font_disabled_color", UiPalette.LineHard);
        AudioBus.AttachClick(button);
        return button;
    }

    /// <summary>
    /// One section's honeycomb as a single custom-drawn Control — far
    /// lighter than a Button per cell. Owns the tap-vs-scroll gesture logic
    /// and the token drawing; subclasses lay cells out and resolve taps.
    /// </summary>
    protected abstract partial class HexGrid : Control
    {
        // A press that travels is a scroll drag, not a cell tap — lets
        // touch-drag scroll even when it starts on a hex.
        private readonly TapSlopDetector _tap = new();
        private Vector2 _pressLocal;

        protected readonly LadderPanel Ladder;
        protected float HexW => Ladder.HexW;
        protected float HexH => Ladder.HexH;
        protected float HexGap => Ladder.HexGap;
        protected float Fit => Ladder.Fit;
        protected int TokenFontSize => Mathf.RoundToInt(18f * Fit);

        protected HexGrid(LadderPanel ladder)
        {
            Ladder = ladder;
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            // Pass (not Stop): the parent ScrollContainer must still see the
            // touch so a drag that starts on a hex scrolls. We never
            // AcceptEvent, and only treat a near-stationary press as a tap.
            MouseFilter = MouseFilterEnum.Pass;
        }

        /// <summary>A near-stationary press+release at this local point.</summary>
        protected abstract void OnTap(Vector2 local);

        /// <summary>One status-styled token: fill, Underway half fill,
        /// outline, mode marker, centred label.</summary>
        protected void DrawToken(float cx, float cy, CampaignLevelStatus status, GameMode mode, string label, Font font)
        {
            (Color fill, Color outline, Color ink, float outlineWidth) = LadderCellStyle.For(status);
            Vector2[] points = LadderCellStyle.HexPoints(cx, cy, HexW, HexH);
            DrawColoredPolygon(points, fill);
            if (status == CampaignLevelStatus.Underway)
            {
                // Lower half filled green — "half way to won".
                DrawColoredPolygon(LadderCellStyle.LowerHalfOf(points, cy), LadderCellStyle.WonFill);
            }
            DrawPolyline(LadderCellStyle.Loop(points), outline, outlineWidth, antialiased: true);

            // Game-mode marker: a filled circle BEHIND the label so the mode
            // is spottable on the grid while the digits still read on top.
            Color? marker = LadderCellStyle.MarkerColorFor(mode);
            if (marker.HasValue)
            {
                DrawCircle(new Vector2(cx, cy), HexW * 0.30f, marker.Value);
            }
            DrawCenteredText(font, cx, cy, label, TokenFontSize, ink);
        }

        /// <summary>A ring just outside a token's outline (the calendar's
        /// «today» mark).</summary>
        protected void DrawRing(float cx, float cy, Color color)
        {
            Vector2[] ring = LadderCellStyle.HexPoints(cx, cy, HexW + 7f, HexH + 8f);
            DrawPolyline(LadderCellStyle.Loop(ring), color, 2.5f, antialiased: true);
        }

        /// <summary>Text centred on (<paramref name="cx"/>, <paramref name="cy"/>)
        /// within one token width.</summary>
        protected void DrawCenteredText(Font font, float cx, float cy, string text, int fontSize, Color ink)
        {
            float baseline = cy - font.GetHeight(fontSize) / 2f + font.GetAscent(fontSize);
            DrawString(font, new Vector2(cx - HexW / 2f, baseline), text,
                HorizontalAlignment.Center, HexW, fontSize, ink);
        }

        public override void _GuiInput(InputEvent @event)
        {
            // Tap = press + release whose GLOBAL position barely moved. We
            // compare global (not local) positions because a scroll drags
            // the content under the finger, so the local point stays put
            // even as the screen point travels — a local test would read a
            // scroll as a tap. We never AcceptEvent, so a drag still reaches
            // the ScrollContainer.
            if (@event is not InputEventMouseButton mb || mb.ButtonIndex != MouseButton.Left) return;
            if (mb.Pressed)
            {
                _pressLocal = mb.Position;
                _tap.Press(mb.GlobalPosition.X, mb.GlobalPosition.Y);
                return;
            }
            if (!_tap.Release(mb.GlobalPosition.X, mb.GlobalPosition.Y)) return; // scroll, not tap
            OnTap(_pressLocal);
        }
    }
}
