// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// The in-game half of a "ladder" game — a campaign level or a calendar day
/// — so <see cref="Main"/> has one code path for both: who plays, which
/// terrain and mode, what the HUD calls the game, where attempts and results
/// are recorded, and which achievement seam (if any) a win feeds. A freeform
/// / starting-map / diagnostic game has no session (null). Built from
/// <see cref="GameSettings"/> at a fresh launch or from the pointer a save
/// carries on resume (<see cref="FromSettings"/>, which <c>Main</c> calls
/// after copying the save's pointer into the settings).
/// </summary>
public abstract class LadderSession
{
    public abstract Log.LogCategory LogCategory { get; }
    /// <summary>Short noun for log lines: "campaign" / "calendar".</summary>
    public abstract string Kind { get; }
    /// <summary>Log / debug label: the level's hex label or the day's ISO date.</summary>
    public abstract string Label { get; }
    /// <summary>The campaign level handed to the controller as the
    /// achievement gate and credit key; null for a calendar day, which
    /// awards nothing.</summary>
    public abstract int? CampaignLevelForAwards { get; }
    /// <summary>Pointers written into every save of this game.</summary>
    public abstract int? CampaignLevelForSave { get; }
    public abstract DateOnly? CalendarDateForSave { get; }
    public abstract List<Player> BuildRoster();
    public abstract MapGenOptions MapGenOptions { get; }
    public abstract GameMode Mode { get; }
    /// <summary>The bottom-left HUD label.</summary>
    public abstract string HudMapLabel { get; }

    /// <summary>Swap the victory overlay for the ladder variant (eyebrow, won
    /// line, running total, "Back to …") and route its back button to the
    /// menu, opening the ladder's own screen on arrival.</summary>
    public abstract void ConfigureHud(HudView hud, Action returnToMenu);

    public abstract void RecordAttempt(
        GameState state, int masterSeed, IReadOnlyList<Player> players, int maxTurnNumber,
        IReadOnlyDictionary<PlayerId, int>? claimVictoryPromptedHighestThreshold,
        Replay? replay, int? winnerIndex);

    /// <summary>Record a human win. True iff newly won.</summary>
    public abstract bool MarkWon();
    public abstract void MarkLost();

    /// <summary>Hook for a newly won level — the campaign raises its
    /// achievement facts here; the calendar awards nothing.</summary>
    public virtual void OnNewlyWon(GameController controller)
    {
    }

    /// <summary>The ladder the settings currently point at, or null. The two
    /// pointers are mutually exclusive; the campaign wins if both are set.</summary>
    public static LadderSession? FromSettings()
    {
        if (GameSettings.CampaignLevel is int level) return new CampaignSession(level);
        if (GameSettings.CalendarDate is DateOnly date) return new CalendarSession(date);
        return null;
    }
}

/// <summary>A campaign level (see <see cref="CampaignStore"/>).</summary>
public sealed class CampaignSession : LadderSession
{
    private readonly int _level;

    public CampaignSession(int level)
    {
        _level = level;
    }

    public override Log.LogCategory LogCategory => Log.LogCategory.Campaign;
    public override string Kind => "campaign";
    public override string Label => "level " + CampaignProgress.LabelFor(_level);
    public override int? CampaignLevelForAwards => _level;
    public override int? CampaignLevelForSave => _level;
    public override DateOnly? CalendarDateForSave => null;
    public override List<Player> BuildRoster() => Player.BuildCampaignRoster(_level);
    public override MapGenOptions MapGenOptions => CampaignProgress.MapGenOptionsForLevel(_level);
    public override GameMode Mode => CampaignProgress.ModeForLevel(_level);
    public override string HudMapLabel =>
        Strings.Get(StringKeys.MainLevelLabel, ("level", CampaignProgress.LabelFor(_level)));

    public override void ConfigureHud(HudView hud, Action returnToMenu)
    {
        hud.SetLadderOverlay(
            Strings.Get(StringKeys.HudOverlayCampaignEyebrow),
            Strings.Get(StringKeys.HudButtonBackToCampaign),
            () =>
            {
                CampaignProgress progress = CampaignStore.Progress;
                return (
                    Strings.Get(StringKeys.HudCampaignLevelWon, ("level", CampaignProgress.LabelFor(_level))),
                    Strings.Get(StringKeys.HudCampaignProgress,
                        ("won", progress.WonCount.ToString()),
                        ("total", CampaignProgress.LevelCount.ToString())));
            });
        hud.LadderBackClicked += () =>
        {
            MainMenuScene.OpenCampaignOnArrival = true;
            returnToMenu();
        };
    }

    public override void RecordAttempt(
        GameState state, int masterSeed, IReadOnlyList<Player> players, int maxTurnNumber,
        IReadOnlyDictionary<PlayerId, int>? claimVictoryPromptedHighestThreshold,
        Replay? replay, int? winnerIndex) =>
        CampaignStore.RecordAttempt(_level, state, masterSeed, players, maxTurnNumber,
            claimVictoryPromptedHighestThreshold, replay, winnerIndex);

    public override bool MarkWon() => CampaignStore.MarkWon(_level);
    public override void MarkLost() => CampaignStore.MarkLost(_level);

    /// <summary>Newly won — raise the campaign achievement facts through the
    /// controller's gated seam (it owns the taint guards and the unlock banner).</summary>
    public override void OnNewlyWon(GameController controller)
    {
        CampaignProgress progress = CampaignStore.Progress;
        int tier = _level / CampaignProgress.TierSize;
        controller.RaiseCampaignLevelWon(new CampaignLevelWonEvent(
            Level: _level,
            WonCount: progress.WonCount,
            TierIndex: tier,
            TierWonCount: progress.TierWonCount(tier)));
    }
}

/// <summary>A calendar day (see <see cref="CalendarStore"/>). Awards nothing.</summary>
public sealed class CalendarSession : LadderSession
{
    private readonly DateOnly _date;

    public CalendarSession(DateOnly date)
    {
        _date = date;
    }

    public override Log.LogCategory LogCategory => Log.LogCategory.Calendar;
    public override string Kind => "calendar";
    public override string Label => "date " + CalendarDay.LabelFor(_date);
    public override int? CampaignLevelForAwards => null;
    public override int? CampaignLevelForSave => null;
    public override DateOnly? CalendarDateForSave => _date;
    public override List<Player> BuildRoster() => Player.BuildCalendarRoster(_date);
    public override MapGenOptions MapGenOptions => CalendarDay.MapGenOptionsFor(_date);
    public override GameMode Mode => CalendarDay.ModeFor(_date);
    public override string HudMapLabel =>
        Strings.Get(StringKeys.MainDayLabel, ("date", ShortDate(_date)));

    /// <summary>"Oct 16, 2026" — the in-game chrome's date form.</summary>
    public static string ShortDate(DateOnly date) =>
        date.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);

    /// <summary>"October 16" — the overlay's won line.</summary>
    public static string MonthDay(DateOnly date) =>
        date.ToString("MMMM d", CultureInfo.InvariantCulture);

    public override void ConfigureHud(HudView hud, Action returnToMenu)
    {
        hud.SetLadderOverlay(
            Strings.Get(StringKeys.HudOverlayCalendarEyebrow),
            Strings.Get(StringKeys.HudButtonBackToCalendar),
            () => (
                Strings.Get(StringKeys.HudCalendarDayWon, ("date", MonthDay(_date))),
                Strings.Get(StringKeys.HudCalendarProgress, ("won", CalendarStore.Progress.WonCount.ToString()))));
        hud.LadderBackClicked += () =>
        {
            MainMenuScene.OpenCalendarOnArrival = true;
            returnToMenu();
        };
    }

    public override void RecordAttempt(
        GameState state, int masterSeed, IReadOnlyList<Player> players, int maxTurnNumber,
        IReadOnlyDictionary<PlayerId, int>? claimVictoryPromptedHighestThreshold,
        Replay? replay, int? winnerIndex) =>
        CalendarStore.RecordAttempt(_date, state, masterSeed, players, maxTurnNumber,
            claimVictoryPromptedHighestThreshold, replay, winnerIndex);

    public override bool MarkWon() => CalendarStore.MarkWon(_date);
    public override void MarkLost() => CalendarStore.MarkLost(_date);
}
