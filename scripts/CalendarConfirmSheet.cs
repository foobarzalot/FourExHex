// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

/// <summary>
/// The calendar day's "play this board?" sheet — the campaign's
/// <see cref="CampaignConfirmSheet"/> keyed by date: the day as a serif
/// title, "Today · Soldier · status" (or "Soldier · status"), the day's mode
/// blurb, who you play as, the board preview (the stored position when
/// Continue would resume it, else the starting board), and the actions the
/// stored attempt allows (<see cref="CampaignSheetActions"/>). Pages by day
/// via <see cref="CalendarSheetPaging"/>, never forward past today. Pages are
/// indexed by <see cref="DateOnly.DayNumber"/> so the shared
/// <see cref="MapInfoSheet.Paging"/> machinery can step them.
/// </summary>
public static class CalendarConfirmSheet
{
    public readonly record struct DayInput(
        IReadOnlyList<MapInfoSheet.SheetAction> Actions, CampaignAttemptKind Kind);

    public static MapInfoSheet Create(
        DateOnly date, DateOnly today, Func<DateOnly, DayInput> inputFor,
        Func<bool> canPage, Action<DateOnly, DateOnly, string> stepped)
    {
        return new MapInfoSheet(
            BuildPage(date, today, inputFor(date)),
            new MapInfoSheet.Paging(date.DayNumber,
                PageAt: index =>
                {
                    DateOnly target = DateOnly.FromDayNumber(index);
                    return BuildPage(target, today, inputFor(target));
                },
                Neighbor: (index, forward) =>
                    CalendarSheetPaging.Neighbor(DateOnly.FromDayNumber(index), today, forward)?.DayNumber,
                CanPage: canPage,
                Stepped: (from, to, via) =>
                    stepped(DateOnly.FromDayNumber(from), DateOnly.FromDayNumber(to), via)));
    }

    /// <summary>"Friday, October 16" — the year only when it isn't this year.</summary>
    public static string LongDate(DateOnly date, DateOnly today) =>
        date.ToString(date.Year == today.Year ? "dddd, MMMM d" : "dddd, MMMM d, yyyy",
            CultureInfo.InvariantCulture);

    private static MapInfoSheet.SheetPage BuildPage(DateOnly date, DateOnly today, DayInput input)
    {
        int seed = CalendarDay.SeedFor(date);
        string title = Strings.Get(StringKeys.CalendarDayTitle, ("date", LongDate(date, today)));
        string statusText = CalendarStore.Progress.StatusOf(date) switch
        {
            CampaignLevelStatus.Won => Strings.Get(StringKeys.CampaignStatusWon),
            CampaignLevelStatus.Lost => Strings.Get(StringKeys.CampaignStatusLost),
            CampaignLevelStatus.Underway => Strings.Get(StringKeys.CampaignStatusUnderway),
            _ => Strings.Get(StringKeys.CampaignStatusUnattempted),
        };
        string status = Strings.Get(
            date == today ? StringKeys.CalendarStatusToday : StringKeys.CalendarStatus,
            ("difficulty", Strings.Get(StringKeys.ForDifficulty(CalendarDay.HumanDifficulty))),
            ("status", statusText));
        GameMode mode = CalendarDay.ModeFor(date);
        string gameMode = Strings.Get(mode switch
        {
            GameMode.RisingTides => StringKeys.CampaignBlurbRisingTides,
            GameMode.FogOfWar => StringKeys.CampaignBlurbFogOfWar,
            GameMode.VikingRaiders => StringKeys.CampaignBlurbVikingRaiders,
            _ => StringKeys.CampaignBlurbFreeform,
        });
        int humanSlot = CalendarDay.HumanColorSlotFor(date);
        (string colorName, string colorHex) = GameSettings.PlayerConfig[humanSlot];
        var humans = new List<MapInfoSheet.HumanIdentity> { new(colorName, new Color(colorHex)) };
        Action<MapThumbnailView> requestThumbnail =
            CampaignSheetActions.PreviewsAttempt(input.Kind)
                ? thumb => thumb.RequestCalendarAttempt(date)
                : thumb => thumb.RequestRandom(seed, CalendarDay.MapGenOptionsFor(date),
                    Player.BuildCalendarRoster(date), mode);
        return new MapInfoSheet.SheetPage(title, status, humans, requestThumbnail,
            input.Actions, gameMode, GameModeEmphasis: mode != GameMode.Freeform);
    }
}
