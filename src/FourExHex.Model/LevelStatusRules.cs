// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
/// <summary>
/// The status truth table every ladder shares (<see cref="CampaignProgress"/>
/// per level, <see cref="CalendarProgress"/> per day). A status describes the
/// level's latest attempt: launching puts it Underway (from Untried or Lost),
/// an ending without a human win marks it Lost, a human win marks it Won,
/// which is terminal. Each rule returns the next status, or null when the
/// transition does not apply (the caller then reports "unchanged").
/// </summary>
public static class LevelStatusRules
{
    /// <summary>Launch: Untried | Lost → Underway.</summary>
    public static CampaignLevelStatus? Launched(CampaignLevelStatus current) =>
        current is CampaignLevelStatus.Untried or CampaignLevelStatus.Lost
            ? CampaignLevelStatus.Underway
            : null;

    /// <summary>An ending without a human win, or the human's elimination:
    /// Untried | Underway → Lost.</summary>
    public static CampaignLevelStatus? Lost(CampaignLevelStatus current) =>
        current is CampaignLevelStatus.Untried or CampaignLevelStatus.Underway
            ? CampaignLevelStatus.Lost
            : null;

    /// <summary>A human win: anything but Won → Won (terminal).</summary>
    public static CampaignLevelStatus? Won(CampaignLevelStatus current) =>
        current == CampaignLevelStatus.Won ? null : CampaignLevelStatus.Won;
}
