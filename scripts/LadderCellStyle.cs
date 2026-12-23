// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using Godot;

/// <summary>
/// The one source for how a ladder cell — a campaign level's hex or a
/// calendar day's token — is painted: status colors, the game-mode marker
/// behind the label, and the pointy-top hexagon itself. Shared by
/// <see cref="CampaignPanel"/> and <see cref="CalendarPanel"/> so the two
/// screens read as one visual family. UiPalette-adjacent values tuned for
/// the dark panels (the wireframe's paper-white scheme inverted onto BgElev).
/// </summary>
public static class LadderCellStyle
{
    public static readonly Color WonFill = new Color("2f7d52");
    public static readonly Color CellFill = UiPalette.BgElev;
    public static readonly Color LostOutline = UiPalette.Accent;
    public static readonly Color UntriedOutline = UiPalette.Line;
    public static readonly Color UntriedInk = UiPalette.InkMute;
    /// <summary>Today's ring on the calendar: the brass accent the menus
    /// already use for eyebrows and rules.</summary>
    public static readonly Color TodayRing = UiPalette.Gold;
    /// <summary>A locked (future) calendar day: a bare numeral, no token.</summary>
    public static readonly Color LockedInk = UiPalette.LineHard;

    // Rising Tides marker: a blue water-drop disc drawn BEHIND the label.
    // Mid-blue — light enough to read as water, dark enough that the label
    // (light/accent ink) still reads clearly on top.
    private static readonly Color RisingTidesMarkerColor = new Color("2f6296");
    // Fog Of War marker: the same disc in black so it reads as "the
    // unknown" and stays distinct from the tide blue.
    private static readonly Color FogOfWarMarkerColor = new Color("000000");
    // Viking Raiders marker: deep blood red — reads as battle, distinct from
    // both the tide blue and the fog black, and dark enough that the label
    // still reads on top.
    private static readonly Color VikingRaidersMarkerColor = new Color("8b0000");

    /// <summary>Fill, outline, label ink and outline width for a status.
    /// Underway additionally paints <see cref="WonFill"/> over the lower half
    /// (the caller draws that — "half way to won").</summary>
    public static (Color fill, Color outline, Color ink, float outlineWidth) For(CampaignLevelStatus status) =>
        status switch
        {
            CampaignLevelStatus.Won => (WonFill, WonFill, UiPalette.Ink, 1.5f),
            CampaignLevelStatus.Lost => (CellFill, LostOutline, LostOutline, 1.5f),
            CampaignLevelStatus.Underway => (CellFill, WonFill, UiPalette.Ink, 1.5f),
            _ => (CellFill, UntriedOutline, UntriedInk, 1.5f),
        };

    /// <summary>The mode-marker disc color, or null for Freeform (no marker).</summary>
    public static Color? MarkerColorFor(GameMode mode) => mode switch
    {
        GameMode.RisingTides => RisingTidesMarkerColor,
        GameMode.FogOfWar => FogOfWarMarkerColor,
        GameMode.VikingRaiders => VikingRaidersMarkerColor,
        _ => null,
    };

    /// <summary>Pointy-top hexagon vertices around a center — the same shape
    /// <see cref="CampaignGridMath.InsideHex"/> tests.</summary>
    public static Vector2[] HexPoints(float cx, float cy, float hexW, float hexH) => new[]
    {
        new Vector2(cx, cy - hexH / 2f),
        new Vector2(cx + hexW / 2f, cy - hexH / 4f),
        new Vector2(cx + hexW / 2f, cy + hexH / 4f),
        new Vector2(cx, cy + hexH / 2f),
        new Vector2(cx - hexW / 2f, cy + hexH / 4f),
        new Vector2(cx - hexW / 2f, cy - hexH / 4f),
    };

    /// <summary>Closed outline polyline: the ring of a hexagon.</summary>
    public static Vector2[] Loop(Vector2[] points)
    {
        var loop = new Vector2[points.Length + 1];
        points.CopyTo(loop, 0);
        loop[points.Length] = points[0];
        return loop;
    }

    /// <summary>The hex's lower half (below its centre line) for the Underway
    /// half fill — <see cref="CampaignGridMath.LowerHalf"/> over tuples, back
    /// to the Vector2s DrawColoredPolygon wants.</summary>
    public static Vector2[] LowerHalfOf(Vector2[] points, float midY)
    {
        var tuples = new (float x, float y)[points.Length];
        for (int i = 0; i < points.Length; i++) tuples[i] = (points[i].X, points[i].Y);
        (float x, float y)[] half = CampaignGridMath.LowerHalf(tuples, midY);
        var result = new Vector2[half.Length];
        for (int i = 0; i < half.Length; i++) result[i] = new Vector2(half[i].x, half[i].y);
        return result;
    }
}
