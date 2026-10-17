// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Builds the campaign level confirm sheet as a configured
/// <see cref="MapInfoSheet"/>: serif title, tier/status line, the single human
/// color for the level, a live preview of the level's exact procedural
/// board, and the caller's action buttons — which depend on the level's
/// stored attempt (see <see cref="CampaignSheetActions"/>; the menu maps
/// each action to a label + handler). The sheet UI itself is shared with the
/// New Game / Map Editor "load starting map" flows; this factory just supplies
/// the campaign-specific content, and the paging that steps the sheet to the
/// neighboring levels (<see cref="CampaignSheetPaging"/>).
/// </summary>
public static class CampaignConfirmSheet
{
    /// <summary>A level's sheet inputs that depend on its stored attempt:
    /// the buttons, and the attempt kind that picks the thumbnail source.</summary>
    public readonly record struct LevelInput(
        IReadOnlyList<MapInfoSheet.SheetAction> Actions, CampaignAttemptKind Kind);

    /// <summary>The sheet opened on <paramref name="level"/>.
    /// <paramref name="inputFor"/> supplies a level's buttons and attempt
    /// kind — called for the opening level and for each neighbor the sheet
    /// pages to.</summary>
    public static MapInfoSheet Create(
        int level,
        Func<int, LevelInput> inputFor,
        Func<bool> canPage,
        Action<int, int, string> stepped)
    {
        return new MapInfoSheet(
            BuildPage(level, inputFor(level)),
            new MapInfoSheet.Paging(
                level,
                PageAt: target => BuildPage(target, inputFor(target)),
                Neighbor: CampaignSheetPaging.Neighbor,
                CanPage: canPage,
                Stepped: stepped));
    }

    private static MapInfoSheet.SheetPage BuildPage(int level, LevelInput input)
    {
        int seed = CampaignProgress.SeedForLevel(level);
        string title = Strings.Get(StringKeys.CampaignLevelTitle,
            ("level", CampaignProgress.LabelFor(level)));
        string statusText = CampaignStore.Progress.StatusOf(level) switch
        {
            CampaignLevelStatus.Won => Strings.Get(StringKeys.CampaignStatusWon),
            CampaignLevelStatus.Lost => Strings.Get(StringKeys.CampaignStatusLost),
            CampaignLevelStatus.Underway => Strings.Get(StringKeys.CampaignStatusUnderway),
            _ => Strings.Get(StringKeys.CampaignStatusUnattempted),
        };
        string status = Strings.Get(StringKeys.CampaignTierStatus,
            ("tier", Strings.Get(StringKeys.ForDifficulty(CampaignProgress.DifficultyForLevel(level)))),
            ("status", statusText));

        // Tell the player which game mode the level runs. Complication modes
        // are the Soldier+ minority, so they get emphasized descriptions;
        // freeform levels get a one-liner for parity.
        GameMode mode = CampaignProgress.ModeForLevel(level);
        string gameMode = Strings.Get(mode switch
        {
            GameMode.RisingTides => StringKeys.CampaignBlurbRisingTides,
            GameMode.FogOfWar => StringKeys.CampaignBlurbFogOfWar,
            GameMode.VikingRaiders => StringKeys.CampaignBlurbVikingRaiders,
            _ => StringKeys.CampaignBlurbFreeform,
        });

        // The single color the human plays this level (deterministic per level).
        int humanSlot = CampaignProgress.HumanColorSlotForLevel(level);
        (string colorName, string colorHex) = GameSettings.PlayerConfig[humanSlot];
        var humans = new List<MapInfoSheet.HumanIdentity>
        {
            new(colorName, new Color(colorHex)),
        };

        // Preview the board the primary action opens: the stored position
        // when Continue resumes it, else the exact board the level launches —
        // its per-level roster (2–6 colors) and fixed terrain features, not
        // the freeform roster/toggles — so the thumbnail matches the game.
        Action<MapThumbnailView> requestThumbnail =
            CampaignSheetActions.PreviewsAttempt(input.Kind)
                ? thumb => thumb.RequestCampaignAttempt(level)
                : thumb => thumb.RequestRandom(
                    seed,
                    CampaignProgress.MapGenOptionsForLevel(level),
                    Player.BuildCampaignRoster(level),
                    mode);

        return new MapInfoSheet.SheetPage(
            title,
            status,
            humans,
            requestThumbnail,
            input.Actions,
            gameMode,
            GameModeEmphasis: mode != GameMode.Freeform);
    }
}
