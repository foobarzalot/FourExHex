// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using Xunit;

namespace FourExHex.Tests;

/// <summary>
/// Tests for <see cref="CalendarGridMath"/>: the calendar screen's pointy-top
/// honeycomb. Rows are weeks and columns weekdays; odd rows shift right by
/// half a column step and rows interlock at the standard 0.75 × height
/// vertical pitch — the campaign ladder's lattice, addressed by (col, row).
/// Drawing and hit-testing share this math.
/// </summary>
public class CalendarGridMathTests
{
    private const float W = 40f;
    private const float H = 48f;
    private const float G = 4f;
    private const float StepX = W + G;              // 44
    private const float PitchY = 0.75f * H + G;     // 40

    [Fact]
    public void CellCenter_OddRowsShiftRightHalfAStep_RowsInterlock()
    {
        Assert.Equal((W / 2f, H / 2f), CalendarGridMath.CellCenter(0, 0, W, H, G));
        Assert.Equal((W / 2f + StepX, H / 2f), CalendarGridMath.CellCenter(1, 0, W, H, G));
        // Row 1 interlocks: half a step right, 0.75 H + gap down.
        Assert.Equal((W / 2f + StepX / 2f, H / 2f + PitchY), CalendarGridMath.CellCenter(0, 1, W, H, G));
        // Row 2 is back on the even lattice.
        Assert.Equal((W / 2f, H / 2f + 2 * PitchY), CalendarGridMath.CellCenter(0, 2, W, H, G));
        Assert.Equal((W / 2f + 3 * StepX + StepX / 2f, H / 2f + 3 * PitchY), CalendarGridMath.CellCenter(3, 3, W, H, G));
    }

    [Fact]
    public void BlockSize_TightAroundTheHoneycomb()
    {
        (float width, float height) = CalendarGridMath.BlockSize(7, 6, W, H, G);

        // Seven columns plus the odd-row half-step overhang.
        Assert.Equal(7 * StepX - G + StepX / 2f, width, 3);
        // Six rows: five pitches plus the last token's full height.
        Assert.Equal(5 * PitchY + H, height, 3);

        // A single row has no overhang.
        (float oneRowWidth, float _) = CalendarGridMath.BlockSize(7, 1, W, H, G);
        Assert.Equal(7 * StepX - G, oneRowWidth, 3);
    }

    [Fact]
    public void HitTest_CenterHits_InterlockBandResolvesToTheRightRow()
    {
        (float cx, float cy) = CalendarGridMath.CellCenter(4, 2, W, H, G);
        Assert.Equal((4, 2), CalendarGridMath.HitTest(cx, cy, 7, 6, W, H, G));

        // Row 3 (odd) is shifted right; its centre lies in the band that
        // rows 2 and 4 also overlap.
        (float ox, float oy) = CalendarGridMath.CellCenter(3, 3, W, H, G);
        Assert.Equal((3, 3), CalendarGridMath.HitTest(ox, oy, 7, 6, W, H, G));
        // Half a step right and one pitch up from row 3's centre is row 2's.
        Assert.Equal((4, 2), CalendarGridMath.HitTest(ox + StepX / 2f, oy - PitchY, 7, 6, W, H, G));

        // The gap between columns 4 and 5 in row 2.
        Assert.Null(CalendarGridMath.HitTest(cx + W / 2f + G / 2f, cy, 7, 6, W, H, G));
        // The hexagon's upper-left notch is filled by the interlocking
        // upper-left neighbour: row 1's token, half a step to the left.
        Assert.Equal((3, 1), CalendarGridMath.HitTest(cx - W / 2f + 0.5f, cy - H / 2f + 0.5f, 7, 6, W, H, G));
        // Outside the block.
        Assert.Null(CalendarGridMath.HitTest(-1f, 0f, 7, 6, W, H, G));
        Assert.Null(CalendarGridMath.HitTest(cx, 5 * PitchY + H + 1f, 7, 6, W, H, G));
    }

    [Fact]
    public void FitScale_FillsAvailable_NeverUpscales()
    {
        Assert.Equal(0.5f, CalendarGridMath.FitScale(214f, 428f), 3);
        Assert.Equal(1f, CalendarGridMath.FitScale(1000f, 428f), 3);
        Assert.Equal(0.1f, CalendarGridMath.FitScale(1f, 428f), 3); // floor
    }

    [Fact]
    public void SectionColumns_TwoInLandscape_OneInPortrait()
    {
        Assert.Equal(2, CalendarGridMath.SectionColumns(landscape: true));
        Assert.Equal(1, CalendarGridMath.SectionColumns(landscape: false));
    }

    [Fact]
    public void ColumnFitScale_OneColumn_MatchesFitScale()
    {
        Assert.Equal(CalendarGridMath.FitScale(214f, 428f),
            CalendarGridMath.ColumnFitScale(214f, 428f, columns: 1, columnGap: 24f), 3);
        Assert.Equal(1f, CalendarGridMath.ColumnFitScale(1000f, 428f, columns: 1, columnGap: 24f), 3);
    }

    [Fact]
    public void ColumnFitScale_TwoColumns_NeverGrowOnAWideViewport()
    {
        // Room for (2000 − 24) / 2 = 988 px per column, but blocks stay at
        // base size like every other screen.
        Assert.Equal(1f, CalendarGridMath.ColumnFitScale(2000f, 400f, columns: 2, columnGap: 24f), 3);
    }

    [Fact]
    public void ColumnFitScale_TwoColumns_ShrinkOnANarrowLandscapePhone()
    {
        // (800 − 24) / 2 = 388 px per column; 388 / 446 ≈ 0.870.
        Assert.Equal(388f / 446f, CalendarGridMath.ColumnFitScale(800f, 446f, columns: 2, columnGap: 24f), 3);
    }

    [Fact]
    public void ColumnFitScale_FlooredAtATenth()
    {
        Assert.Equal(0.1f, CalendarGridMath.ColumnFitScale(10f, 400f, columns: 2, columnGap: 24f), 3);
    }
}
