// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Globalization;
using Godot;

/// <summary>
/// The calendar screen: a <see cref="LadderPanel"/> showing one year per
/// page (‹ year › row under the progress bar, from
/// <see cref="CalendarDay.FirstDay"/>'s year to the current one) whose
/// sections are the twelve months, each a weekday row over a 7-column,
/// Sunday-first honeycomb of day tokens. Today wears a gold ring; future
/// days are bare faint numerals that ignore taps. The header stat and each
/// month's stat count won days against the days unlocked so far. Tapping a
/// day raises <see cref="DayTapped"/>.
/// </summary>
public partial class CalendarPanel : LadderPanel
{
    public event Action<DateOnly>? DayTapped;

    private const float YearRowHeight = 52f;
    private const int MaxRows = 6;

    private int _year;
    private DateOnly _today;
    private Label _yearTitle = null!;
    private Button _prevButton = null!;
    private Button _nextButton = null!;
    private readonly Control[] _monthHeaders = new Control[12];
    private readonly Label[] _monthStats = new Label[12];
    private readonly MonthGrid[] _monthGrids = new MonthGrid[12];

    public CalendarPanel(ScreenOrientation orientation, Vector2 viewport)
        : base(Log.LogCategory.Calendar, "CalendarPanel", Strings.Get(StringKeys.CalendarBackButton), viewport,
            CalendarGridMath.BlockSize(CalendarMonth.Columns, MaxRows, BaseHexW, BaseHexH, BaseHexGap).width,
            CalendarGridMath.SectionColumns(landscape: orientation == ScreenOrientation.Landscape))
    {
        _today = CalendarClock.Today();
        _year = Math.Max(_today.Year, CalendarDay.FirstDay.Year);

        _yearTitle = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _yearTitle.AddThemeFontOverride("font", SerifFont);
        _yearTitle.AddThemeFontSizeOverride("font_size", 32);
        _yearTitle.AddThemeColorOverride("font_color", UiPalette.Ink);
        AddChild(_yearTitle);
        _prevButton = FlatSerifButton("‹", 40);
        _prevButton.Pressed += () => StepYear(-1);
        AddChild(_prevButton);
        _nextButton = FlatSerifButton("›", 40);
        _nextButton.Pressed += () => StepYear(+1);
        AddChild(_nextButton);

        for (int month = 1; month <= 12; month++)
        {
            var grid = new MonthGrid(this, month);
            _monthGrids[month - 1] = grid;
            string title = new DateOnly(2000, month, 1).ToString("MMMM", CultureInfo.InvariantCulture);
            (_monthHeaders[month - 1], _monthStats[month - 1]) = AddSection(title, grid);
        }
        FinishBuild();

        Log.Debug(Log.LogCategory.Calendar,
            $"CalendarPanel: {(orientation == ScreenOrientation.Portrait ? "portrait" : "landscape")}, " +
            $"year {_year}, today {CalendarDay.LabelFor(_today)}");
    }

    protected override float ExtraHeaderHeight => YearRowHeight;

    protected override void OnFitChanged()
    {
        foreach (MonthGrid grid in _monthGrids) grid?.Relayout();
    }

    protected override void ApplyExtraInsets(LogicalSafeInsets s, float top)
    {
        const float titleHalf = 90f;
        SetCenteredX(_yearTitle, -titleHalf, titleHalf, top, YearRowHeight);
        SetCenteredX(_prevButton, -titleHalf - 56f, -titleHalf - 8f, top + 2f, 48f);
        SetCenteredX(_nextButton, titleHalf + 8f, titleHalf + 56f, top + 2f, 48f);
    }

    private static void SetCenteredX(Control c, float offsetLeft, float offsetRight, float top, float height)
    {
        c.AnchorLeft = 0.5f; c.AnchorRight = 0.5f; c.AnchorTop = 0f; c.AnchorBottom = 0f;
        c.OffsetLeft = offsetLeft; c.OffsetRight = offsetRight;
        c.OffsetTop = top; c.OffsetBottom = top + height;
    }

    /// <summary>Re-read the clock and the store and repaint: year title and
    /// paging gates, header stat, month stats, grids; then scroll the current
    /// month to the top when showing this year. A session left open over
    /// midnight unlocks the new day on the next refresh.</summary>
    public override void Refresh()
    {
        _today = CalendarClock.Today();
        _yearTitle.Text = _year.ToString(CultureInfo.InvariantCulture);
        _prevButton.Disabled = _year <= CalendarDay.FirstDay.Year;
        _nextButton.Disabled = _year >= _today.Year;

        CalendarProgress progress = CalendarStore.Progress;
        int unlockedYear = 0;
        for (int month = 1; month <= 12; month++)
        {
            int unlocked = CalendarMonth.UnlockedDays(_year, month, _today);
            unlockedYear += unlocked;
            _monthStats[month - 1].Text = unlocked == 0 ? "" : $"{progress.WonCountIn(_year, month)} / {unlocked} ✓";
            _monthGrids[month - 1].Relayout();
        }
        int won = progress.WonCountInYear(_year);
        SetTotal(won, unlockedYear);
        if (_year == _today.Year) ScrollTo(_monthHeaders[_today.Month - 1]);
        Log.Debug(Log.LogCategory.Calendar,
            $"CalendarPanel: refreshed year={_year} today={CalendarDay.LabelFor(_today)} won={won}/{unlockedYear} " +
            $"prevEnabled={!_prevButton.Disabled} nextEnabled={!_nextButton.Disabled}");
    }

    private void StepYear(int delta)
    {
        _year += delta;
        Log.Info(Log.LogCategory.Calendar, $"[calendar] year -> {_year}");
        Refresh();
    }

    /// <summary>
    /// One month: a weekday row over the day tokens, as one custom-drawn
    /// Control. Drawing and hit-testing share <see cref="CalendarGridMath"/>
    /// + <see cref="CalendarMonth"/>; future days draw as bare numerals and
    /// ignore taps. <see cref="Relayout"/> re-sizes it for the panel's year
    /// (months span 4–6 rows).
    /// </summary>
    private partial class MonthGrid : HexGrid
    {
        private const float WeekdayRowHeight = 26f;

        private readonly CalendarPanel _panel;
        private readonly int _month;

        public MonthGrid(CalendarPanel panel, int month) : base(panel)
        {
            _panel = panel;
            _month = month;
            Relayout();
        }

        private int Rows => CalendarMonth.Rows(_panel._year, _month);

        public void Relayout()
        {
            (float w, float h) = CalendarGridMath.BlockSize(CalendarMonth.Columns, Rows, HexW, HexH, HexGap);
            CustomMinimumSize = new Vector2(w, WeekdayRowHeight + h);
            QueueRedraw();
        }

        public override void _Draw()
        {
            CalendarProgress progress = CalendarStore.Progress;
            Font font = GetThemeDefaultFont();
            int year = _panel._year;
            DateOnly today = _panel._today;
            int rows = Rows;
            int won = 0, lost = 0, underway = 0, untried = 0, future = 0;

            // Weekday labels centred over their zigzag columns: a quarter step
            // right of the even-row token, midway to the odd-row one.
            int weekdayFontSize = Mathf.RoundToInt(13f * Fit);
            for (int col = 0; col < CalendarMonth.Columns; col++)
            {
                (float cx, float _) = CalendarGridMath.CellCenter(col, 0, HexW, HexH, HexGap);
                DrawCenteredText(font, cx + (HexW + HexGap) / 4f, WeekdayRowHeight / 2f,
                    Strings.Get(StringKeys.ForWeekday((DayOfWeek)col)), weekdayFontSize, UiPalette.InkMute);
            }

            for (int cell = 0; cell < rows * CalendarMonth.Columns; cell++)
            {
                if (CalendarMonth.DateAt(year, _month, cell) is not DateOnly date) continue;
                (float cx, float cy) = CalendarGridMath.CellCenter(
                    cell % CalendarMonth.Columns, cell / CalendarMonth.Columns, HexW, HexH, HexGap);
                cy += WeekdayRowHeight;
                string numeral = date.Day.ToString(CultureInfo.InvariantCulture);

                if (date > today)
                {
                    // Locked: no token, no marker, a faint numeral.
                    future++;
                    DrawCenteredText(font, cx, cy, numeral, TokenFontSize, LadderCellStyle.LockedInk);
                    continue;
                }

                CampaignLevelStatus status = progress.StatusOf(date);
                switch (status)
                {
                    case CampaignLevelStatus.Won: won++; break;
                    case CampaignLevelStatus.Lost: lost++; break;
                    case CampaignLevelStatus.Underway: underway++; break;
                    default: untried++; break;
                }
                DrawToken(cx, cy, status, CalendarDay.ModeFor(date), numeral, font);
                if (date == today) DrawRing(cx, cy, LadderCellStyle.TodayRing);
            }
            Log.Debug(Log.LogCategory.Calendar,
                $"[calendar] draw month={year}-{_month:00} won={won} lost={lost} underway={underway} " +
                $"untried={untried} future={future} today={CalendarDay.LabelFor(today)}");
        }

        protected override void OnTap(Vector2 local)
        {
            (int col, int row)? cell = CalendarGridMath.HitTest(
                local.X, local.Y - WeekdayRowHeight, CalendarMonth.Columns, Rows, HexW, HexH, HexGap);
            if (cell == null) return;
            if (CalendarMonth.DateAt(_panel._year, _month, cell.Value.row * CalendarMonth.Columns + cell.Value.col)
                is not DateOnly date)
            {
                return;
            }
            if (date > _panel._today)
            {
                Log.Debug(Log.LogCategory.Calendar, $"[calendar] tap ignored: future {CalendarDay.LabelFor(date)}");
                return;
            }
            Log.Debug(Log.LogCategory.Calendar,
                $"[calendar] tapped {CalendarDay.LabelFor(date)} ({CalendarStore.Progress.StatusOf(date)})");
            _panel.DayTapped?.Invoke(date);
        }
    }
}
