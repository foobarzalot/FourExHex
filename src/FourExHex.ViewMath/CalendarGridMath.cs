// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;

/// <summary>
/// Layout math for the calendar screen's month grid: the campaign ladder's
/// pointy-top honeycomb (<see cref="CampaignGridMath"/>) addressed by
/// (col, row) instead of a flat index. Rows are weeks and columns weekdays;
/// odd rows shift right by half a column step and rows interlock at the
/// standard 0.75 × hex height vertical pitch (plus the gap). Drawing and
/// hit-testing share this math. Float math is fine here: view-side pixel
/// geometry, the reason FourExHex.ViewMath exists.
/// </summary>
public static class CalendarGridMath
{
    /// <summary>Center of the cell at (<paramref name="col"/>, <paramref name="row"/>)
    /// relative to the block's top-left origin. Pass the real column count
    /// via <see cref="CellCenterIn"/> when it is not 7.</summary>
    public static (float x, float y) CellCenter(int col, int row, float hexWidth, float hexHeight, float gap) =>
        CellCenterIn(col, row, 7, hexWidth, hexHeight, gap);

    private static (float x, float y) CellCenterIn(int col, int row, int columns, float hexWidth, float hexHeight, float gap) =>
        CampaignGridMath.CellCenter(row * columns + col, columns, hexWidth, hexHeight, gap);

    /// <summary>Tight pixel size of a <paramref name="columns"/> × <paramref name="rows"/>
    /// block, including the odd-row half-step overhang when there is more
    /// than one row.</summary>
    public static (float width, float height) BlockSize(int columns, int rows, float hexWidth, float hexHeight, float gap) =>
        CampaignGridMath.BlockSize(columns * rows, columns, hexWidth, hexHeight, gap);

    /// <summary>Which cell contains the point (exact point-in-hexagon, so the
    /// interlocking bands resolve to the right row), or null in a gap, a
    /// notch, or outside the block.</summary>
    public static (int col, int row)? HitTest(
        float px, float py, int columns, int rows, float hexWidth, float hexHeight, float gap)
    {
        int? index = CampaignGridMath.HitTest(px, py, columns * rows, columns, hexWidth, hexHeight, gap);
        return index is int i ? (i % columns, i / columns) : null;
    }

    /// <summary>Scale that fits a block of <paramref name="natural"/> pixels
    /// (see <see cref="BlockSize"/>) into <paramref name="available"/> pixels:
    /// shrink-only (never above 1), floored at 0.1 so a degenerate viewport
    /// still draws something.</summary>
    public static float FitScale(float available, float natural) =>
        Math.Clamp(available / natural, 0.1f, 1f);

    /// <summary>How many month sections sit side by side: two in landscape
    /// (Jan–Feb, Mar–Apr, …), one in portrait.</summary>
    public static int SectionColumns(bool landscape) => landscape ? 2 : 1;

    /// <summary>Scale that fits one block of <paramref name="natural"/> pixels
    /// into each of <paramref name="columns"/> equal columns sharing
    /// <paramref name="available"/> pixels with <paramref name="columnGap"/>
    /// between them. Shrink-only like every other screen's sizing (blocks
    /// never grow past base size; one column is exactly
    /// <see cref="FitScale"/>), floored at 0.1.</summary>
    public static float ColumnFitScale(float available, float natural, int columns, float columnGap)
    {
        float perColumn = (available - columnGap * (columns - 1)) / columns;
        return FitScale(perColumn, natural);
    }
}
