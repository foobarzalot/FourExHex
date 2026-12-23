// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
/// <summary>
/// The canonical list of user-facing string keys — one <c>const</c> per
/// entry in <c>assets/strings/en.json</c>. Call sites pass these to
/// <see cref="Strings.Get"/> instead of raw string literals so a typo is a
/// compile error, and <c>StringKeysParityTests</c> pins exact two-way
/// agreement between these consts and the JSON (an entry added on one side
/// only fails <c>dotnet test</c>).
///
/// Naming: dotted lowercase, area-prefixed (<c>hud.tooltip.*</c>,
/// <c>menu.*</c>, <c>endgame.*</c>, <c>editor.*</c>, <c>tutorial.*</c>).
/// Const identifiers PascalCase the key path.
/// </summary>
public static class StringKeys
{
    // Platform-aware interaction verb (built-in {Verb}/{verb} tokens —
    // see StringTable). Data replaces the old code branch.
    public const string VerbCapitalizedDesktop = "verb.capitalized.desktop";
    public const string VerbCapitalizedMobile = "verb.capitalized.mobile";
    public const string VerbLowercaseDesktop = "verb.lowercase.desktop";
    public const string VerbLowercaseMobile = "verb.lowercase.mobile";

    // Unit display names (see also Strings.UnitName / ForUnit below).
    public const string UnitRecruit = "unit.recruit";
    public const string UnitSoldier = "unit.soldier";
    public const string UnitCaptain = "unit.captain";
    public const string UnitCommander = "unit.commander";

    /// <summary>The display-name key for a unit level.</summary>
    public static string ForUnit(UnitLevel level) => level switch
    {
        UnitLevel.Recruit => UnitRecruit,
        UnitLevel.Soldier => UnitSoldier,
        UnitLevel.Captain => UnitCaptain,
        _ => UnitCommander,
    };

    // Game-over overlay (EndgameOverlayContent).
    public const string EndgameDefeatEyebrow = "endgame.defeat.eyebrow";
    public const string EndgameVictoryEyebrow = "endgame.victory.eyebrow";
    public const string EndgameVikingConquestTitle = "endgame.viking_conquest.title";
    public const string EndgameDefeatedTitle = "endgame.defeated.title";
    public const string EndgameVictoryTitle = "endgame.victory.title";

    // Viking Raiders wave banner (VikingWaveBannerContent).
    public const string VikingWaveFinalSpawned = "viking.wave.final_spawned";
    public const string VikingWaveSpawned = "viking.wave.spawned";
    public const string VikingWaveFinalIncoming = "viking.wave.final_incoming";
    public const string VikingWaveIncoming = "viking.wave.incoming";
    public const string VikingTurnsOne = "viking.turns.one";
    public const string VikingTurnsMany = "viking.turns.many";

    // Rising Tides level banner (TideBannerContent).
    public const string TideLevelBanner = "tide.level.banner";
    public const string TideTurnsOne = "tide.turns.one";
    public const string TideTurnsMany = "tide.turns.many";

    // Tutorial Preview instructions (TutorialInstructionText).
    public const string TutorialEndTurn = "tutorial.end_turn";
    public const string TutorialTowerPlace = "tutorial.tower.place";
    public const string TutorialTowerPressButton = "tutorial.tower.press_button";
    public const string TutorialRally = "tutorial.rally";
    public const string TutorialClaimWinNow = "tutorial.claim.win_now";
    public const string TutorialClaimContinue = "tutorial.claim.continue";
    public const string TutorialDefeatContinue = "tutorial.defeat.continue";
    public const string TutorialMovePickUp = "tutorial.move.pick_up";
    public const string TutorialMoveCombine = "tutorial.move.combine";
    public const string TutorialMoveClearTree = "tutorial.move.clear_tree";
    public const string TutorialMoveRemoveGrave = "tutorial.move.remove_grave";
    public const string TutorialMoveCaptureTower = "tutorial.move.capture_tower";
    public const string TutorialMoveCaptureTree = "tutorial.move.capture_tree";
    public const string TutorialMoveCapture = "tutorial.move.capture";
    public const string TutorialMoveGeneric = "tutorial.move.generic";
    public const string TutorialBuyPressRecruit = "tutorial.buy.press_recruit";
    public const string TutorialBuyUpgrade = "tutorial.buy.upgrade";
    public const string TutorialBuyCycle = "tutorial.buy.cycle";
    public const string TutorialPlaceCombine = "tutorial.place.combine";
    public const string TutorialPlaceGeneric = "tutorial.place.generic";
    public const string TutorialPlaceCaptureTower = "tutorial.place.capture_tower";
    public const string TutorialPlaceCaptureTree = "tutorial.place.capture_tree";
    public const string TutorialPlaceCaptureGrave = "tutorial.place.capture_grave";
    public const string TutorialPlaceCapture = "tutorial.place.capture";
    public const string TutorialPlaceClearTree = "tutorial.place.clear_tree";
    public const string TutorialPlaceRemoveGrave = "tutorial.place.remove_grave";

    // Roster fallback when a player id has no roster entry.
    public const string PlayerUnknown = "player.unknown";

    // HUD chrome.
    public const string HudEyebrowTurn = "hud.eyebrow.turn";
    public const string HudChipGold = "hud.chip.gold";

    // HUD button tooltips (HudIconButton.DefaultTooltip + HudView state
    // overrides).
    public const string HudTooltipBuyRecruit = "hud.tooltip.buy_recruit";
    public const string HudTooltipBuildTower = "hud.tooltip.build_tower";
    public const string HudTooltipUndoLast = "hud.tooltip.undo_last";
    public const string HudTooltipUndoAll = "hud.tooltip.undo_all";
    public const string HudTooltipRedoLast = "hud.tooltip.redo_last";
    public const string HudTooltipRedoAll = "hud.tooltip.redo_all";
    public const string HudTooltipEndTurn = "hud.tooltip.end_turn";
    public const string HudTooltipNextUnit = "hud.tooltip.next_unit";
    public const string HudTooltipNextTerritory = "hud.tooltip.next_territory";
    public const string HudTooltipOptions = "hud.tooltip.options";
    public const string HudTooltipGenerateMap = "hud.tooltip.generate_map";
    public const string HudTooltipAddNarration = "hud.tooltip.add_narration";
    public const string HudTooltipAddSelect = "hud.tooltip.add_select";
    public const string HudTooltipAddDemoStart = "hud.tooltip.add_demo_start";
    public const string HudTooltipAutomate = "hud.tooltip.automate";
    public const string HudTooltipAutomateStop = "hud.tooltip.automate_stop";
    public const string HudTooltipBuyCycle = "hud.tooltip.buy_cycle";
    public const string HudTooltipUndoHold = "hud.tooltip.undo_hold";
    public const string HudTooltipRedoHold = "hud.tooltip.redo_hold";
    public const string HudTooltipHelp = "hud.tooltip.help";
    public const string HudTooltipNoUnmovedUnits = "hud.tooltip.no_unmoved_units";
    public const string HudTooltipNoOtherTerritory = "hud.tooltip.no_other_territory";
    public const string HudTooltipBuyUnit = "hud.tooltip.buy_unit";

    // Disabled-reason tooltips + their {action} fragments.
    public const string HudDisabledNoSelection = "hud.disabled.no_selection";
    public const string HudDisabledNoCapital = "hud.disabled.no_capital";
    public const string HudDisabledCantAfford = "hud.disabled.cant_afford";
    public const string HudActionARecruit = "hud.action.a_recruit";
    public const string HudActionASoldier = "hud.action.a_soldier";
    public const string HudActionACaptain = "hud.action.a_captain";
    public const string HudActionACommander = "hud.action.a_commander";
    public const string HudActionAUnit = "hud.action.a_unit";
    public const string HudActionATower = "hud.action.a_tower";

    /// <summary>The "a recruit"-style {action} fragment key for buying a
    /// unit of <paramref name="level"/>.</summary>
    public static string ForBuyAction(UnitLevel level) => level switch
    {
        UnitLevel.Recruit => HudActionARecruit,
        UnitLevel.Soldier => HudActionASoldier,
        UnitLevel.Captain => HudActionACaptain,
        _ => HudActionACommander,
    };

    // Economy toast.
    public const string HudBankruptTitle = "hud.bankrupt.title";
    public const string HudBankruptBody = "hud.bankrupt.body";
    public const string HudLosingGoldTitle = "hud.losing_gold.title";
    public const string HudLosingGoldBody = "hud.losing_gold.body";

    // Endgame / claim overlays (HudView-built chrome; the winner-dependent
    // eyebrow/title come from EndgameOverlayContent's endgame.* keys).
    public const string HudOverlayCheckpointEyebrow = "hud.overlay.checkpoint.eyebrow";
    public const string HudOverlayClaimVictoryTitle = "hud.overlay.claim_victory.title";
    public const string HudOverlayCampaignEyebrow = "hud.overlay.campaign.eyebrow";
    public const string HudCampaignLevelWon = "hud.campaign.level_won";
    public const string HudCampaignProgress = "hud.campaign.progress";
    public const string HudButtonPlayAgain = "hud.button.play_again";
    public const string HudButtonRestart = "hud.button.restart";
    public const string HudButtonReplay = "hud.button.replay";
    public const string HudButtonMainMenu = "hud.button.main_menu";
    public const string HudButtonContinue = "hud.button.continue";
    public const string HudButtonWinNow = "hud.button.win_now";
    public const string HudButtonContinuePlaying = "hud.button.continue_playing";
    public const string HudButtonBackToCampaign = "hud.button.back_to_campaign";
    public const string HudButtonBackToCalendar = "hud.button.back_to_calendar";
    public const string HudOverlayCalendarEyebrow = "hud.overlay.calendar.eyebrow";
    public const string HudCalendarDayWon = "hud.calendar.day_won";
    public const string HudCalendarProgress = "hud.calendar.progress";

    // Guided UI tour (HudView.BuildTourSteps).
    public const string HudTourIntroTitle = "hud.tour.intro.title";
    public const string HudTourIntroBody = "hud.tour.intro.body";
    public const string HudTourTurnTitle = "hud.tour.turn.title";
    public const string HudTourTurnBody = "hud.tour.turn.body";
    public const string HudTourTreasuryTitle = "hud.tour.treasury.title";
    public const string HudTourTreasuryBody = "hud.tour.treasury.body";
    public const string HudTourBuyTitle = "hud.tour.buy.title";
    public const string HudTourBuyBody = "hud.tour.buy.body";
    public const string HudTourBuyBodyCollapsed = "hud.tour.buy.body.collapsed";
    public const string HudTourTowerTitle = "hud.tour.tower.title";
    public const string HudTourTowerBody = "hud.tour.tower.body";
    public const string HudTourUndoTitle = "hud.tour.undo.title";
    public const string HudTourUndoBody = "hud.tour.undo.body";
    public const string HudTourNextUnitTitle = "hud.tour.next_unit.title";
    public const string HudTourNextUnitBody = "hud.tour.next_unit.body";
    public const string HudTourNextTerritoryTitle = "hud.tour.next_territory.title";
    public const string HudTourNextTerritoryBody = "hud.tour.next_territory.body";
    public const string HudTourEndTurnTitle = "hud.tour.end_turn.title";
    public const string HudTourEndTurnBody = "hud.tour.end_turn.body";
    public const string HudTourAutomateTitle = "hud.tour.automate.title";
    public const string HudTourAutomateBody = "hud.tour.automate.body";
    public const string HudTourOptionsTitle = "hud.tour.options.title";
    public const string HudTourOptionsBody = "hud.tour.options.body";
    public const string HudTourHelpTitle = "hud.tour.help.title";
    public const string HudTourHelpBody = "hud.tour.help.body";

    // Help menu (HudView.OpenHelpMenu, the ? button).
    public const string HudHelpTitle = "hud.help.title";
    public const string HudHelpInstructions = "hud.help.instructions";
    public const string HudHelpTour = "hud.help.tour";
    public const string HudHelpClose = "hud.help.close";

    // Instructions pages (InstructionsPanel).
    public const string HudInstrTerritoriesTitle = "hud.instructions.page.territories.title";
    public const string HudInstrTerritoriesBody = "hud.instructions.page.territories.body";
    public const string HudInstrRecruitTitle = "hud.instructions.page.recruit.title";
    public const string HudInstrRecruitBody = "hud.instructions.page.recruit.body";
    public const string HudInstrDefenseTitle = "hud.instructions.page.defense.title";
    public const string HudInstrDefenseBody = "hud.instructions.page.defense.body";
    public const string HudInstrTowersTitle = "hud.instructions.page.towers.title";
    public const string HudInstrTowersBody = "hud.instructions.page.towers.body";
    public const string HudInstrCommanderTitle = "hud.instructions.page.commander.title";
    public const string HudInstrCommanderBody = "hud.instructions.page.commander.body";
    public const string HudInstrIncomeTitle = "hud.instructions.page.income.title";
    public const string HudInstrIncomeBody = "hud.instructions.page.income.body";
    public const string HudInstrTreesTitle = "hud.instructions.page.trees.title";
    public const string HudInstrTreesBody = "hud.instructions.page.trees.body";
    public const string HudInstrWinningTitle = "hud.instructions.page.winning.title";
    public const string HudInstrWinningBody = "hud.instructions.page.winning.body";

    // Bottom-panel prompts / action hints.
    public const string HudContinueHint = "hud.continue_hint";
    public const string HudHintTowerPickTile = "hud.hint.tower_pick_tile";
    public const string HudHintPlaceUnit = "hud.hint.place_unit";
    public const string HudHintMoveUnit = "hud.hint.move_unit";
    public const string HudHintNoCaptureTargets = "hud.hint.no_capture_targets";

    // Map editor.
    public const string EditorTooltipPaintLandCycle = "editor.tooltip.paint_land_cycle";

    // Main menu (landing, New Game setup, source choosers, dialogs).
    public const string MenuWordmark = "menu.wordmark";
    public const string MenuResume = "menu.resume";
    public const string MenuPlayGame = "menu.play_game";
    public const string MenuCampaign = "menu.campaign";
    public const string MenuCalendar = "menu.calendar";
    public const string MenuAchievements = "menu.achievements";
    public const string MenuPlayTutorial = "menu.play_tutorial";
    public const string MenuLoadGame = "menu.load_game";
    public const string MenuMapEditor = "menu.map_editor";
    public const string MenuSettings = "menu.settings";
    public const string MenuExit = "menu.exit";
    public const string MenuNewGame = "menu.new_game";
    public const string MenuBack = "menu.back";
    public const string MenuNext = "menu.next";
    public const string MenuStartGame = "menu.start_game";
    public const string MenuCreateMap = "menu.create_map";
    public const string MenuCreateTutorial = "menu.create_tutorial";
    public const string MenuGameMode = "menu.game_mode";
    public const string MenuType = "menu.type";
    public const string MenuDifficulty = "menu.difficulty";
    public const string MenuConfigureGame = "menu.configure_game";
    public const string MenuLoadStartingMap = "menu.load_starting_map";
    public const string MenuQuickPlay = "menu.quick_play";
    public const string MenuNewMap = "menu.new_map";
    public const string MenuLoadMap = "menu.load_map";
    public const string MenuNoMapsFound = "menu.no_maps_found";
    public const string MenuBundledMapTag = "menu.bundled_map_tag";
    public const string MenuNoSavesFound = "menu.no_saves_found";
    public const string MenuLoadFailed = "menu.load_failed";
    public const string MenuCouldNotLoadMap = "menu.could_not_load_map";
    public const string MenuCouldNotLoad = "menu.could_not_load";
    public const string MenuExitTitle = "menu.exit_title";
    public const string MenuExitBody = "menu.exit_body";

    // Map sharing: .fxhmap export/import.
    public const string EditorExportMap = "editor.export_map";
    public const string MenuImportMap = "menu.import_map";
    public const string MenuMapAuthorTag = "menu.map_author_tag";
    public const string ExportNameLabel = "export.name_label";
    public const string ExportAuthorLabel = "export.author_label";
    public const string ExportFailed = "export.failed";
    public const string ExportSuccess = "export.success";
    public const string ImportSuccess = "import.success";
    public const string ImportRenamed = "import.renamed";
    public const string ImportErrorMalformed = "import.error.malformed";
    public const string ImportErrorVersion = "import.error.version";
    public const string ImportErrorNotStartingMap = "import.error.not_starting_map";
    public const string ImportErrorTooLarge = "import.error.too_large";
    public const string ImportErrorInvalid = "import.error.invalid";
    public const string ImportFolderHint = "import.folder_hint";

    // Game-mode display names (setup dropdown).
    public const string ModeFreeform = "mode.freeform";
    public const string ModeRisingTides = "mode.rising_tides";
    public const string ModeFogOfWar = "mode.fog_of_war";
    public const string ModeVikingRaiders = "mode.viking_raiders";

    /// <summary>The display-name key for a game mode.</summary>
    public static string ForMode(GameMode mode) => mode switch
    {
        GameMode.RisingTides => ModeRisingTides,
        GameMode.FogOfWar => ModeFogOfWar,
        GameMode.VikingRaiders => ModeVikingRaiders,
        _ => ModeFreeform,
    };

    // Player-kind display names (setup dropdown).
    public const string PlayerKindHuman = "player_kind.human";
    public const string PlayerKindComputer = "player_kind.computer";
    public const string PlayerKindNone = "player_kind.none";

    /// <summary>The display-name key for a difficulty tier (tiers share
    /// the unit-level names).</summary>
    public static string ForDifficulty(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Recruit => UnitRecruit,
        Difficulty.Soldier => UnitSoldier,
        Difficulty.Captain => UnitCaptain,
        _ => UnitCommander,
    };

    // Settings panel.
    public const string SettingsSoundEffects = "settings.sound_effects";
    public const string SettingsVisualEffects = "settings.visual_effects";
    public const string SettingsAiSpeed = "settings.ai_speed";
    public const string SettingsHumanSpeed = "settings.human_speed";
    public const string SettingsReplaySpeed = "settings.replay_speed";
    public const string SettingsCredits = "settings.credits";
    public const string SettingsReportBug = "settings.report_bug";
    public const string SpeedSlow = "speed.slow";
    public const string SpeedNormal = "speed.normal";
    public const string SpeedFast = "speed.fast";
    public const string SpeedInstant = "speed.instant";

    // Bug-report modal.
    public const string ReportBlurb = "report.blurb";
    public const string ReportSend = "report.send";
    public const string ReportPasteHint = "report.paste_hint";
    public const string ReportAttachHint = "report.attach_hint";
    public const string ReportFailed = "report.failed";

    // Shared dialog buttons.
    public const string ButtonCancel = "button.cancel";
    public const string ButtonOk = "button.ok";
    public const string ButtonSave = "button.save";
    public const string ButtonLoad = "button.load";
    public const string ButtonPlay = "button.play";

    // Save/load dialogs.
    public const string SaveTitleGame = "save.title_game";
    public const string SaveSlotName = "save.slot_name";
    public const string SaveFailed = "save.failed";
    public const string SaveCouldNotSave = "save.could_not_save";
    public const string SaveReservedName = "save.reserved_name";
    public const string SaveSlotRow = "save.slot_row";
    public const string SaveAutosaveRow = "save.autosave_row";

    // Credits panel ({url} = repo link).
    public const string CreditsBody = "credits.body";

    // Map-info / play-confirm sheet.
    public const string MapInfoPlayingAsHeading = "mapinfo.playing_as_heading";
    public const string MapInfoPlayingAs = "mapinfo.playing_as";
    public const string MapInfoAllComputer = "mapinfo.all_computer";

    // Campaign confirm sheet.
    public const string CampaignBackButton = "campaign.back_button";
    public const string CampaignLevelTitle = "campaign.level_title";
    public const string CampaignTierStatus = "campaign.tier_status";
    public const string CampaignStatusWon = "campaign.status.won";
    public const string CampaignStatusLost = "campaign.status.lost";
    public const string CampaignStatusUnattempted = "campaign.status.unattempted";
    public const string CampaignStatusUnderway = "campaign.status.underway";
    public const string CampaignBlurbFreeform = "campaign.blurb.freeform";
    public const string CampaignRestartTitle = "campaign.restart_title";
    public const string CampaignRestartBody = "campaign.restart_body";
    public const string CampaignBlurbRisingTides = "campaign.blurb.rising_tides";
    public const string CampaignBlurbFogOfWar = "campaign.blurb.fog_of_war";
    public const string CampaignBlurbVikingRaiders = "campaign.blurb.viking_raiders";

    // Calendar screen + confirm sheet.
    public const string CalendarBackButton = "calendar.back_button";
    public const string CalendarDayTitle = "calendar.day_title";
    public const string CalendarStatus = "calendar.status";
    public const string CalendarStatusToday = "calendar.status.today";
    public const string CalendarRestartTitle = "calendar.restart_title";
    public const string CalendarRestartBody = "calendar.restart_body";
    public const string CalendarWeekdaySun = "calendar.weekday.sun";
    public const string CalendarWeekdayMon = "calendar.weekday.mon";
    public const string CalendarWeekdayTue = "calendar.weekday.tue";
    public const string CalendarWeekdayWed = "calendar.weekday.wed";
    public const string CalendarWeekdayThu = "calendar.weekday.thu";
    public const string CalendarWeekdayFri = "calendar.weekday.fri";
    public const string CalendarWeekdaySat = "calendar.weekday.sat";

    /// <summary>The weekday-abbreviation key for a column of the month grid.</summary>
    public static string ForWeekday(System.DayOfWeek day) => day switch
    {
        System.DayOfWeek.Sunday => CalendarWeekdaySun,
        System.DayOfWeek.Monday => CalendarWeekdayMon,
        System.DayOfWeek.Tuesday => CalendarWeekdayTue,
        System.DayOfWeek.Wednesday => CalendarWeekdayWed,
        System.DayOfWeek.Thursday => CalendarWeekdayThu,
        System.DayOfWeek.Friday => CalendarWeekdayFri,
        _ => CalendarWeekdaySat,
    };

    // Achievements panel + unlock banner.
    public const string AchieveTitle = "achieve.title";
    public const string AchieveHeaderCount = "achieve.header_count";
    public const string AchieveBackButton = "achieve.back_button";
    public const string AchieveLocked = "achieve.locked";
    public const string AchieveEarned = "achieve.earned";
    public const string AchieveProgress = "achieve.progress";
    public const string AchieveUnlockedBanner = "achieve.unlocked_banner";
    public const string AchieveHiddenTitle = "achieve.hidden.title";
    public const string AchieveHiddenDesc = "achieve.hidden.desc";
    public const string AchieveVeteranTitle = "achieve.veteran.title";
    public const string AchieveVeteranDesc = "achieve.veteran.desc";
    public const string AchieveFirstWinTitle = "achieve.first_win.title";
    public const string AchieveFirstWinDesc = "achieve.first_win.desc";
    public const string AchieveWarHeroTitle = "achieve.war_hero.title";
    public const string AchieveWarHeroDesc = "achieve.war_hero.desc";
    public const string AchieveCaptainTitle = "achieve.captain.title";
    public const string AchieveCaptainDesc = "achieve.captain.desc";
    public const string AchieveCommanderTitle = "achieve.commander.title";
    public const string AchieveCommanderDesc = "achieve.commander.desc";
    public const string AchieveDominationTitle = "achieve.domination.title";
    public const string AchieveDominationDesc = "achieve.domination.desc";
    public const string AchieveDryFeetTitle = "achieve.dry_feet.title";
    public const string AchieveDryFeetDesc = "achieve.dry_feet.desc";
    public const string AchieveThroughMistTitle = "achieve.through_mist.title";
    public const string AchieveThroughMistDesc = "achieve.through_mist.desc";
    public const string AchieveRaidersRepelledTitle = "achieve.raiders_repelled.title";
    public const string AchieveRaidersRepelledDesc = "achieve.raiders_repelled.desc";
    public const string AchieveLastHillTitle = "achieve.last_hill.title";
    public const string AchieveLastHillDesc = "achieve.last_hill.desc";
    public const string AchieveVikingSlayerTitle = "achieve.viking_slayer.title";
    public const string AchieveVikingSlayerDesc = "achieve.viking_slayer.desc";
    public const string AchieveNervosBelliTitle = "achieve.nervos_belli.title";
    public const string AchieveNervosBelliDesc = "achieve.nervos_belli.desc";
    public const string AchieveOpenFieldTitle = "achieve.open_field.title";
    public const string AchieveOpenFieldDesc = "achieve.open_field.desc";
    public const string AchieveBlitzTitle = "achieve.blitz.title";
    public const string AchieveBlitzDesc = "achieve.blitz.desc";
    public const string AchieveChainOfCommandTitle = "achieve.chain_of_command.title";
    public const string AchieveChainOfCommandDesc = "achieve.chain_of_command.desc";
    public const string AchieveCampaignFirstTitle = "achieve.campaign_first.title";
    public const string AchieveCampaignFirstDesc = "achieve.campaign_first.desc";
    public const string AchieveTierRecruitTitle = "achieve.tier_recruit.title";
    public const string AchieveTierRecruitDesc = "achieve.tier_recruit.desc";
    public const string AchieveTierSoldierTitle = "achieve.tier_soldier.title";
    public const string AchieveTierSoldierDesc = "achieve.tier_soldier.desc";
    public const string AchieveTierCaptainTitle = "achieve.tier_captain.title";
    public const string AchieveTierCaptainDesc = "achieve.tier_captain.desc";
    public const string AchieveTierCommanderTitle = "achieve.tier_commander.title";
    public const string AchieveTierCommanderDesc = "achieve.tier_commander.desc";
    public const string AchieveCampaignCompleteTitle = "achieve.campaign_complete.title";
    public const string AchieveCampaignCompleteDesc = "achieve.campaign_complete.desc";
    public const string AchieveCategoryVictory = "achieve.category.victory";
    public const string AchieveCategoryCampaign = "achieve.category.campaign";
    public const string AchieveCategoryModes = "achieve.category.modes";
    public const string AchieveCategorySkill = "achieve.category.skill";

    // First-encounter intros (game modes + terrain features).
    public const string IntroRisingTides = "intro.rising_tides";
    public const string IntroFogOfWar = "intro.fog_of_war";
    public const string IntroVikingRaiders = "intro.viking_raiders";
    public const string IntroGoldHex = "intro.gold_hex";
    public const string IntroMountainHex = "intro.mountain_hex";

    // In-game chrome owned by Main.
    public const string MainLevelLabel = "main.level_label";
    public const string MainDayLabel = "main.day_label";
    public const string PauseTitle = "pause.title";
    public const string PauseRestart = "pause.restart";
    public const string PauseRestartTitle = "pause.restart_title";
    public const string PauseRestartBody = "pause.restart_body";
    public const string PauseExitGame = "pause.exit_game";

    // Map editor scene + palette.
    public const string EditorMenuTitle = "editor.menu_title";
    public const string EditorSaveMap = "editor.save_map";
    public const string EditorNoMapsFound = "editor.no_maps_found";
    public const string EditorTooltipPaintLandPlayer = "editor.tooltip.paint_land_player";
    public const string EditorTooltipPaintNeutral = "editor.tooltip.paint_neutral";
    public const string EditorTooltipPaintWater = "editor.tooltip.paint_water";
    public const string EditorTooltipTree = "editor.tooltip.tree";
    public const string EditorTooltipCapital = "editor.tooltip.capital";
    public const string EditorTooltipTower = "editor.tooltip.tower";
    public const string EditorTooltipGold = "editor.tooltip.gold";
    public const string EditorTooltipMountain = "editor.tooltip.mountain";
    public const string EditorTooltipUnitRecruit = "editor.tooltip.unit_recruit";
    public const string EditorTooltipUnitSoldier = "editor.tooltip.unit_soldier";
    public const string EditorTooltipUnitCaptain = "editor.tooltip.unit_captain";
    public const string EditorTooltipUnitCommander = "editor.tooltip.unit_commander";
    public const string EditorTooltipUnitCycle = "editor.tooltip.unit_cycle";
    public const string EditorTooltipPan = "editor.tooltip.pan";
    public const string EditorTooltipSwatchDisabled = "editor.tooltip.swatch_disabled";
    public const string EditorTooltipSwatchHuman = "editor.tooltip.swatch_human";
    public const string EditorTooltipSwatchComputer = "editor.tooltip.swatch_computer";

    // Tutorial builder (dev tool).
    public const string BuilderMapEdit = "builder.map_edit";
    public const string BuilderRecord = "builder.record";
    public const string BuilderPreview = "builder.preview";
    public const string BuilderSaveTutorial = "builder.save_tutorial";
    public const string BuilderLoadTutorial = "builder.load_tutorial";
    public const string BuilderNoTutorialsFound = "builder.no_tutorials_found";
    public const string BuilderSlotRow = "builder.slot_row";
    public const string BuilderNothingRecorded = "builder.nothing_recorded";
    public const string BuilderDiscardTitle = "builder.discard_title";
    public const string BuilderDiscardBody = "builder.discard_body";
    public const string BuilderDiscardConfirm = "builder.discard_confirm";
    public const string BuilderNarrationPrompt = "builder.narration_prompt";
    public const string BuilderNarrationPlaceholder = "builder.narration_placeholder";
    public const string BuilderInsert = "builder.insert";

    // Map-generation options modal.
    public const string MapGenTitle = "mapgen.title";
    public const string MapGenTooltipOptions = "mapgen.tooltip_options";
    public const string MapGenTrees = "mapgen.trees";
    public const string MapGenMountains = "mapgen.mountains";
    public const string MapGenGold = "mapgen.gold";
    public const string MapGenNeutral = "mapgen.neutral";
    public const string MapGenTerritories = "mapgen.territories";
    public const string MapGenClumpMany = "mapgen.clump.many";
    public const string MapGenClumpSeveral = "mapgen.clump.several";
    public const string MapGenClumpSome = "mapgen.clump.some";
    public const string MapGenClumpFew = "mapgen.clump.few";
    public const string MapGenClumpVeryFew = "mapgen.clump.very_few";
    public const string MapGenClumpOne = "mapgen.clump.one";

    // Debug cheat menu.
    public const string CheatTitle = "cheat.title";
    public const string CheatTutorialBuilder = "cheat.tutorial_builder";
    public const string CheatRecordingOn = "cheat.recording_on";
    public const string CheatRecordingOff = "cheat.recording_off";
    public const string CheatDemoReplays = "cheat.demo_replays";
    public const string CheatDemoTitle = "cheat.demo_title";
    public const string CheatDemoNone = "cheat.demo_none";
    public const string CheatDemoBack = "cheat.demo_back";
    public const string CheatDeterminism = "cheat.determinism";
    public const string CheatDeterminismTitle = "cheat.determinism_title";
    public const string CheatResetAchievements = "cheat.reset_achievements";
    public const string CheatResetAchievementsTitle = "cheat.reset_achievements_title";
    public const string CheatResetAchievementsBody = "cheat.reset_achievements_body";
    public const string CheatResetAchievementsConfirm = "cheat.reset_achievements_confirm";
    public const string CheatClose = "cheat.close";
}
