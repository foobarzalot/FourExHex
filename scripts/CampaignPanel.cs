// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using Godot;

/// <summary>
/// The campaign screen: a <see cref="LadderPanel"/> whose sections are the
/// four difficulty tiers, each a 64-cell honeycomb of hexagon levels.
/// Orientation decides the honeycomb width (8 columns portrait, 16 landscape
/// — at 16 each row is one 0x10 block, self-indexing). Tapping a hex raises
/// <see cref="LevelTapped"/>.
/// </summary>
public partial class CampaignPanel : LadderPanel
{
    public event Action<int>? LevelTapped;

    private readonly int _columns;
    private readonly Label[] _tierStats = new Label[CampaignProgress.TierCount];
    private readonly TierGrid[] _tierGrids = new TierGrid[CampaignProgress.TierCount];

    public CampaignPanel(ScreenOrientation orientation, Vector2 viewport)
        // Hex size from the PORTRAIT constraint (8 columns in the narrow
        // dimension) regardless of orientation: a landscape row is 16 wide in
        // the wider dimension (≈2× the narrow one), so an 8-column-fit hex
        // always fits the 16 columns there too, and nothing clips.
        : base(Log.LogCategory.Campaign, "CampaignPanel", Strings.Get(StringKeys.CampaignBackButton), viewport,
            CampaignGridMath.BlockSize(CampaignProgress.TierSize, 8, BaseHexW, BaseHexH, BaseHexGap).width)
    {
        bool portrait = orientation == ScreenOrientation.Portrait;
        _columns = portrait ? 8 : 16;

        for (int tier = 0; tier < CampaignProgress.TierCount; tier++)
        {
            int first = tier * CampaignProgress.TierSize;
            int last = first + CampaignProgress.TierSize - 1;
            string title = $"{CampaignProgress.DifficultyForLevel(first)} · " +
                $"{CampaignProgress.LabelFor(first)} – {CampaignProgress.LabelFor(last)}";
            var grid = new TierGrid(this, tier, _columns);
            _tierGrids[tier] = grid;
            _tierStats[tier] = AddSection(title, grid).Stat;
        }
        FinishBuild();

        Log.Debug(Log.LogCategory.Campaign,
            $"CampaignPanel: {(portrait ? "portrait" : "landscape")}, {_columns} columns");
        LogModeMarkerCounts();
    }

    /// <summary>One-shot ladder census of the game-mode markers the grid will
    /// draw, so a headless log check can verify the complication rotation
    /// (quota per mode) without seeing pixels.</summary>
    private static void LogModeMarkerCounts()
    {
        int tides = 0, fog = 0, vikings = 0;
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            switch (CampaignProgress.ModeForLevel(level))
            {
                case GameMode.RisingTides: tides++; break;
                case GameMode.FogOfWar: fog++; break;
                case GameMode.VikingRaiders: vikings++; break;
            }
        }
        Log.Debug(Log.LogCategory.Campaign,
            $"CampaignPanel: mode markers tides={tides} fog={fog} vikings={vikings}");
    }

    protected override void OnFitChanged()
    {
        foreach (TierGrid grid in _tierGrids) grid?.Relayout();
    }

    public override void Refresh()
    {
        CampaignProgress progress = CampaignStore.Progress;
        int won = progress.WonCount;
        SetTotal(won, CampaignProgress.LevelCount);
        for (int tier = 0; tier < CampaignProgress.TierCount; tier++)
        {
            _tierStats[tier].Text = $"{progress.TierWonCount(tier)} / {CampaignProgress.TierSize} ✓";
            _tierGrids[tier].QueueRedraw();
        }
        Log.Debug(Log.LogCategory.Campaign,
            $"CampaignPanel: refreshed — {won}/{CampaignProgress.LevelCount} won, next up " +
            $"{(progress.NextUp is int n ? CampaignProgress.LabelFor(n) : "none")}");
    }

    /// <summary>One tier's 64-hex honeycomb. Drawing and hit-testing share
    /// <see cref="CampaignGridMath"/>, so taps resolve by true hex shape (the
    /// interlocked rows overlap vertically).</summary>
    private partial class TierGrid : HexGrid
    {
        private readonly CampaignPanel _panel;
        private readonly int _tier;
        private readonly int _columns;

        public TierGrid(CampaignPanel panel, int tier, int columns) : base(panel)
        {
            _panel = panel;
            _tier = tier;
            _columns = columns;
            Relayout();
        }

        /// <summary>Size the block for the panel's current hex size.</summary>
        public void Relayout()
        {
            (float w, float h) = CampaignGridMath.BlockSize(CampaignProgress.TierSize, _columns, HexW, HexH, HexGap);
            CustomMinimumSize = new Vector2(w, h);
            QueueRedraw();
        }

        public override void _Draw()
        {
            CampaignProgress progress = CampaignStore.Progress;
            Font font = GetThemeDefaultFont();
            int wonCount = 0, lostCount = 0, underwayCount = 0, untriedCount = 0;

            for (int i = 0; i < CampaignProgress.TierSize; i++)
            {
                int level = _tier * CampaignProgress.TierSize + i;
                (float cx, float cy) = CampaignGridMath.CellCenter(i, _columns, HexW, HexH, HexGap);
                CampaignLevelStatus status = progress.StatusOf(level);
                switch (status)
                {
                    case CampaignLevelStatus.Won: wonCount++; break;
                    case CampaignLevelStatus.Lost: lostCount++; break;
                    case CampaignLevelStatus.Underway: underwayCount++; break;
                    default: untriedCount++; break;
                }
                DrawToken(cx, cy, status, CampaignProgress.ModeForLevel(level), CampaignProgress.LabelFor(level), font);
            }
            Log.Debug(Log.LogCategory.Campaign,
                $"[campaign] tier {_tier} draw won={wonCount} lost={lostCount} " +
                $"underway={underwayCount} untried={untriedCount}");
        }

        protected override void OnTap(Vector2 local)
        {
            int? cell = CampaignGridMath.HitTest(
                local.X, local.Y, CampaignProgress.TierSize, _columns, HexW, HexH, HexGap);
            if (cell == null) return;
            int level = _tier * CampaignProgress.TierSize + cell.Value;
            Log.Debug(Log.LogCategory.Campaign,
                $"CampaignPanel: tapped level {CampaignProgress.LabelFor(level)} " +
                $"({CampaignStore.Progress.StatusOf(level)})");
            _panel.LevelTapped?.Invoke(level);
        }
    }
}
