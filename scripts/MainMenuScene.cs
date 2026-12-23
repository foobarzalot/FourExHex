// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System.Linq;
using Godot;

/// <summary>
/// Main menu scene root. Hosts two child panels — a landing page with
/// Play / Load / Map Editor buttons and a play-config page with the
/// player-kind dropdowns + map seed + Start Game button — and toggles
/// between them via <see cref="Control.Visible"/>. The Load Game modal
/// is a free-floating <see cref="Window"/> child that pops over the
/// landing page.
/// </summary>
public partial class MainMenuScene : Control
{
    // Indices into the OptionButton item list; values are stored as
    // the OptionButton's item ID so the selection round-trips via
    // GetSelectedId() regardless of reordering.
    private const int HumanId = 0;
    private const int ComputerId = 1;
    // "None" disables the slot entirely — Player.BuildRoster drops
    // it, so the game runs with only the active (non-None) players.
    private const int NoneId = 2;

    /// <summary>Map a role dropdown's selected item ID to a kind, and back.
    /// Single source of truth so the dropdown init, the orientation-flip
    /// snapshot, and the Start handler all agree on the None/Human/Computer
    /// mapping.</summary>
    private static PlayerKind KindFromRoleId(int id) => id switch
    {
        ComputerId => PlayerKind.Computer,
        NoneId => PlayerKind.None,
        _ => PlayerKind.Human,
    };

    private static int RoleIdForKind(PlayerKind kind) => kind switch
    {
        PlayerKind.Computer => ComputerId,
        PlayerKind.None => NoneId,
        _ => HumanId,
    };

    /// <summary>Number of active (non-None) slots currently selected on the
    /// player-setup page. A valid game needs at least 2.</summary>
    private int ActivePlayerCount()
    {
        int n = 0;
        foreach (OptionButton role in _roleButtons)
        {
            if (role != null && role.GetSelectedId() != NoneId) n++;
        }
        return n;
    }

    /// <summary>One-shot handoff: when true, the menu opens straight to
    /// the campaign screen instead of the landing page (set by
    /// <see cref="Main"/>'s "Back to campaign" path so the player returns
    /// to the refreshed ladder, not the landing buttons). Mirrors the
    /// <see cref="LoadRequest.Pending"/> cross-scene handoff pattern.</summary>
    public static bool OpenCampaignOnArrival;
    /// <summary>The calendar twin of <see cref="OpenCampaignOnArrival"/>: set
    /// by the ladder overlay's "Back to calendar" path.</summary>
    public static bool OpenCalendarOnArrival;

    private readonly OptionButton[] _roleButtons = new OptionButton[GameSettings.PlayerConfig.Length];
    private readonly OptionButton[] _difficultyButtons = new OptionButton[GameSettings.PlayerConfig.Length];
    // Game-mode selector (Freeform / Rising Tides) on the
    // Configure Game player-setup page; rebuilt with the page each show.
    private OptionButton? _gameModeButton;
    private static readonly Font SerifFont =
        GD.Load<FontFile>("res://fonts/DMSerifDisplay-Regular.ttf");
    private SaveStore _saveStore = null!;
    private SlotPickerDialog? _loadDialog;
    private ConfirmModal? _quitConfirmModal;
    private NoticeModal? _noticeModal;

    private Control? _landingPanel;
    private Control? _playConfigPanel;
    private CampaignPanel? _campaignPanel;
    private CalendarPanel? _calendarPanel;
    // The level "Play?" confirm sheet while it's open, so the
    // Escape handler can let the sheet consume Escape (cancel) instead of
    // backing out of the whole campaign ladder.
    private MapInfoSheet? _campaignSheet;
    private MapInfoSheet? _calendarSheet;
    // Fresh per use like the sheet: its title names the level.
    private ConfirmModal? _campaignRestartConfirm;
    private ConfirmModal? _calendarRestartConfirm;
    // New Game / Map Editor source chooser (New Map | Load …).
    private EscMenu? _sourceChooser;
    // Design (unscaled) size of the landing panel, recorded at build time so
    // FitPanels can scale it down to fit a smaller-than-design viewport. (The
    // play-config panel is now a fill-to-cap surface and needs no design size.)
    private Vector2 _landingDesignSize;
    // Orientation the campaign panel was last built for; a resize that
    // flips it rebuilds the panel 8 columns ↔ 16 columns (see FitPanels).
    private ScreenOrientation _campaignOrientation = ScreenOrientation.Landscape;
    private ScreenOrientation _calendarOrientation = ScreenOrientation.Landscape;
    private SettingsPanel? _settingsPanel;
    private AchievementsPanel? _achievementsPanel;
    private Button? _landingResumeButton;
    private Button? _landingPlayButton;
    private Button? _landingLoadButton;
    // Orientation the landing panel was last built for. Portrait keeps the
    // original button-stack panel (ScaleToFit shrinks it); landscape uses the
    // "split hero" fill layout. A resize that flips it rebuilds.
    private ScreenOrientation _landingOrientation = ScreenOrientation.Landscape;
    // Centered fill surfaces of the landscape menu panels (null when that panel
    // is built portrait); OnMenuSafeAreaChanged / FitPanels keep them centered +
    // size-capped against the current viewport / safe area.
    private PanelContainer? _landingSurface;
    private PanelContainer? _playConfigSurface;

    // The master seed driving the map preview. Not user-editable: re-roll
    // picks a fresh value and Start hands it to GameSettings.MasterSeed.
    // Initialized in _Ready and persists across orientation-flip rebuilds.
    private int _previewSeed;
    private Button? _startButton;
    // The player-page "Next" button (one is live at a time per orientation);
    // disabled when fewer than 2 active players are selected.
    private Button? _playerNextButton;
    private HudIconButton? _rerollButton;
    private MapGenSettingsPanel? _mapGenSettingsPanel;
    private MapThumbnailView? _thumbnail;

    // The New Game flow is split into two pages: player setup
    // (role + difficulty per slot) and map setup (re-roll die + a live
    // thumbnail of the board the previewed seed produces). Both page contents are built
    // up front and parented to the play-config panel; navigation toggles their
    // visibility (so selections survive paging back and forth). _playConfigPage
    // persists across the orientation-flip rebuild so a flip keeps you on the
    // same page.
    private enum PlayConfigPage { PlayerSetup, MapSetup }

    // What the player-setup screen feeds into: a new procedural
    // game, or a new map editor session. The kinds screen is shared; only the
    // forward action differs.
    private enum PlayConfigPurpose { NewGame, EditorNewMap, TutorialBuilder }
    private PlayConfigPurpose _playConfigPurpose = PlayConfigPurpose.NewGame;
    private PlayConfigPage _playConfigPage = PlayConfigPage.PlayerSetup;
    private Control? _playerPageContent;
    private Control? _mapPageContent;
    // Clipping wrapper both page contents live in (full-rect anchored),
    // so the swipe carousel can slide them side by side without the
    // PanelContainer surface re-fitting positions and without content
    // overhanging the panel. Rebuilt with the panel per orientation.
    private Control? _pageClip;
    // Swipe paging between the two config pages (page-turning: left =
    // forward to map setup, right = back to player setup), with the same
    // finger-tracking + slide animation as the Instructions panel.
    // Durations shared with PageCarousel (the Instructions panel's pager)
    // so every page-turn in the app moves at the same speed.
    private readonly SwipeDetector _configSwipe = new SwipeDetector();
    private const float ConfigSlideSec = PageCarousel.SlideSec;
    private const float ConfigSpringBackSec = PageCarousel.SpringBackSec;
    private Tween? _configSlideTween;
    private bool _configTransitioning;
    // Orientation the play-config panel was last built for; a viewport
    // resize that flips it triggers a rebuild (see FitPanels).
    private ScreenOrientation _playConfigOrientation = ScreenOrientation.Landscape;
    // Shrink-to-fit content scale the play-config pages were last built at:
    // 1 on roomy screens; on a small safe area (iPhone 13 mini) the deferred
    // fit check in ApplyPlayConfigLayout measures the pages against the
    // surface interior and rebuilds them at the quantized scale that fits,
    // keeping the bottom nav on screen. Every fixed metric in the page
    // builders routes through Sc / ScFont so the whole tree shrinks together.
    private float _configContentScale = 1f;
    // Consecutive fit-driven rebuilds; bounds a non-converging
    // measure→rebuild loop (Warn + keep current scale after 3).
    private int _configFitRebuildChain;
    // True once _Ready hooked the viewport's SizeChanged (the diagnostic
    // 6AI branch returns before the hook; _ExitTree must not disconnect a
    // never-connected signal).
    private bool _viewportResizeHooked;

    public override void _Ready()
    {
        // Seed the map-preview value once; re-roll changes it thereafter.
        _previewSeed = SeedFormat.NextSeed(new System.Random());

        // Diagnostic launch: if FOUREXHEX_6AI or FOUREXHEX_6AI_QUICK
        // is set we skip the menu entirely and jump straight into the
        // game scene with all slots pre-configured as Computer.
        // Main.cs handles the rest (sync pacer, logging, turn cap,
        // grid size, auto-quit) and branches on which of the two was
        // set. Deferred so the scene change happens after _Ready
        // completes.
        if (OS.GetEnvironment("FOUREXHEX_6AI").Length > 0
            || OS.GetEnvironment("FOUREXHEX_6AI_QUICK").Length > 0)
        {
            for (int i = 0; i < GameSettings.PlayerKinds.Length; i++)
            {
                GameSettings.PlayerKinds[i] = PlayerKind.Computer;
            }
            CallDeferred(nameof(LaunchGameScene));
            return;
        }

#if DEBUG
        CheatMenu.Attach(this);
#endif

        // Stretch to fill the viewport so the scrim/background and
        // centered content behave predictably.
        AnchorLeft = 0f;
        AnchorTop = 0f;
        AnchorRight = 1f;
        AnchorBottom = 1f;
        MouseFilter = MouseFilterEnum.Stop;

        // Dark background.
        var background = new ColorRect
        {
            Color = new Color(0.08f, 0.09f, 0.12f),
            AnchorLeft = 0f,
            AnchorTop = 0f,
            AnchorRight = 1f,
            AnchorBottom = 1f,
        };
        AddChild(background);

        _saveStore = new SaveStore();

        _landingPanel = BuildLandingPanel();
        AddChild(_landingPanel);

        _playConfigPanel = BuildPlayConfigPanel();
        AddChild(_playConfigPanel);

        _campaignPanel = BuildCampaignPanel();
        AddChild(_campaignPanel);

        _calendarPanel = BuildCalendarPanel();
        AddChild(_calendarPanel);

        _settingsPanel = new SettingsPanel();
        AddChild(_settingsPanel);

        _achievementsPanel = new AchievementsPanel();
        AddChild(_achievementsPanel);

        // Map-generation options, summoned by the "?" button on the
        // map-setup page. Toggling here does NOT re-render the thumbnail; the
        // preview refreshes only on a die press (fresh seed), which picks up the
        // current GameSettings flags.
        _mapGenSettingsPanel = new MapGenSettingsPanel();
        AddChild(_mapGenSettingsPanel);

        BuildLoadDialog();
        BuildQuitConfirmDialog();

        // Shared single-button message modal (import outcomes / hints).
        _noticeModal = new NoticeModal();
        AddChild(_noticeModal);

        // Shared modal for the New Game / Map Editor "New Map | Load …" choice.
        _sourceChooser = new EscMenu();
        AddChild(_sourceChooser);

        if (TutorialBuilderRequest.ConfigRequested)
        {
            // Cheat-menu Tutorial Builder entry: land directly on the shared
            // player-setup page with the builder purpose (issue #164).
            TutorialBuilderRequest.ConfigRequested = false;
            ShowPlayConfig(PlayConfigPurpose.TutorialBuilder);
        }
        else if (OpenCampaignOnArrival)
        {
            OpenCampaignOnArrival = false;
            ShowCampaign();
        }
        else if (OpenCalendarOnArrival)
        {
            OpenCalendarOnArrival = false;
            ShowCalendar();
        }
        else
        {
            ShowLanding();
        }

        // Shrink the fixed-size panels to fit windows shorter/narrower than
        // their design size (e.g. 720p), and keep fitting them on resize.
        FitPanels();
        GetViewport().SizeChanged += FitPanels;
        _viewportResizeHooked = true;
        // The landscape fill panels (landing and play-config) inset to
        // the device safe area — keep them clear of the notch / home indicator
        // when it shifts without a resize.
        SafeArea.Changed += OnMenuSafeAreaChanged;

        // OS-delivered map files (share sheet / tap-to-open) are imported by
        // ShareInbox as they arrive; the menu owns showing the outcome.
        ShareInbox.OutcomeReady += OnShareOutcomeReady;
        DrainShareInbox();
    }

    private void OnShareOutcomeReady() => CallDeferred(MethodName.DrainShareInbox);

    private void DrainShareInbox()
    {
        if (ShareInbox.TryTakeOutcome(out string message, out bool ok))
        {
            ShowImportNotice(message, showMapListOnClose: ok);
        }
    }

    public override void _ExitTree()
    {
        ShareInbox.OutcomeReady -= OnShareOutcomeReady;
        SafeArea.Changed -= OnMenuSafeAreaChanged;
        // The root Window outlives this scene across the menu→game swap;
        // without the unsubscribe a later resize invokes FitPanels on a
        // freed node. Guarded: the diagnostic 6AI branch leaves _Ready
        // before the subscription, and disconnecting a never-connected
        // Godot signal errors.
        if (!_viewportResizeHooked) return;
        GetViewport().SizeChanged -= FitPanels;
        _viewportResizeHooked = false;
        Log.Debug(Log.LogCategory.Display,
            "MainMenuScene: viewport SizeChanged unsubscribed on exit");
    }

    /// <summary>Scale each fixed-size panel down (never up) so it fits the
    /// current viewport with a small margin. The panels are center-anchored,
    /// so scaling around their center keeps them centered.</summary>
    private void FitPanels()
    {
        Vector2 viewport = GetViewportRect().Size;
        RebuildLandingOnOrientationFlip(viewport);
        RebuildPlayConfigOnOrientationFlip(viewport);
        RebuildCampaignOnOrientationFlip(viewport);
        RebuildCalendarOnOrientationFlip(viewport);
        // Portrait panels are fixed-size and ScaleToFit shrinks them to fit a
        // smaller viewport; the landscape "split hero" landing instead fills
        // the safe rect, so it only needs its insets refreshed.
        if (_landingPanel != null)
        {
            if (_landingOrientation == ScreenOrientation.Portrait)
                ScaleToFit(_landingPanel, _landingDesignSize, viewport);
            else if (_landingSurface != null)
                LandscapeMenuChrome.ApplyLayout(_landingSurface, viewport, SafeArea.Current);
        }
        // Both orientations use the fill-to-cap surface now; ApplyPlayConfigLayout
        // picks the orientation cap.
        if (_playConfigSurface != null) ApplyPlayConfigLayout();
        // The campaign panel is NOT scaled — it fills the viewport and
        // scrolls (anchors re-solve on resize on their own; an orientation
        // flip rebuilds it via RebuildCampaignOnOrientationFlip below).
    }

    /// <summary>Re-apply safe-area insets to the fill surfaces when the notch /
    /// home indicator shifts without a resize (rotation, status-bar toggle).
    /// The portrait landing panel is still fixed-size — FitPanels scales it.</summary>
    private void OnMenuSafeAreaChanged(LogicalSafeInsets s)
    {
        Vector2 viewport = GetViewportRect().Size;
        if (_landingSurface != null) LandscapeMenuChrome.ApplyLayout(_landingSurface, viewport, s);
        if (_playConfigSurface != null) ApplyPlayConfigLayout();
    }

    /// <summary>Rebuild the landing panel when a viewport resize flips the
    /// orientation: portrait button-stack ↔ landscape "split hero".
    /// Save-state button gating is re-derived from disk on every build, so a
    /// rebuild loses nothing.</summary>
    private void RebuildLandingOnOrientationFlip(Vector2 viewport)
    {
        if (_landingPanel == null) return;
        ScreenOrientation next = ScreenLayout.Resolve(viewport.X, viewport.Y);
        if (next == _landingOrientation) return;
        Log.Debug(Log.LogCategory.Render,
            $"MainMenu: orientation flip {_landingOrientation} -> {next}; rebuilding landing panel");

        bool wasVisible = _landingPanel.Visible;
        Control old = _landingPanel;
        int treeIndex = old.GetIndex();
        old.Visible = false;
        old.QueueFree();

        _landingPanel = BuildLandingPanel();
        AddChild(_landingPanel);
        MoveChild(_landingPanel, treeIndex);
        _landingPanel.Visible = wasVisible;
    }

    /// <summary>Rebuild the campaign panel when a viewport resize flips the
    /// orientation: the honeycomb reflows 8 columns (portrait) ↔ 16 columns
    /// (landscape). All campaign state lives in CampaignStore, so a rebuild
    /// loses nothing.</summary>
    private void RebuildCampaignOnOrientationFlip(Vector2 viewport)
    {
        if (_campaignPanel == null) return;
        ScreenOrientation next = ScreenLayout.Resolve(viewport.X, viewport.Y);
        if (next == _campaignOrientation) return;
        Log.Debug(Log.LogCategory.Campaign,
            $"MainMenu: orientation flip {_campaignOrientation} -> {next}; rebuilding campaign panel");

        bool wasVisible = _campaignPanel.Visible;
        CampaignPanel old = _campaignPanel;
        int treeIndex = old.GetIndex();
        old.Visible = false;
        old.QueueFree();

        _campaignPanel = BuildCampaignPanel();
        AddChild(_campaignPanel);
        MoveChild(_campaignPanel, treeIndex);
        _campaignPanel.Visible = wasVisible;
        if (wasVisible) _campaignPanel.Refresh();
    }

    /// <summary>Rebuild the calendar panel when a viewport resize flips the
    /// orientation (header band + grid ↔ left rail + grid). All calendar
    /// state lives in CalendarStore and the clock, so a rebuild loses nothing.</summary>
    private void RebuildCalendarOnOrientationFlip(Vector2 viewport)
    {
        if (_calendarPanel == null) return;
        ScreenOrientation next = ScreenLayout.Resolve(viewport.X, viewport.Y);
        if (next == _calendarOrientation) return;
        Log.Debug(Log.LogCategory.Calendar,
            $"MainMenu: orientation flip {_calendarOrientation} -> {next}; rebuilding calendar panel");

        bool wasVisible = _calendarPanel.Visible;
        CalendarPanel old = _calendarPanel;
        int treeIndex = old.GetIndex();
        old.Visible = false;
        old.QueueFree();

        _calendarPanel = BuildCalendarPanel();
        AddChild(_calendarPanel);
        MoveChild(_calendarPanel, treeIndex);
        _calendarPanel.Visible = wasVisible;
        if (wasVisible) _calendarPanel.Refresh();
    }

    /// <summary>Rebuild the play-config panel when a viewport resize flips
    /// the orientation: portrait stacks each row's difficulty
    /// dropdown under the kind selector; landscape puts them side by side.
    /// Dropdown selections are written back into GameSettings — the build
    /// path initializes from there — and the preview seed survives in
    /// <see cref="_previewSeed"/> (a plain field, not a rebuilt control).</summary>
    private void RebuildPlayConfigOnOrientationFlip(Vector2 viewport)
    {
        if (_playConfigPanel == null) return;
        ScreenOrientation next = ScreenLayout.Resolve(viewport.X, viewport.Y);
        if (next == _playConfigOrientation) return;
        Log.Debug(Log.LogCategory.Render,
            $"MainMenu: orientation flip {_playConfigOrientation} -> {next}; rebuilding play-config panel");
        // The new orientation has its own content budget: build full-size and
        // let the deferred fit check apply that orientation's shrink scale.
        _configContentScale = 1f;
        _configFitRebuildChain = 0;
        RebuildPlayConfigPanel();
    }

    /// <summary>Tear down and rebuild the play-config panel in place (same
    /// tree index, visibility, and page), persisting roster selections through
    /// the GameSettings arrays. Shared by the orientation-flip path and the
    /// content-fit rebuild.</summary>
    private void RebuildPlayConfigPanel()
    {
        if (_playConfigPanel == null) return;
        PersistRosterSelections();
        bool wasVisible = _playConfigPanel.Visible;

        Control old = _playConfigPanel;
        int treeIndex = old.GetIndex();
        old.Visible = false;
        old.QueueFree();

        _playConfigPanel = BuildPlayConfigPanel();
        AddChild(_playConfigPanel);
        MoveChild(_playConfigPanel, treeIndex);
        _playConfigPanel.Visible = wasVisible;
        // _playConfigPage persists across the rebuild; restore the matching page
        // visibility and re-render the thumbnail if the map page is showing.
        ShowCurrentPlayConfigPage();
        RefreshThumbnail();
    }

    private static void ScaleToFit(Control panel, Vector2 designSize, Vector2 viewport)
    {
        const float margin = UiMetrics.ViewportMarginPx;
        float scale = PanelFitMath.ScaleToFit(designSize.X, designSize.Y,
            viewport.X - margin, viewport.Y - margin);
        panel.PivotOffset = designSize * 0.5f;
        panel.Scale = new Vector2(scale, scale);
    }

    private Control BuildLandingPanel()
    {
        Vector2 landingViewport = GetViewportRect().Size;
        _landingOrientation = ScreenLayout.Resolve(landingViewport.X, landingViewport.Y);
        if (_landingOrientation == ScreenOrientation.Landscape)
        {
            return BuildLandingPanelLandscape();
        }
        // Portrait: the original fixed-size button-stack panel below.
        _landingSurface = null;

        const float panelW = 520f;
        // Button-stack layout: a 64px button plus a 16px gap per slot,
        // starting at y=140. Hoisted above panelH so the panel height can be
        // derived from the count of buttons actually rendered.
        const float buttonH = 64f;
        const float buttonGap = 16f;
        const float firstButtonY = 140f;

        // The stack is Start Game, Resume, Achievements, Play Tutorial, Load,
        // Map Editor, Settings, and Exit (the Campaign ladder is reached
        // through the Start Game chooser; the Tutorial Builder entry lives in
        // the debug-only cheat menu). On mobile the Exit button is suppressed
        // (Apple HIG / Google Play guidance), so the panel reclaims its slot —
        // height is derived below from the buttons actually placed rather than
        // a hardcoded count, otherwise ScaleToFit centers against a phantom
        // slot and leaves dead space at the bottom.
        bool exitSuppressed = OS.HasFeature("mobile");
        const float bottomMargin = 56f; // matches the desktop design (820 - 764)
        // Center-anchored so Godot re-solves the position on every window
        // resize (matches ModalChrome.BuildCenteredPanel). Children below
        // are laid out in the panel's local space against the fixed
        // panelW/panelH, so only the panel's screen position tracks resize.
        var panel = new Panel
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -panelW * 0.5f, OffsetRight = panelW * 0.5f,
            // Vertical offsets are set once the button run below has settled
            // the height.
            GrowHorizontal = GrowDirection.Both,
            GrowVertical = GrowDirection.Both,
        };
        Log.Trace(Log.LogCategory.Render, "MainMenu: built landing panel (center-anchored).");

        var title = new Label
        {
            Text = Strings.Get(StringKeys.MenuWordmark),
            HorizontalAlignment = HorizontalAlignment.Center,
            Position = new Vector2(0, 36),
            Size = new Vector2(panelW, 68),
        };
        title.AddThemeFontOverride("font", SerifFont);
        title.AddThemeFontSizeOverride("font_size", 56);
        panel.AddChild(title);

        // Decorative gold rule under the wordmark — the redesign's
        // "thin gold horizontal" that separates brand from action.
        var goldRule = new ColorRect
        {
            Color = UiPalette.GoldDim,
            Position = new Vector2(panelW * 0.5f - 110f, 110f),
            Size = new Vector2(220f, 1f),
        };
        panel.AddChild(goldRule);

        const float buttonInset = 80f;
        const float buttonW = panelW - buttonInset * 2f;

        // Single ListSlots() call shared between Resume (needs the autosave
        // entry specifically) and Load Game (needs any slot) so we don't
        // walk the saves directory twice on every panel build.
        System.Collections.Generic.IReadOnlyList<SaveSlotInfo> slots = _saveStore.ListSlots();

        // Every entry is the same button in the next slot down, so placement
        // runs off a counter rather than a literal multiplier per button —
        // the count the panel height is derived from can't drift from the
        // buttons actually added. Plain Buttons, not brass: brass marks
        // terminal commit actions (Start Game in setup, Resume in Pause),
        // not menu navigation.
        int slot = 0;
        Button Place(string label, System.Action onPressed)
        {
            var button = new Button { Text = label };
            button.AddThemeFontSizeOverride("font_size", 26);
            button.Position = new Vector2(
                buttonInset, firstButtonY + (buttonH + buttonGap) * slot);
            button.Size = new Vector2(buttonW, buttonH);
            button.Pressed += onPressed;
            AudioBus.AttachClick(button);
            panel.AddChild(button);
            slot++;
            return button;
        }

        // Start Game leads — the primary action, and the chooser behind it
        // holds every way into a game (Campaign included). Resume follows so
        // a returning player still meets the one-click path early; new
        // players see it disabled and fall to Start Game above.
        _landingPlayButton = Place(Strings.Get(StringKeys.MenuPlayGame), OnPlayPressed);

        _landingResumeButton = Place(Strings.Get(StringKeys.MenuResume), OnResumePressed);
        _landingResumeButton.Disabled = PickResumeTarget(slots) == null;

        // Achievements: the earned/unearned record, the cross-session
        // progression surface that stays on the landing page.
        Place(Strings.Get(StringKeys.MenuAchievements), OnAchievementsPressed);

        // The end-user-facing tutorial entry point (the authoring tool
        // lives in the debug-only cheat menu).
        Place(Strings.Get(StringKeys.MenuPlayTutorial), OnPlayTutorialPressed);

        _landingLoadButton = Place(Strings.Get(StringKeys.MenuLoadGame), OnLoadPressed);
        // Disable when no saves exist so the user gets immediate visual
        // feedback rather than an empty popup.
        _landingLoadButton.Disabled = slots.Count == 0;

        Place(Strings.Get(StringKeys.MenuMapEditor), OnMapEditorPressed);
        Place(Strings.Get(StringKeys.MenuSettings), OnSettingsPressed);

        // Exit suppressed on mobile (Apple HIG / Google Play); desktop only.
        if (!exitSuppressed)
        {
            Place(Strings.Get(StringKeys.MenuExit), OnExitPressed);
            Log.Info(Log.LogCategory.Render, "MainMenu: Exit button rendered (desktop build).");
        }
        else
        {
            Log.Info(Log.LogCategory.Render, "MainMenu: Exit button suppressed (mobile build).");
        }

        float panelH = firstButtonY + (buttonH + buttonGap) * (slot - 1)
                       + buttonH + bottomMargin;
        panel.OffsetTop = -panelH * 0.5f;
        panel.OffsetBottom = panelH * 0.5f;
        Log.Info(Log.LogCategory.Render,
            $"MainMenu: landing panel sized for {slot} buttons "
            + $"(panelH={panelH}, exitSuppressed={exitSuppressed}).");

        _landingDesignSize = new Vector2(panelW, panelH);
        return panel;
    }

    /// <summary>"Split hero" landscape landing: a wordmark + version
    /// rail on the left, a full-width Play Game over a 2-column action grid on
    /// the right, filling the safe rect instead of downscaling the portrait
    /// button stack. Exit (desktop only) is a full-width button below the grid.</summary>
    private Control BuildLandingPanelLandscape()
    {
        PanelContainer surface = LandscapeMenuChrome.Build();
        _landingSurface = surface;

        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", 20);
        surface.AddChild(hbox);

        // Left rail: wordmark + gold underline vertically centered, version
        // string pinned to the bottom.
        var leftCol = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(300, 0),
            SizeFlagsVertical = Control.SizeFlags.Fill,
        };
        leftCol.AddThemeConstantOverride("separation", 6);
        leftCol.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        // Single-line wordmark, centered in the rail, at the portrait font size.
        var wordmark = new Label { Text = Strings.Get(StringKeys.MenuWordmark), HorizontalAlignment = HorizontalAlignment.Center };
        wordmark.AddThemeFontOverride("font", SerifFont);
        wordmark.AddThemeFontSizeOverride("font_size", 56);
        leftCol.AddChild(wordmark);
        // Gold underline — extended and centered beneath the wordmark.
        leftCol.AddChild(new ColorRect
        {
            Color = UiPalette.Gold,
            CustomMinimumSize = new Vector2(220, 3),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
        });
        leftCol.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        var version = new Label { Text = AppVersion.Display };
        version.AddThemeFontSizeOverride("font_size", 15);
        version.AddThemeColorOverride("font_color", UiPalette.InkMute);
        leftCol.AddChild(version);
        hbox.AddChild(leftCol);

        // Hairline divider between the rail and the action column.
        hbox.AddChild(new ColorRect
        {
            Color = UiPalette.LineSoft,
            CustomMinimumSize = new Vector2(1, 0),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        });

        var rightCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.Fill,
        };
        rightCol.AddThemeConstantOverride("separation", 11);
        hbox.AddChild(rightCol);

        // Start Game is a full-width button above the grid — the primary
        // action, and the chooser behind it holds every way into a game
        // (Campaign included). The six remaining entries fill three even
        // rows of two, so no cell is left ragged.
        _landingPlayButton = MakeLandingButton(
            Strings.Get(StringKeys.MenuPlayGame), OnPlayPressed, 26);
        _landingPlayButton.CustomMinimumSize = new Vector2(0, 52);
        rightCol.AddChild(_landingPlayButton);

        var grid = new GridContainer
        {
            Columns = 2,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        grid.AddThemeConstantOverride("h_separation", 11);
        grid.AddThemeConstantOverride("v_separation", 11);
        rightCol.AddChild(grid);

        // One ListSlots() call drives both Resume (needs the autosave entry)
        // and Load Game (needs any slot), matching the portrait build.
        System.Collections.Generic.IReadOnlyList<SaveSlotInfo> slots = _saveStore.ListSlots();

        // Reading order matches the portrait stack, row by row:
        //   Resume  | Achievements
        //   Tutorial| Load Game
        //   Editor  | Settings
        // Resume / Load render disabled but keep their grid slots so the grid
        // never reflows when a save exists (design handoff).
        _landingResumeButton = MakeGridButton(Strings.Get(StringKeys.MenuResume), OnResumePressed);
        _landingResumeButton.Disabled = PickResumeTarget(slots) == null;
        grid.AddChild(_landingResumeButton);
        grid.AddChild(MakeGridButton(Strings.Get(StringKeys.MenuAchievements), OnAchievementsPressed));
        grid.AddChild(MakeGridButton(Strings.Get(StringKeys.MenuPlayTutorial), OnPlayTutorialPressed));
        _landingLoadButton = MakeGridButton(Strings.Get(StringKeys.MenuLoadGame), OnLoadPressed);
        _landingLoadButton.Disabled = slots.Count == 0;
        grid.AddChild(_landingLoadButton);
        grid.AddChild(MakeGridButton(Strings.Get(StringKeys.MenuMapEditor), OnMapEditorPressed));
        grid.AddChild(MakeGridButton(Strings.Get(StringKeys.MenuSettings), OnSettingsPressed));

        // Exit is suppressed on mobile (Apple HIG / Google Play); desktop gets
        // a full-width Exit below the grid.
        bool exitSuppressed = OS.HasFeature("mobile");
        if (!exitSuppressed)
        {
            Button exitButton = MakeLandingButton(Strings.Get(StringKeys.MenuExit), OnExitPressed, 26);
            exitButton.CustomMinimumSize = new Vector2(0, 52);
            rightCol.AddChild(exitButton);
        }

        LandscapeMenuChrome.ApplyLayout(surface, GetViewportRect().Size, SafeArea.Current);
        Log.Info(Log.LogCategory.Render,
            $"MainMenu: landing built (Landscape split-hero, cells={grid.GetChildCount()}, "
            + $"exitSuppressed={exitSuppressed})");
        return surface;
    }

    /// <summary>Full-width landing action button (Play Game / Exit).</summary>
    private static Button MakeLandingButton(string text, System.Action onPressed, int fontSize)
    {
        var button = new Button
        {
            Text = text,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.Pressed += onPressed;
        AudioBus.AttachClick(button);
        return button;
    }

    /// <summary>Grid action button that expands to fill its cell.</summary>
    private static Button MakeGridButton(string text, System.Action onPressed)
    {
        var button = new Button
        {
            Text = text,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        button.AddThemeFontSizeOverride("font_size", 24);
        button.Pressed += onPressed;
        AudioBus.AttachClick(button);
        return button;
    }

    private Control BuildPlayConfigPanel()
    {
        Vector2 viewportSize = GetViewportRect().Size;
        _playConfigOrientation = ScreenLayout.Resolve(viewportSize.X, viewportSize.Y);
        if (_playConfigOrientation == ScreenOrientation.Landscape)
        {
            return BuildPlayConfigPanelLandscape();
        }
        // Portrait: the SAME fill-to-viewport-up-to-a-cap surface the landscape
        // New Game uses, but with the cap transposed (tall, not wide). The pages
        // are container-based and fill the surface, so on a phone the panel uses
        // the full long edge instead of being uniformly ScaleToFit-shrunk (which
        // left vertical space unused and made portrait smaller than landscape).
        PanelContainer surface = LandscapeMenuChrome.Build();
        _playConfigSurface = surface;

        _playerPageContent = BuildPortraitPlayerPage();
        _mapPageContent = BuildPortraitMapPage();
        MountPagedContent(surface);

        ShowCurrentPlayConfigPage();
        ApplyPlayConfigLayout();
        Log.Debug(Log.LogCategory.Render,
            "MainMenu: play-config built (Portrait, paged setup, fill surface)");
        return surface;
    }

    // Portrait New Game surface cap — the 90° transpose of the landscape cap
    // (LandscapeMenuChrome 920×520), so the dialog keeps a consistent footprint
    // across an orientation flip and fills the long edge on a phone.
    private const float PortraitMaxW = 520f;
    private const float PortraitMaxH = 920f;

    /// <summary>Size + center the play-config surface, filling the safe area up
    /// to the orientation-appropriate cap. The single sizing path shared by
    /// <see cref="FitPanels"/> and the safe-area hook so they can't drift.</summary>
    private void ApplyPlayConfigLayout()
    {
        if (_playConfigSurface == null) return;
        Vector2 vp = GetViewportRect().Size;
        bool portrait = ScreenLayout.Resolve(vp.X, vp.Y) == ScreenOrientation.Portrait;
        (_, float surfaceH) = LandscapeMenuChrome.ApplyLayout(_playConfigSurface, vp, SafeArea.Current,
            maxW: portrait ? PortraitMaxW : LandscapeMenuChrome.MaxWidth,
            maxH: portrait ? PortraitMaxH : LandscapeMenuChrome.MaxHeight);
        // Deferred so the container sort has run: dump resolved geometry and
        // re-check that the page content still fits the surface interior at
        // the current content scale.
        Callable.From(() =>
        {
            LayoutDump.Dump(_playConfigSurface, "play-config");
            CheckPlayConfigContentFit(surfaceH);
        }).CallDeferred();
    }

    /// <summary>Content-fit check: measure both pages' minimum height against
    /// the surface interior and rebuild the panel at the quantized shrink scale
    /// when it changes, so every control (especially the bottom nav) stays on
    /// screen on small safe areas instead of clipping below the surface.</summary>
    private void CheckPlayConfigContentFit(float surfaceH)
    {
        if (_playConfigSurface == null || !IsInstanceValid(_playConfigSurface)) return;
        // Mid-swipe the pages carry slide offsets; skip and let the next
        // layout event re-check.
        if (_configTransitioning) return;
        if (_playerPageContent == null || _mapPageContent == null) return;
        float interiorH = surfaceH - 2f * LandscapeMenuChrome.ContentPadding;
        // Both pages share the clip, so the taller one sets the budget
        // (minimum size is measurable on the hidden page too).
        float measuredH = Mathf.Max(
            _playerPageContent.GetCombinedMinimumSize().Y,
            _mapPageContent.GetCombinedMinimumSize().Y);
        float target = PanelFitMath.ContentShrinkScale(measuredH, _configContentScale, interiorH);
        if (Mathf.IsEqualApprox(target, _configContentScale))
        {
            _configFitRebuildChain = 0;
            Log.Debug(Log.LogCategory.Render,
                $"MainMenu: play-config fit — interiorH={interiorH:0} measuredH={measuredH:0} "
                + $"scale={_configContentScale:0.00} (stable)");
            return;
        }
        if (_configFitRebuildChain >= 3)
        {
            Log.Warn(Log.LogCategory.Render,
                "MainMenu: play-config fit did not converge after 3 rebuilds "
                + $"(scale={_configContentScale:0.00} target={target:0.00}); keeping current scale");
            return;
        }
        _configFitRebuildChain++;
        Log.Debug(Log.LogCategory.Render,
            $"MainMenu: play-config fit — interiorH={interiorH:0} measuredH={measuredH:0} "
            + $"scale={_configContentScale:0.00} target={target:0.00} → rebuild");
        _configContentScale = target;
        RebuildPlayConfigPanel();
    }

    /// <summary>Scale a play-config metric (min heights, widths, separations)
    /// by the content scale — floored so the scaled parts never sum past the
    /// budget the fit check computed.</summary>
    private int Sc(int v) => Mathf.Max(1, Mathf.FloorToInt(v * _configContentScale));

    /// <summary>Scale a play-config font size, floored at 12pt for legibility.
    /// Apply to an OptionButton's face AND its <c>GetPopup()</c> so the button
    /// and its open item list never diverge.</summary>
    private int ScFont(int v) => Mathf.Max(12, Mathf.RoundToInt(v * _configContentScale));

    /// <summary>Centered "New Game" wordmark + gold rule at the top of a portrait
    /// page.</summary>
    private void AddPortraitHeader(BoxContainer page)
    {
        var title = new Label { Text = Strings.Get(StringKeys.MenuNewGame), HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontOverride("font", SerifFont);
        title.AddThemeFontSizeOverride("font_size", ScFont(40));
        page.AddChild(title);
        page.AddChild(new ColorRect
        {
            Color = UiPalette.GoldDim,
            CustomMinimumSize = new Vector2(0, 1),
            SizeFlagsHorizontal = Control.SizeFlags.Fill,
        });
    }

    /// <summary>Portrait player-setup page (fills the surface): six two-line
    /// player blocks (swatch + name, then the Type / Difficulty dropdowns
    /// side-by-side below), a spacer, then Back (→ landing) / Next (→ map setup)
    /// at the bottom. Stacked-by-line so the dropdowns get the full (narrow)
    /// portrait width and the six players fit the height without scrolling.</summary>
    private Control BuildPortraitPlayerPage()
    {
        var col = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.Fill };
        col.AddThemeConstantOverride("separation", Sc(8));
        AddPortraitHeader(col);

        // Game mode row above the roster — part of game setup,
        // shared with the map editor's new-map flow.
        col.AddChild(MakePortraitFieldRow(Strings.Get(StringKeys.MenuGameMode), ConfigureGameModeDropdown()));

        var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", Sc(12));
        for (int i = 0; i < GameSettings.PlayerConfig.Length; i++)
            list.AddChild(MakePortraitPlayerBlock(i));
        col.AddChild(list);

        col.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });

        var nav = new HBoxContainer();
        nav.AddThemeConstantOverride("separation", Sc(12));
        nav.AddChild(MakeLandscapeNavButton(Strings.Get(StringKeys.MenuBack), OnBackPressed));
        _playerNextButton = MakeLandscapeNavButton(Strings.Get(StringKeys.MenuNext), OnPlayerPageForward);
        nav.AddChild(_playerNextButton);
        col.AddChild(nav);
        RefreshPlayerNextGating();
        ApplyGameModeRoleLock();
        return col;
    }

    /// <summary>One portrait player block: swatch + name on the first line, the
    /// role and difficulty dropdowns side-by-side on the second (each filling
    /// half the row — wide enough at portrait width, unlike a single side-by-side
    /// row with the swatch/name competing for space). Computer slots lock
    /// difficulty to Soldier.</summary>
    private Control MakePortraitPlayerBlock(int slot)
    {
        (string name, string hex) = GameSettings.PlayerConfig[slot];
        var block = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        block.AddThemeConstantOverride("separation", Sc(4));

        var idRow = new HBoxContainer();
        idRow.AddThemeConstantOverride("separation", Sc(10));
        idRow.AddChild(new ColorRect
        {
            Color = new Color(hex),
            CustomMinimumSize = new Vector2(Sc(22), Sc(22)),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        });
        var nameLabel = new Label { Text = name, VerticalAlignment = VerticalAlignment.Center };
        nameLabel.AddThemeFontSizeOverride("font_size", ScFont(22));
        idRow.AddChild(nameLabel);
        block.AddChild(idRow);

        var ctrlRow = new HBoxContainer();
        ctrlRow.AddThemeConstantOverride("separation", Sc(10));
        OptionButton role = ConfigureRoleDropdown(slot);
        role.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        role.CustomMinimumSize = new Vector2(0, Sc(40));
        ctrlRow.AddChild(role);
        OptionButton difficulty = ConfigureDifficultyDropdown(slot);
        difficulty.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        difficulty.CustomMinimumSize = new Vector2(0, Sc(40));
        ctrlRow.AddChild(difficulty);
        block.AddChild(ctrlRow);

        ApplyDifficultyLock(slot);
        return block;
    }

    /// <summary>A labeled control row — fixed-width caption then the control
    /// filling the rest (portrait Type / Difficulty / Map rows).</summary>
    private HBoxContainer MakePortraitFieldRow(string label, Control field)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", Sc(10));
        Label caption = MakeRailLabel(label);
        caption.CustomMinimumSize = new Vector2(Sc(108), 0);
        caption.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(caption);
        field.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        field.CustomMinimumSize = new Vector2(0, Sc(44));
        row.AddChild(field);
        return row;
    }

    /// <summary>Portrait map-setup page (fills the surface): map selector, seed +
    /// re-roll, the live thumbnail (expands), and Back / Start at the bottom.</summary>
    private Control BuildPortraitMapPage()
    {
        var col = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.Fill };
        col.AddThemeConstantOverride("separation", Sc(10));
        AddPortraitHeader(col);

        // Procedural-only map page: loading a saved starting map is its own
        // branch off the New Game source chooser, so the map page is just
        // a re-rollable preview.

        // Wide re-roll die + "?" map-gen options on one row above the preview.
        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", Sc(10));
        _rerollButton = MakeRerollButton();
        _rerollButton.CustomMinimumSize = new Vector2(Sc(44), Sc(44));
        _rerollButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        seedRow.AddChild(_rerollButton);
        // "?" opens the shared Map Generation options panel.
        seedRow.AddChild(MakeMapGenSettingsButton());
        col.AddChild(seedRow);

        // Live board thumbnail — expands to fill the mid-page space.
        _thumbnail = BuildThumbnail();
        _thumbnail.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _thumbnail.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        col.AddChild(_thumbnail);

        var nav = new HBoxContainer();
        nav.AddThemeConstantOverride("separation", Sc(12));
        nav.AddChild(MakeLandscapeNavButton(Strings.Get(StringKeys.MenuBack), GoToPlayerPage));
        _startButton = MakeLandscapeNavButton(Strings.Get(StringKeys.MenuStartGame), OnStartPressed);
        nav.AddChild(_startButton);
        col.AddChild(nav);
        return col;
    }

    // --- Shared play-config control factories (portrait + landscape) ---
    // Each configures the control + wiring (items, selection, events) and
    // stores it in its field; the caller positions / parents it.

    /// <summary>Game-mode selector (Freeform / Rising Tides) for the
    /// player-setup page. Items are keyed by the <see cref="GameMode"/> int so
    /// selection round-trips through <see cref="GameSettings.Mode"/>; writes the
    /// choice live. Shared by the new-game and map-editor new-map flows.</summary>
    private OptionButton ConfigureGameModeDropdown()
    {
        var dropdown = new OptionButton();
        dropdown.AddThemeFontSizeOverride("font_size", ScFont(21));
        dropdown.GetPopup().AddThemeFontSizeOverride("font_size", ScFont(21));
        dropdown.AddItem(Strings.Get(StringKeys.ModeFreeform), (int)GameMode.Freeform);
        dropdown.AddItem(Strings.Get(StringKeys.ModeRisingTides), (int)GameMode.RisingTides);
        dropdown.AddItem(Strings.Get(StringKeys.ModeFogOfWar), (int)GameMode.FogOfWar);
        dropdown.AddItem(Strings.Get(StringKeys.ModeVikingRaiders), (int)GameMode.VikingRaiders);
        UiDropdown.SelectItemById(dropdown, (int)GameSettings.Mode);
        dropdown.ItemSelected += _ =>
        {
            GameSettings.Mode = (GameMode)dropdown.GetSelectedId();
            Log.Debug(Log.LogCategory.Input, $"MainMenu: game mode → {GameSettings.Mode}");
            // Fog Of War forces exactly one human (red) and restricts the other
            // slots to Computer/None; the lock is reapplied here so flipping
            // the mode reshapes the roster.
            ApplyGameModeRoleLock();
        };
        _gameModeButton = dropdown;
        return dropdown;
    }

    private OptionButton ConfigureRoleDropdown(int slot)
    {
        var dropdown = new OptionButton();
        dropdown.AddThemeFontSizeOverride("font_size", ScFont(21));
        // The button face and its drop-down popup are themed separately;
        // without this the expanded item list renders at the tiny default size.
        dropdown.GetPopup().AddThemeFontSizeOverride("font_size", ScFont(21));
        dropdown.AddItem(Strings.Get(StringKeys.PlayerKindHuman), HumanId);
        dropdown.AddItem(Strings.Get(StringKeys.PlayerKindComputer), ComputerId);
        dropdown.AddItem(Strings.Get(StringKeys.PlayerKindNone), NoneId);
        PlayerKind currentKind = slot < GameSettings.PlayerKinds.Length
            ? GameSettings.PlayerKinds[slot]
            : PlayerKind.Computer;
        UiDropdown.SelectItemById(dropdown, RoleIdForKind(currentKind));
        _roleButtons[slot] = dropdown;
        // Lock the difficulty dropdown for non-Human rows, and re-gate the
        // forward (Next) button whenever the active-player count can change.
        dropdown.ItemSelected += _ =>
        {
            ApplyDifficultyLock(slot);
            RefreshPlayerNextGating();
        };
        return dropdown;
    }

    private OptionButton ConfigureDifficultyDropdown(int slot)
    {
        var dropdown = new OptionButton();
        dropdown.AddThemeFontSizeOverride("font_size", ScFont(21));
        dropdown.GetPopup().AddThemeFontSizeOverride("font_size", ScFont(21));
        dropdown.AddItem(Strings.Get(StringKeys.UnitRecruit), (int)Difficulty.Recruit);
        dropdown.AddItem(Strings.Get(StringKeys.UnitSoldier), (int)Difficulty.Soldier);
        dropdown.AddItem(Strings.Get(StringKeys.UnitCaptain), (int)Difficulty.Captain);
        dropdown.AddItem(Strings.Get(StringKeys.UnitCommander), (int)Difficulty.Commander);
        // Initialize from GameSettings (mirrors the kind dropdown) so loaded
        // saves / Play Again round-trip per-slot levels.
        Difficulty currentDifficulty = slot < GameSettings.Difficulties.Length
            ? GameSettings.Difficulties[slot]
            : Difficulty.Soldier;
        UiDropdown.SelectItemById(dropdown, (int)currentDifficulty);
        _difficultyButtons[slot] = dropdown;
        return dropdown;
    }

    /// <summary>The "?" glyph that opens the shared Map Generation options panel.
    /// Sits beside the seed re-roll die; same button/panel as
    /// the map editor's.</summary>
    private HudIconButton MakeMapGenSettingsButton() =>
        MapGenSettingsPanel.MakeOpenButton(() => _mapGenSettingsPanel?.Open(), size: Sc(44));

    /// <summary>"Config rail + player list" landscape New Game: a
    /// fixed left rail (title, map, seed, Start, Back) beside a scrolling player
    /// list (swatch | name | Type | Difficulty per row), filling a centered,
    /// size-capped surface instead of the portrait stack.</summary>
    private Control BuildPlayConfigPanelLandscape()
    {
        PanelContainer surface = LandscapeMenuChrome.Build();
        _playConfigSurface = surface;

        // Both pages fill the surface via the paged-content clip;
        // ShowCurrentPlayConfigPage toggles which is visible.
        _playerPageContent = BuildLandscapePlayerPage();
        _mapPageContent = BuildLandscapeMapPage();
        MountPagedContent(surface);

        ShowCurrentPlayConfigPage();
        ApplyPlayConfigLayout();
        Log.Debug(Log.LogCategory.Render, "MainMenu: play-config built (Landscape, paged player/map setup)");
        return surface;
    }

    /// <summary>Landscape title + gold underline at the top of a page.</summary>
    private void AddLandscapeHeader(BoxContainer page)
    {
        var title = new Label { Text = Strings.Get(StringKeys.MenuNewGame), HorizontalAlignment = HorizontalAlignment.Left };
        title.AddThemeFontOverride("font", SerifFont);
        title.AddThemeFontSizeOverride("font_size", ScFont(38));
        page.AddChild(title);
        page.AddChild(new ColorRect
        {
            Color = UiPalette.Gold,
            CustomMinimumSize = new Vector2(Sc(90), 3),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
        });
    }

    /// <summary>Landscape player-setup page: the same rail + content split the
    /// map page (and the original single-panel layout) use — a fixed left rail
    /// holding the title and Next / Back, beside the full-height player list.
    /// The nav lives in the rail rather than stacked above/below the list, so
    /// the list keeps the whole surface height; the shrink-to-fit content
    /// scale keeps all six rows inside it on small safe areas.</summary>
    private Control BuildLandscapePlayerPage()
    {
        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", Sc(20));

        var rail = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(Sc(262), 0),
            SizeFlagsVertical = Control.SizeFlags.Fill,
        };
        rail.AddThemeConstantOverride("separation", Sc(8));
        hbox.AddChild(rail);

        AddLandscapeHeader(rail);
        // Game mode — part of game setup, shared with the map
        // editor's new-map flow.
        rail.AddChild(MakeRailLabel(Strings.Get(StringKeys.MenuGameMode)));
        OptionButton modeDropdown = ConfigureGameModeDropdown();
        modeDropdown.CustomMinimumSize = new Vector2(0, Sc(40));
        rail.AddChild(modeDropdown);
        rail.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        // Back above the forward action (Next) in the vertical rail.
        rail.AddChild(MakeLandscapeNavButton(Strings.Get(StringKeys.MenuBack), OnBackPressed));
        _playerNextButton = MakeLandscapeNavButton(Strings.Get(StringKeys.MenuNext), OnPlayerPageForward);
        rail.AddChild(_playerNextButton);

        hbox.AddChild(new ColorRect
        {
            Color = UiPalette.LineSoft,
            CustomMinimumSize = new Vector2(1, 0),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        });

        var rightCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.Fill,
        };
        rightCol.AddThemeConstantOverride("separation", Sc(6));
        hbox.AddChild(rightCol);

        rightCol.AddChild(MakePlayerColumnHeader());
        // No ScrollContainer: the six Sc(40)px rows always fit because the
        // shrink-to-fit content scale resizes them to the surface interior.
        var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", Sc(4));
        rightCol.AddChild(list);
        for (int i = 0; i < GameSettings.PlayerConfig.Length; i++)
        {
            list.AddChild(MakePlayerRow(i));
        }
        // Gate Next only after every role dropdown exists (the rail — and its
        // Next button — is built above before the rows, so _roleButtons are
        // still null at that point).
        RefreshPlayerNextGating();
        ApplyGameModeRoleLock();
        return hbox;
    }

    /// <summary>Landscape map-setup page: a left rail (map selector, seed +
    /// re-roll, Back / Start) beside a large live board thumbnail.</summary>
    private Control BuildLandscapeMapPage()
    {
        var hbox = new HBoxContainer();
        hbox.AddThemeConstantOverride("separation", Sc(20));

        // Narrow rail (shifted left, controls compressed horizontally) so the
        // thumbnail gets most of the surface width — closer to the portrait
        // preview's size.
        var rail = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(Sc(190), 0),
            SizeFlagsVertical = Control.SizeFlags.Fill,
        };
        rail.AddThemeConstantOverride("separation", Sc(8));
        hbox.AddChild(rail);

        AddLandscapeHeader(rail);

        // Procedural-only map page: saved-map loading is its own branch off the
        // New Game source chooser, so no map selector here — just a
        // re-rollable preview.

        // Wide re-roll die + "?" map-gen options on one row.
        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", Sc(6));
        _rerollButton = MakeRerollButton();
        _rerollButton.CustomMinimumSize = new Vector2(Sc(44), Sc(44));
        _rerollButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        seedRow.AddChild(_rerollButton);
        // "?" opens the shared Map Generation options panel.
        seedRow.AddChild(MakeMapGenSettingsButton());
        rail.AddChild(seedRow);

        rail.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });

        // Back above the forward action (Start Game) in the vertical rail.
        rail.AddChild(MakeLandscapeNavButton(Strings.Get(StringKeys.MenuBack), GoToPlayerPage));

        _startButton = new Button { Text = Strings.Get(StringKeys.MenuStartGame), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _startButton.AddThemeFontSizeOverride("font_size", ScFont(27));
        _startButton.CustomMinimumSize = new Vector2(0, Sc(54));
        _startButton.Pressed += OnStartPressed;
        AudioBus.AttachClick(_startButton);
        rail.AddChild(_startButton);

        // Hairline divider between the rail and the thumbnail.
        hbox.AddChild(new ColorRect
        {
            Color = UiPalette.LineSoft,
            CustomMinimumSize = new Vector2(1, 0),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        });

        _thumbnail = BuildThumbnail();
        _thumbnail.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _thumbnail.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        hbox.AddChild(_thumbnail);
        return hbox;
    }

    private Button MakeLandscapeNavButton(string text, System.Action onPressed)
    {
        var button = new Button { Text = text, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        button.AddThemeFontSizeOverride("font_size", ScFont(24));
        button.CustomMinimumSize = new Vector2(0, Sc(48));
        button.Pressed += onPressed;
        AudioBus.AttachClick(button);
        return button;
    }

    /// <summary>One landscape player row: swatch | name | Type | Difficulty.</summary>
    private HBoxContainer MakePlayerRow(int slot)
    {
        (string name, string hex) = GameSettings.PlayerConfig[slot];
        // The shrink-to-fit content scale sizes the row so all six fit the
        // short phone-landscape surface without a scrollbar.
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, Sc(40)) };
        row.AddThemeConstantOverride("separation", Sc(10));

        row.AddChild(new ColorRect
        {
            Color = new Color(hex),
            CustomMinimumSize = new Vector2(Sc(22), Sc(22)),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        });
        var nameLabel = new Label
        {
            Text = name,
            CustomMinimumSize = new Vector2(Sc(82), 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        nameLabel.AddThemeFontSizeOverride("font_size", ScFont(22));
        row.AddChild(nameLabel);

        OptionButton role = ConfigureRoleDropdown(slot);
        role.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(role);
        OptionButton difficulty = ConfigureDifficultyDropdown(slot);
        difficulty.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(difficulty);

        ApplyDifficultyLock(slot);
        return row;
    }

    /// <summary>Header row for the landscape player list — spacers matching the
    /// swatch + name columns, then TYPE / DIFFICULTY over the dropdown columns.</summary>
    private HBoxContainer MakePlayerColumnHeader()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", Sc(10));
        row.AddChild(new Control { CustomMinimumSize = new Vector2(Sc(22), 0) });
        row.AddChild(new Control { CustomMinimumSize = new Vector2(Sc(82), 0) });
        Label type = MakeRailLabel(Strings.Get(StringKeys.MenuType));
        type.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(type);
        Label difficulty = MakeRailLabel(Strings.Get(StringKeys.MenuDifficulty));
        difficulty.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(difficulty);
        return row;
    }

    /// <summary>Section label (Map / column headers) for the
    /// landscape config rail — title case, matching the portrait labels.</summary>
    private Label MakeRailLabel(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", ScFont(18));
        label.AddThemeColorOverride("font_color", UiPalette.InkSoft);
        return label;
    }


    /// <summary>Computer slots always play the Soldier baseline: while a
    /// row's kind is Computer its difficulty dropdown is pinned to Soldier
    /// and disabled. The reset sticks — flipping the row back to Human
    /// re-enables the dropdown at Soldier rather than restoring the old
    /// level.</summary>
    private void ApplyDifficultyLock(int slot)
    {
        OptionButton difficultyDropdown = _difficultyButtons[slot];
        // Only a Human slot picks its own difficulty; Computer pins to Soldier
        // and None has no difficulty at all — both disable the dropdown.
        bool isHuman = _roleButtons[slot].GetSelectedId() == HumanId;
        if (!isHuman && (Difficulty)difficultyDropdown.GetSelectedId() != Difficulty.Soldier)
        {
            UiDropdown.SelectItemById(difficultyDropdown, (int)Difficulty.Soldier);
            Log.Debug(Log.LogCategory.Input,
                $"MainMenu: {GameSettings.PlayerConfig[slot].Name} difficulty reset to "
                + "Soldier (non-Human slot)");
        }
        difficultyDropdown.Disabled = !isHuman;
    }

    /// <summary>Fog Of War demands exactly one human player — the fog
    /// projection follows the single human's sight. When that mode is
    /// selected, slot 0 (red) is forced to Human and its dropdown disabled
    /// (difficulty stays editable via <see cref="ApplyDifficultyLock"/>);
    /// the other slots stay editable between Computer and None, with the
    /// Human item grayed out (a slot currently on Human is forced to
    /// Computer). Any other mode re-enables the dropdowns and the Human
    /// items, restoring free roster editing. Driven off the shared
    /// <c>_roleButtons</c> array so it covers both the portrait and landscape
    /// player pages. Forced <see cref="UiDropdown.SelectItemById"/> does not raise
    /// <c>ItemSelected</c>, so this also persists the roster and re-gates Next.</summary>
    private void ApplyGameModeRoleLock()
    {
        // The fog one-human lock is a play-time constraint; the Tutorial
        // Builder purpose only uses kinds to pick which colors are in play
        // (all forced Human for hot-seat recording), so a fog tutorial may
        // use any roster size.
        bool fog = GameSettings.Mode == GameMode.FogOfWar
            && _playConfigPurpose != PlayConfigPurpose.TutorialBuilder;
        for (int slot = 0; slot < _roleButtons.Length; slot++)
        {
            OptionButton role = _roleButtons[slot];
            if (role == null) continue;
            if (fog && slot == 0 && role.GetSelectedId() != HumanId)
                UiDropdown.SelectItemById(role, HumanId);
            if (fog && slot != 0 && role.GetSelectedId() == HumanId)
                UiDropdown.SelectItemById(role, ComputerId);
            // Slot 0 is fully locked under fog; other slots stay editable but
            // with the Human item grayed out (exactly-one-human invariant).
            role.Disabled = fog && slot == 0;
            role.SetItemDisabled(role.GetItemIndex(HumanId), fog && slot != 0);
            ApplyDifficultyLock(slot);
        }
        if (fog)
        {
            PersistRosterSelections();
            RefreshPlayerNextGating();
            Log.Debug(Log.LogCategory.Input,
                "MainMenu: Fog Of War — slot 0 locked to Human; other slots Computer/None only");
        }
    }


    /// <summary>Build the campaign screen for the current orientation and
    /// wire its navigation. Hidden until <see cref="ShowCampaign"/>.</summary>
    private CampaignPanel BuildCampaignPanel()
    {
        Vector2 viewportSize = GetViewportRect().Size;
        _campaignOrientation = ScreenLayout.Resolve(viewportSize.X, viewportSize.Y);
        var panel = new CampaignPanel(_campaignOrientation, viewportSize) { Visible = false };
        panel.BackPressed += ShowLanding;
        panel.LevelTapped += OnCampaignLevelTapped;
        return panel;
    }

    private void OnCampaignPressed()
    {
        ShowCampaign();
    }

    private void ShowCampaign()
    {
        if (_landingPanel != null) _landingPanel.Visible = false;
        if (_playConfigPanel != null) _playConfigPanel.Visible = false;
        if (_calendarPanel != null) _calendarPanel.Visible = false;
        if (_campaignPanel != null)
        {
            _campaignPanel.Refresh();
            _campaignPanel.Visible = true;
        }
        Log.Info(Log.LogCategory.Campaign, "MainMenu: campaign screen opened");
    }

    /// <summary>Build the calendar screen for the current orientation and
    /// wire its navigation. Hidden until <see cref="ShowCalendar"/>.</summary>
    private CalendarPanel BuildCalendarPanel()
    {
        Vector2 viewportSize = GetViewportRect().Size;
        _calendarOrientation = ScreenLayout.Resolve(viewportSize.X, viewportSize.Y);
        var panel = new CalendarPanel(_calendarOrientation, viewportSize) { Visible = false };
        panel.BackPressed += ShowLanding;
        panel.DayTapped += OnCalendarDayTapped;
        return panel;
    }

    private void OnCalendarPressed()
    {
        ShowCalendar();
    }

    private void ShowCalendar()
    {
        if (_landingPanel != null) _landingPanel.Visible = false;
        if (_playConfigPanel != null) _playConfigPanel.Visible = false;
        if (_campaignPanel != null) _campaignPanel.Visible = false;
        if (_calendarPanel != null)
        {
            _calendarPanel.Refresh();
            _calendarPanel.Visible = true;
        }
        Log.Info(Log.LogCategory.Calendar, "MainMenu: calendar screen opened");
    }

    /// <summary>Tap on a calendar day: open the confirmation sheet (date,
    /// status, board preview) whose actions follow the day's stored attempt,
    /// exactly as <see cref="OnCampaignLevelTapped"/> does for a level.
    /// Swipes and the arrow keys step the sheet by day, never past today.</summary>
    private void OnCalendarDayTapped(System.DateOnly date)
    {
        System.DateOnly today = CalendarClock.Today();
        System.DateOnly shown = date;
        var states = new System.Collections.Generic.Dictionary<System.DateOnly, (CampaignAttemptKind Kind, bool CanReplay)>();
        MapInfoSheet sheet = CalendarConfirmSheet.Create(
            date, today,
            inputFor: target =>
            {
                var buttons = BuildCalendarSheetActions(target, out CampaignAttemptKind kind, out bool canReplay);
                states[target] = (kind, canReplay);
                LogCalendarSheetState(target, peek: target != shown, kind, canReplay);
                return new CalendarConfirmSheet.DayInput(buttons, kind);
            },
            canPage: () => _calendarRestartConfirm is not { IsOpen: true },
            stepped: (from, to, via) =>
            {
                shown = to;
                Log.Info(Log.LogCategory.Calendar,
                    $"[calendar] sheet date={CalendarDay.LabelFor(from)} -> " +
                    $"step {(to > from ? "next" : "prev")} via {via}");
                (CampaignAttemptKind kind, bool canReplay) = states[to];
                LogCalendarSheetState(to, peek: false, kind, canReplay);
            });
        _calendarSheet = sheet;
        sheet.Canceled += () =>
        {
            Log.Info(Log.LogCategory.Calendar,
                $"[calendar] sheet date={CalendarDay.LabelFor(System.DateOnly.FromDayNumber(sheet.PageIndex))} -> cancel");
            _calendarSheet = null;
            sheet.QueueFree();
        };
        AddChild(sheet);
        sheet.Open();
    }

    /// <summary>A day's sheet buttons, from its stored attempt.</summary>
    private System.Collections.Generic.IReadOnlyList<MapInfoSheet.SheetAction> BuildCalendarSheetActions(
        System.DateOnly date, out CampaignAttemptKind attemptKind, out bool canReplay)
    {
        string label = CalendarDay.LabelFor(date);
        LoadedSave? attempt = CalendarStore.LoadAttempt(date);
        CampaignAttemptKind kind = CampaignAttempts.Classify(attempt);
        attemptKind = kind;
        canReplay = attempt != null && CampaignAttempts.CanReplay(attempt);

        var buttons = new System.Collections.Generic.List<MapInfoSheet.SheetAction>();
        foreach (CampaignSheetAction action in CampaignSheetActions.For(kind, canReplay))
        {
            buttons.Add(action switch
            {
                CampaignSheetAction.Continue => new MapInfoSheet.SheetAction(
                    Strings.Get(StringKeys.HudButtonContinue),
                    () => ContinueCalendarAttempt(date, attempt!, watchReplay: false)),
                CampaignSheetAction.WatchReplay => new MapInfoSheet.SheetAction(
                    Strings.Get(StringKeys.HudButtonReplay),
                    () => ContinueCalendarAttempt(date, attempt!, watchReplay: true)),
                CampaignSheetAction.Restart => new MapInfoSheet.SheetAction(
                    Strings.Get(StringKeys.PauseRestart),
                    () => RestartCalendarDay(date, kind),
                    KeepOpen: CampaignSheetActions.RestartNeedsConfirm(kind)),
                _ => new MapInfoSheet.SheetAction(
                    Strings.Get(StringKeys.ButtonPlay),
                    () =>
                    {
                        Log.Info(Log.LogCategory.Calendar, $"[calendar] sheet date={label} -> play");
                        LaunchCalendarDay(date);
                    }),
            });
        }
        return buttons;
    }

    [System.Diagnostics.Conditional("FOUREXHEX_LOGGING")]
    private static void LogCalendarSheetState(
        System.DateOnly date, bool peek, CampaignAttemptKind kind, bool canReplay)
    {
        string line =
            $"[calendar] sheet date={CalendarDay.LabelFor(date)} state={kind} " +
            $"actions=[{string.Join(",", CampaignSheetActions.For(kind, canReplay))}] " +
            $"preview={(CampaignSheetActions.PreviewsAttempt(kind) ? "attempt" : "start")}";
        if (peek) Log.Debug(Log.LogCategory.Calendar, line + " (peek)");
        else Log.Info(Log.LogCategory.Calendar, line);
    }

    /// <summary>Open a stored calendar attempt: resume it (Continue) or play
    /// it back (Watch Replay). The save's own roster and seed drive the game;
    /// the date rides in the save, so <c>Main</c> restores it. No
    /// <see cref="GameSettings.AdoptRosterFrom"/>.</summary>
    private void ContinueCalendarAttempt(System.DateOnly date, LoadedSave attempt, bool watchReplay)
    {
        Log.Info(Log.LogCategory.Calendar,
            $"[calendar] sheet date={CalendarDay.LabelFor(date)} -> " +
            (watchReplay ? "replay" : "continue") +
            $" (turn {attempt.State.Turns.TurnNumber})");
        LoadRequest.Pending = attempt;
        LoadRequest.WatchReplay = watchReplay;
        GameSettings.MasterSeed = attempt.MasterSeed;
        GameSettings.CalendarDate = date;
        GameSettings.CampaignLevel = null;
        GetTree().ChangeSceneToFile("res://scenes/main.tscn");
    }

    /// <summary>Restart from the sheet: confirm first when it would discard a
    /// game in progress. The discard itself happens in <see cref="CalendarStore.PrepareLaunch"/>.</summary>
    private void RestartCalendarDay(System.DateOnly date, CampaignAttemptKind kind)
    {
        string label = CalendarDay.LabelFor(date);
        if (!CampaignSheetActions.RestartNeedsConfirm(kind))
        {
            Log.Info(Log.LogCategory.Calendar, $"[calendar] sheet date={label} -> restart");
            LaunchCalendarDay(date);
            return;
        }
        Log.Info(Log.LogCategory.Calendar, $"[calendar] sheet date={label} -> restart-confirm");
        var confirm = new ConfirmModal(
            Strings.Get(StringKeys.CalendarRestartTitle, ("date", CalendarSession.ShortDate(date))),
            Strings.Get(StringKeys.CalendarRestartBody),
            Strings.Get(StringKeys.PauseRestart));
        _calendarRestartConfirm = confirm;
        confirm.Confirmed += () =>
        {
            Log.Info(Log.LogCategory.Calendar, $"[calendar] restart date={label} confirmed");
            DismissCalendarRestartConfirm();
            _calendarSheet?.Close();
            LaunchCalendarDay(date);
        };
        confirm.Canceled += () =>
        {
            Log.Info(Log.LogCategory.Calendar, $"[calendar] restart date={label} cancelled -> sheet");
            DismissCalendarRestartConfirm();
        };
        AddChild(confirm);
        confirm.Open();
    }

    private void DismissCalendarRestartConfirm()
    {
        ConfirmModal? confirm = _calendarRestartConfirm;
        _calendarRestartConfirm = null;
        if (confirm == null) return;
        confirm.Close();
        confirm.QueueFree();
    }

    /// <summary>Launch a calendar day: <see cref="CalendarStore.PrepareLaunch"/>
    /// pins the seed, clears the campaign pointer, and marks the day underway.</summary>
    private void LaunchCalendarDay(System.DateOnly date)
    {
        CalendarStore.PrepareLaunch(date);
        GetTree().ChangeSceneToFile("res://scenes/main.tscn");
    }

    /// <summary>Tap on a campaign hex: open the confirmation sheet
    /// (level number, tier, current status, board preview) whose actions
    /// follow the level's stored attempt — Play (none), Continue + Restart
    /// (unfinished), Watch Replay + Restart (finished); see
    /// <see cref="CampaignSheetActions"/>. Swipes and the arrow keys step
    /// the sheet to the neighboring levels. A fresh modal per tap — the
    /// modal family builds its UI once in _Ready.</summary>
    private void OnCampaignLevelTapped(int level)
    {
        // The level whose page the sheet is showing; pages built for any
        // other level are peeks until a step lands on them.
        int shown = level;
        // Attempt state per page built, so a landing logs without a re-read.
        var states = new System.Collections.Generic.Dictionary<int, (CampaignAttemptKind Kind, bool CanReplay)>();
        MapInfoSheet sheet = CampaignConfirmSheet.Create(
            level,
            inputFor: target =>
            {
                var buttons = BuildCampaignSheetActions(target, out CampaignAttemptKind kind, out bool canReplay);
                states[target] = (kind, canReplay);
                LogCampaignSheetState(target, peek: target != shown, kind, canReplay);
                return new CampaignConfirmSheet.LevelInput(buttons, kind);
            },
            // A restart confirm stacked over the sheet owns the input.
            canPage: () => _campaignRestartConfirm is not { IsOpen: true },
            stepped: (from, to, via) =>
            {
                shown = to;
                Log.Info(Log.LogCategory.Campaign,
                    $"MainMenu: campaign sheet level {CampaignProgress.LabelFor(from)} -> " +
                    $"step {(to > from ? "next" : "prev")} via {via}");
                (CampaignAttemptKind kind, bool canReplay) = states[to];
                LogCampaignSheetState(to, peek: false, kind, canReplay);
            });
        _campaignSheet = sheet;
        sheet.Canceled += () =>
        {
            Log.Info(Log.LogCategory.Campaign,
                $"MainMenu: campaign sheet level {CampaignProgress.LabelFor(sheet.PageIndex)} -> cancel");
            _campaignSheet = null;
            sheet.QueueFree();
        };
        AddChild(sheet);
        sheet.Open();
    }

    /// <summary>A level's sheet buttons, from its stored attempt.</summary>
    private System.Collections.Generic.IReadOnlyList<MapInfoSheet.SheetAction> BuildCampaignSheetActions(
        int level, out CampaignAttemptKind attemptKind, out bool canReplay)
    {
        string label = CampaignProgress.LabelFor(level);
        LoadedSave? attempt = CampaignStore.LoadAttempt(level);
        CampaignAttemptKind kind = CampaignAttempts.Classify(attempt);
        attemptKind = kind;
        canReplay = attempt != null && CampaignAttempts.CanReplay(attempt);

        var buttons = new System.Collections.Generic.List<MapInfoSheet.SheetAction>();
        foreach (CampaignSheetAction action in CampaignSheetActions.For(kind, canReplay))
        {
            buttons.Add(action switch
            {
                CampaignSheetAction.Continue => new MapInfoSheet.SheetAction(
                    Strings.Get(StringKeys.HudButtonContinue),
                    () => ContinueCampaignAttempt(level, attempt!, watchReplay: false)),
                CampaignSheetAction.WatchReplay => new MapInfoSheet.SheetAction(
                    Strings.Get(StringKeys.HudButtonReplay),
                    () => ContinueCampaignAttempt(level, attempt!, watchReplay: true)),
                // A restart that confirms first stacks its modal over the
                // still-open sheet, so Cancel lands back on the sheet.
                CampaignSheetAction.Restart => new MapInfoSheet.SheetAction(
                    Strings.Get(StringKeys.PauseRestart),
                    () => RestartCampaignLevel(level, kind),
                    KeepOpen: CampaignSheetActions.RestartNeedsConfirm(kind)),
                _ => new MapInfoSheet.SheetAction(
                    Strings.Get(StringKeys.ButtonPlay),
                    () =>
                    {
                        Log.Info(Log.LogCategory.Campaign, $"MainMenu: campaign sheet level {label} -> play");
                        LaunchCampaignLevel(level);
                    }),
            });
        }
        return buttons;
    }

    // The landed level's state line; a page built only to peek beside the
    // current one logs at Debug.
    [System.Diagnostics.Conditional("FOUREXHEX_LOGGING")]
    private static void LogCampaignSheetState(
        int level, bool peek, CampaignAttemptKind kind, bool canReplay)
    {
        string line =
            $"MainMenu: campaign sheet level {CampaignProgress.LabelFor(level)} state={kind} " +
            $"actions=[{string.Join(",", CampaignSheetActions.For(kind, canReplay))}] " +
            $"preview={(CampaignSheetActions.PreviewsAttempt(kind) ? "attempt" : "start")}";
        if (peek) Log.Debug(Log.LogCategory.Campaign, line + " (peek)");
        else Log.Info(Log.LogCategory.Campaign, line);
    }

    /// <summary>Open a stored attempt: resume it (Continue) or play it back
    /// (Watch Replay). The save's own roster and seed drive the game; the
    /// campaign level rides in the save, so <c>Main</c> restores it. No
    /// <see cref="GameSettings.AdoptRosterFrom"/> — a campaign roster must
    /// not clobber the freeform New Game default.</summary>
    private void ContinueCampaignAttempt(int level, LoadedSave attempt, bool watchReplay)
    {
        Log.Info(Log.LogCategory.Campaign,
            $"MainMenu: campaign sheet level {CampaignProgress.LabelFor(level)} -> " +
            (watchReplay ? "replay" : "continue") +
            $" (turn {attempt.State.Turns.TurnNumber})");
        LoadRequest.Pending = attempt;
        LoadRequest.WatchReplay = watchReplay;
        GameSettings.MasterSeed = attempt.MasterSeed;
        GameSettings.CampaignLevel = level;
        GetTree().ChangeSceneToFile("res://scenes/main.tscn");
    }

    /// <summary>Restart from the sheet: confirm first when it would discard
    /// a game in progress; a finished attempt (and its replay) is replaced
    /// silently. The discard itself happens in <see cref="CampaignStore.PrepareLaunch"/>.</summary>
    private void RestartCampaignLevel(int level, CampaignAttemptKind kind)
    {
        string label = CampaignProgress.LabelFor(level);
        if (!CampaignSheetActions.RestartNeedsConfirm(kind))
        {
            Log.Info(Log.LogCategory.Campaign, $"MainMenu: campaign sheet level {label} -> restart");
            LaunchCampaignLevel(level);
            return;
        }
        Log.Info(Log.LogCategory.Campaign, $"MainMenu: campaign sheet level {label} -> restart-confirm");
        var confirm = new ConfirmModal(
            Strings.Get(StringKeys.CampaignRestartTitle, ("level", label)),
            Strings.Get(StringKeys.CampaignRestartBody),
            Strings.Get(StringKeys.PauseRestart));
        _campaignRestartConfirm = confirm;
        confirm.Confirmed += () =>
        {
            Log.Info(Log.LogCategory.Campaign, $"MainMenu: campaign restart level {label} confirmed");
            DismissCampaignRestartConfirm();
            _campaignSheet?.Close();
            LaunchCampaignLevel(level);
        };
        confirm.Canceled += () =>
        {
            // Back to the sheet, which stayed open underneath.
            Log.Info(Log.LogCategory.Campaign, $"MainMenu: campaign restart level {label} cancelled -> sheet");
            DismissCampaignRestartConfirm();
        };
        // Same canvas layer as the sheet; added later, so it draws on top
        // and takes Escape / Enter first.
        AddChild(confirm);
        confirm.Open();
    }

    // The restart confirm is a per-use modal (its title names the level),
    // so every close path — confirm, cancel, system back — frees it.
    private void DismissCampaignRestartConfirm()
    {
        ConfirmModal? confirm = _campaignRestartConfirm;
        _campaignRestartConfirm = null;
        if (confirm == null) return;
        confirm.Close();
        confirm.QueueFree();
    }

    /// <summary>What the landing Resume button opens: the most recently
    /// saved unfinished game across the freeform autosave slot and every
    /// stored campaign attempt (<see cref="ResumeTarget.Pick"/>).</summary>
    private static ResumeTarget? PickResumeTarget(
        System.Collections.Generic.IReadOnlyList<SaveSlotInfo> slots) =>
        ResumeTarget.Pick(
            slots.FirstOrDefault(s => s.IsAutosave)?.SavedAtUnix,
            CampaignStore.AttemptIndex.Entries,
            CalendarStore.AttemptIndex.Entries);

    /// <summary>Launch a campaign level: <see cref="CampaignStore.PrepareLaunch"/>
    /// pins the seed, locks the roster, and marks the level attempted
    /// (Untried → Lost until won — abandon and crash safe).</summary>
    private void LaunchCampaignLevel(int level)
    {
        CampaignStore.PrepareLaunch(level);
        GetTree().ChangeSceneToFile("res://scenes/main.tscn");
    }

    private void ShowLanding()
    {
        if (_landingPanel != null) _landingPanel.Visible = true;
        if (_playConfigPanel != null) _playConfigPanel.Visible = false;
        if (_campaignPanel != null) _campaignPanel.Visible = false;
        if (_calendarPanel != null) _calendarPanel.Visible = false;
        // Re-check save-driven button states on every return to landing
        // so a save that landed in the meantime would unblock them. One
        // ListSlots() call drives both gates.
        System.Collections.Generic.IReadOnlyList<SaveSlotInfo> slots = _saveStore.ListSlots();
        if (_landingResumeButton != null)
        {
            _landingResumeButton.Disabled = PickResumeTarget(slots) == null;
        }
        if (_landingLoadButton != null)
        {
            _landingLoadButton.Disabled = slots.Count == 0;
        }
    }

    private void ShowPlayConfig() => ShowPlayConfig(PlayConfigPurpose.NewGame);

    private void ShowPlayConfig(PlayConfigPurpose purpose)
    {
        _playConfigPurpose = purpose;
        // The fog role lock is purpose-dependent (exempt for TutorialBuilder)
        // and was last applied under whatever purpose was active — re-derive
        // it for this entry.
        ApplyGameModeRoleLock();
        Log.Info(Log.LogCategory.Input,
            $"MainMenu: player-setup ({purpose}) defaults — " + string.Join(", ",
                GameSettings.PlayerConfig.Select((c, i) => $"{c.Name}={GameSettings.PlayerKinds[i]}")));
        if (_landingPanel != null) _landingPanel.Visible = false;
        if (_playConfigPanel != null) _playConfigPanel.Visible = true;
        // The shared player-setup screen feeds either a procedural game ("Next"
        // → map page) or a new editor map ("Create Map" → launch editor).
        if (_playerNextButton != null)
        {
            _playerNextButton.Text = purpose switch
            {
                PlayConfigPurpose.EditorNewMap => Strings.Get(StringKeys.MenuCreateMap),
                PlayConfigPurpose.TutorialBuilder => Strings.Get(StringKeys.MenuCreateTutorial),
                _ => Strings.Get(StringKeys.MenuNext),
            };
        }
        // A fresh entry always starts on the player-setup page (selections are
        // preserved, but the flow begins at page 1).
        _playConfigPage = PlayConfigPage.PlayerSetup;
        ShowCurrentPlayConfigPage();
    }

    // --- Paged New Game navigation ---

    /// <summary>Forward action of the shared player-setup page:
    /// gate on >=2 active players, persist the selections, then either advance
    /// to the procedural map page (New Game) or launch the editor (New Map).
    /// The Next button is disabled below 2 players, but the Enter key routes
    /// here directly, so the guard lives here.</summary>
    private void OnPlayerPageForward()
    {
        if (ActivePlayerCount() < 2)
        {
            Log.Info(Log.LogCategory.Input,
                $"MainMenu: blocked forward (only {ActivePlayerCount()} active player(s); need 2)");
            return;
        }
        // Commit the dropdown selections first: the map thumbnail builds from
        // Player.BuildRoster() (reads GameSettings.PlayerKinds), and the editor
        // launch snapshots the same arrays.
        PersistRosterSelections();
        if (_playConfigPurpose == PlayConfigPurpose.EditorNewMap) LaunchEditorNewMap();
        else if (_playConfigPurpose == PlayConfigPurpose.TutorialBuilder) LaunchTutorialBuilderNew();
        else GoToMapPage();
    }

    /// <summary>Launch the map editor for a fresh map, handing it the per-color
    /// kinds + difficulties chosen on the shared player-setup screen.</summary>
    private void LaunchEditorNewMap()
    {
        MapEditorRequest.Pending = new MapEditorRequest.Request
        {
            Source = MapEditorRequest.Source.NewMap,
            Kinds = (PlayerKind[])GameSettings.PlayerKinds.Clone(),
            Difficulties = (Difficulty[])GameSettings.Difficulties.Clone(),
        };
        Log.Info(Log.LogCategory.Input,
            "MainMenu: Map Editor new map — " + string.Join(", ",
                GameSettings.PlayerConfig.Select((c, i) => $"{c.Name}={GameSettings.PlayerKinds[i]}")));
        GetTree().ChangeSceneToFile("res://scenes/map_editor.tscn");
    }

    /// <summary>Launch the Tutorial Builder (cheat-menu entry routed through
    /// this shared config screen — issue #164): bake the per-color kinds and
    /// the Game Mode selection into the builder's request. Kinds only gate
    /// which colors are in play; the builder forces active slots Human.</summary>
    private void LaunchTutorialBuilderNew()
    {
        TutorialBuilderRequest.Pending = new TutorialBuilderRequest.Request
        {
            Kinds = (PlayerKind[])GameSettings.PlayerKinds.Clone(),
            Mode = GameSettings.Mode,
        };
        Log.Info(Log.LogCategory.Input,
            $"MainMenu: Tutorial Builder — mode={GameSettings.Mode}, kinds=[" + string.Join(",",
                GameSettings.PlayerKinds) + "]");
        GetTree().ChangeSceneToFile("res://scenes/tutorial_builder.tscn");
    }

    /// <summary>Parent both prebuilt page contents into a clipping wrapper
    /// under <paramref name="surface"/> so the swipe carousel can slide
    /// them side by side (a PanelContainer would re-fit their positions).
    /// Also resets any swipe/transition state a prior panel left behind
    /// (orientation rebuilds tear the old pages down mid-anything).</summary>
    private void MountPagedContent(PanelContainer surface)
    {
        _configSlideTween?.Kill();
        _configSlideTween = null;
        _configTransitioning = false;
        _configSwipe.Cancel();

        _pageClip = new Control
        {
            ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        surface.AddChild(_pageClip);
        // AND-offsets: the pages arrive carrying offsets from their
        // pre-mount layout; anchors alone would keep them, sizing the
        // pages past the clip.
        _playerPageContent!.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _mapPageContent!.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _pageClip.AddChild(_playerPageContent);
        _pageClip.AddChild(_mapPageContent);
        // A resize re-resolves the pages' full-rect anchors (zeroing any
        // slide offset), which is exactly right outside a transition.
        _pageClip.Resized += () =>
        {
            if (!_configTransitioning) ResetConfigPagePositions();
        };
    }

    /// <summary>Horizontal placement for a full-rect-anchored page: shift
    /// via matching left/right offsets so the page keeps the clip's size.
    /// (Writing <c>Position</c> instead would bake the control's current
    /// effective size — its minimum, while the clip is still unsized —
    /// into the offsets, inflating the page past the clip.)</summary>
    private static void PlaceConfigPage(Control page, float x)
    {
        page.OffsetLeft = x;
        page.OffsetRight = x;
        page.OffsetTop = 0f;
        page.OffsetBottom = 0f;
    }

    private void ResetConfigPagePositions()
    {
        if (_playerPageContent != null) PlaceConfigPage(_playerPageContent, 0f);
        if (_mapPageContent != null) PlaceConfigPage(_mapPageContent, 0f);
    }

    private void ShowCurrentPlayConfigPage()
    {
        if (_playerPageContent != null)
            _playerPageContent.Visible = _playConfigPage == PlayConfigPage.PlayerSetup;
        if (_mapPageContent != null)
            _mapPageContent.Visible = _playConfigPage == PlayConfigPage.MapSetup;
        if (!_configTransitioning) ResetConfigPagePositions();
    }

    /// <summary>
    /// Animated page change (shared by swipe commits, the nav buttons,
    /// and Enter/Escape): the current page slides off from wherever the
    /// drag left it, the other page slides in beside it. Falls back to an
    /// instant switch when the pages aren't mounted.
    /// </summary>
    private void AnimateConfigPage(bool forward)
    {
        Control? from = forward ? _playerPageContent : _mapPageContent;
        Control? to = forward ? _mapPageContent : _playerPageContent;
        PlayConfigPage target = forward ? PlayConfigPage.MapSetup : PlayConfigPage.PlayerSetup;
        if (from == null || to == null || _pageClip == null)
        {
            _playConfigPage = target;
            ShowCurrentPlayConfigPage();
            if (forward) RefreshThumbnail();
            return;
        }
        if (_configTransitioning) return;
        _configTransitioning = true;

        // Commit the logical page up front: RefreshThumbnail (and the
        // Enter/Escape key mapping) key off it, and the slide is just
        // presentation from here.
        _playConfigPage = target;

        float w = _pageClip.Size.X;
        float sign = forward ? -1f : 1f;   // current page exits left going forward
        float fromX = from.OffsetLeft;
        to.Visible = true;
        PlaceConfigPage(to, fromX - sign * w);
        if (forward) RefreshThumbnail();   // render while it slides in

        Control fromPage = from;
        Control toPage = to;
        _configSlideTween?.Kill();
        _configSlideTween = CreateTween();
        _configSlideTween.SetParallel(true);
        _configSlideTween.TweenMethod(
                Callable.From((float x) => PlaceConfigPage(fromPage, x)),
                fromX, sign * w, ConfigSlideSec)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _configSlideTween.TweenMethod(
                Callable.From((float x) => PlaceConfigPage(toPage, x)),
                fromX - sign * w, 0f, ConfigSlideSec)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _configSlideTween.Chain().TweenCallback(Callable.From(() =>
        {
            _configTransitioning = false;
            ShowCurrentPlayConfigPage();
        }));
    }

    // Sub-threshold drag: ease both pages home, no page change.
    private void ConfigSpringBack()
    {
        Control? from = _playConfigPage == PlayConfigPage.PlayerSetup
            ? _playerPageContent : _mapPageContent;
        Control? neighbor = _playConfigPage == PlayConfigPage.PlayerSetup
            ? _mapPageContent : _playerPageContent;
        if (from == null || neighbor == null || _pageClip == null) return;

        float w = _pageClip.Size.X;
        float neighborHome = neighbor == _mapPageContent ? w : -w;
        Control fromPage = from;
        Control neighborPage = neighbor;
        _configSlideTween?.Kill();
        _configSlideTween = CreateTween();
        _configSlideTween.SetParallel(true);
        _configSlideTween.TweenMethod(
                Callable.From((float x) => PlaceConfigPage(fromPage, x)),
                from.OffsetLeft, 0f, ConfigSpringBackSec)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _configSlideTween.TweenMethod(
                Callable.From((float x) => PlaceConfigPage(neighborPage, x)),
                neighbor.OffsetLeft, neighborHome, ConfigSpringBackSec)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _configSlideTween.Chain().TweenCallback(Callable.From(ShowCurrentPlayConfigPage));
    }

    private void GoToMapPage()
    {
        Log.Debug(Log.LogCategory.Input, "MainMenu: New Game → map setup page");
        AnimateConfigPage(forward: true);
    }

    // --- Config-page swipe input -------------------------------------------
    //
    // Observed pre-GUI (like InstructionsPanel/HudTour) so a swipe can begin
    // over the page content, including its buttons. Presses/motion are
    // observe-only; only a completed swipe or spring-back consumes its
    // release. Touch arrives as emulated finger-0 mouse events.

    public override void _Input(InputEvent @event)
    {
        if (!ConfigSwipeEligible())
        {
            _configSwipe.Cancel();
            return;
        }

        if (@event is InputEventMouseMotion mm)
        {
            if (_configTransitioning) return;
            float offset = _configSwipe.Drag(mm.Position.X, mm.Position.Y);
            if (_configSwipe.IsTrackingHorizontal) UpdateConfigDrag(offset);
            return;
        }

        if (@event is not InputEventMouseButton mb || mb.ButtonIndex != MouseButton.Left) return;

        if (mb.Pressed)
        {
            if (_configTransitioning) return;
            if (_pageClip == null || !_pageClip.GetGlobalRect().HasPoint(mb.Position)) return;
            // Controls that own horizontal drags keep them: LineEdit text
            // selection is a horizontal drag, and OptionButton pops its
            // list on press (a swipe from it would strand the popup).
            if (StartsOnHorizontalDragControl(GetViewport().GuiGetHoveredControl())) return;
            _configSwipe.Press(mb.Position.X, mb.Position.Y);
            return;
        }

        bool wasTracking = _configSwipe.IsTrackingHorizontal;
        SwipeDirection dir = _configSwipe.Release(mb.Position.X, mb.Position.Y);
        bool onPlayerPage = _playConfigPage == PlayConfigPage.PlayerSetup;
        // Page-turning: left = forward to map setup — never into the map
        // editor (a swipe must not launch a scene; that stays on the
        // explicit Create Map button).
        if (dir == SwipeDirection.Left && onPlayerPage
            && _playConfigPurpose == PlayConfigPurpose.NewGame)
        {
            OnPlayerPageForward();                        // gates <2 players + persists
            if (!_configTransitioning) ConfigSpringBack(); // gate refused the page turn
            GetViewport().SetInputAsHandled();
            return;
        }
        if (dir == SwipeDirection.Right && !onPlayerPage)
        {
            GoToPlayerPage();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (wasTracking)
        {
            ConfigSpringBack();
            GetViewport().SetInputAsHandled();
        }
    }

    // Swipes only make sense while the play-config panel is the active
    // surface and nothing modal floats above it (this scene's _Input sees
    // every event, including ones aimed at overlays).
    private bool ConfigSwipeEligible() =>
        _playConfigPanel is { Visible: true }
        && _pageClip != null
        && !(_settingsPanel?.IsOpen ?? false)
        && !(_achievementsPanel?.IsOpen ?? false)
        && !(_quitConfirmModal?.IsOpen ?? false)
        && !(_campaignSheet?.IsOpen ?? false)
        && !(_campaignRestartConfirm?.IsOpen ?? false)
        && !(_calendarSheet?.IsOpen ?? false)
        && !(_calendarRestartConfirm?.IsOpen ?? false)
        && !(_sourceChooser?.IsOpen ?? false)
        && !(_mapGenSettingsPanel?.IsOpen ?? false)
        && !(_loadDialog?.Visible ?? false);

    private static bool StartsOnHorizontalDragControl(Control? hovered)
    {
        for (Control? c = hovered; c != null; c = c.GetParentOrNull<Control>())
        {
            if (c is LineEdit or OptionButton or HSlider or SpinBox) return true;
        }
        return false;
    }

    /// <summary>Live drag: the current page follows the finger (clamped to
    /// directions that actually have a destination — no wiggle toward a
    /// missing or gated neighbor), with the neighbor page tracking beside
    /// it like a carousel.</summary>
    private void UpdateConfigDrag(float rawOffset)
    {
        if (_pageClip == null || _playerPageContent == null || _mapPageContent == null) return;
        bool onPlayerPage = _playConfigPage == PlayConfigPage.PlayerSetup;
        bool forwardAllowed = onPlayerPage
            && _playConfigPurpose == PlayConfigPurpose.NewGame
            && ActivePlayerCount() >= 2;
        bool backAllowed = !onPlayerPage;

        float offset = rawOffset;
        if (offset < 0f && !forwardAllowed) offset = 0f;
        if (offset > 0f && !backAllowed) offset = 0f;

        Control current = onPlayerPage ? _playerPageContent : _mapPageContent;
        Control neighbor = onPlayerPage ? _mapPageContent : _playerPageContent;
        float w = _pageClip.Size.X;
        PlaceConfigPage(current, offset);
        PlaceConfigPage(neighbor, onPlayerPage ? offset + w : offset - w);
        neighbor.Visible = offset != 0f;
        if (neighbor == _mapPageContent && neighbor.Visible && _playConfigPage != PlayConfigPage.MapSetup)
        {
            // Peeking at the map page mid-drag: give the thumbnail the
            // current roster so it doesn't slide in stale. Cheap and
            // token-coalesced in MapThumbnailView; only worth it once per
            // drag, so gate on the first reveal.
            if (!_dragThumbnailRefreshed)
            {
                _dragThumbnailRefreshed = true;
                PersistRosterSelections();
                _thumbnail?.RequestRandom(_previewSeed);
            }
        }
        if (offset == 0f) _dragThumbnailRefreshed = false;
    }

    // One thumbnail refresh per drag-reveal of the map page (see above).
    private bool _dragThumbnailRefreshed;

    /// <summary>Write the current player-row dropdown selections (kind incl.
    /// None, and difficulty) into <see cref="GameSettings"/> — the single
    /// persist path shared by the map-page transition, the Start handler, and
    /// the orientation-flip snapshot.</summary>
    private void PersistRosterSelections()
    {
        for (int i = 0; i < _roleButtons.Length; i++)
        {
            GameSettings.PlayerKinds[i] = KindFromRoleId(_roleButtons[i].GetSelectedId());
            GameSettings.Difficulties[i] = (Difficulty)_difficultyButtons[i].GetSelectedId();
        }
    }

    /// <summary>Disable the player-page "Next" button when fewer than 2 active
    /// players are selected, so a 0/1-player game can't be started.</summary>
    private void RefreshPlayerNextGating()
    {
        if (_playerNextButton != null)
        {
            _playerNextButton.Disabled = ActivePlayerCount() < 2;
        }
    }

    private void GoToPlayerPage()
    {
        AnimateConfigPage(forward: false);
        Log.Debug(Log.LogCategory.Input, "MainMenu: New Game → player setup page");
    }

    /// <summary>Re-render the live thumbnail from the current preview seed. No-op
    /// unless the map-setup page (the only page with a thumbnail) is showing.</summary>
    private void RefreshThumbnail()
    {
        if (_thumbnail == null || _playConfigPage != PlayConfigPage.MapSetup) return;
        _thumbnail.RequestRandom(_previewSeed);
    }

    private MapThumbnailView BuildThumbnail()
    {
        var thumb = new MapThumbnailView();
        thumb.SetSaveStore(_saveStore);
        return thumb;
    }

    /// <summary>The die button that re-rolls the preview seed, modeled on the
    /// map editor's.</summary>
    private HudIconButton MakeRerollButton()
    {
        var button = new HudIconButton(HudIcon.Die) { FocusMode = Control.FocusModeEnum.None };
        button.Pressed += OnReRollSeedPressed;
        AudioBus.AttachClick(button);
        return button;
    }

    private void OnReRollSeedPressed()
    {
        _previewSeed = SeedFormat.NextSeed(new System.Random());
        _rerollButton?.FlashPress();
        Log.Debug(Log.LogCategory.Input, $"MainMenu: reroll seed={SeedFormat.ToHex(_previewSeed)}");
        RefreshThumbnail();
    }

    private void OnPlayPressed()
    {
        // Start Game source chooser, ordered fewest-decisions-first: the
        // campaign ladder, straight into a default game, a configured fresh
        // game, then a saved starting map.
        Log.Info(Log.LogCategory.Input, "MainMenu: Start Game → source chooser (6 options)");
        _sourceChooser?.Show(Strings.Get(StringKeys.MenuPlayGame), new[]
        {
            // Campaign leads: 256 fixed-seed levels with persistent progress,
            // the long-horizon way into a game.
            new EscMenu.Option(Strings.Get(StringKeys.MenuCampaign), OnCampaignPressed),
            // Calendar: one shared level per day, everyone on the same board.
            new EscMenu.Option(Strings.Get(StringKeys.MenuCalendar), OnCalendarPressed),
            new EscMenu.Option(Strings.Get(StringKeys.MenuQuickPlay), OnQuickPlay),
            // Game mode (Freeform / Rising Tides) is chosen on the
            // Configure Game player-setup page, not here — it's part of game
            // setup and is shared with the map editor's new-map flow.
            new EscMenu.Option(Strings.Get(StringKeys.MenuConfigureGame), ShowPlayConfig),
            new EscMenu.Option(Strings.Get(StringKeys.MenuLoadStartingMap), OpenLoadStartingMapToPlay),
            BackOption("Start Game"),
        });
    }

    /// <summary>Trailing "Back" option for a source chooser: dismisses the
    /// modal and leaves the landing page as it was. Touch platforms have no
    /// Escape key, so a visible option is the only way out of the chooser.
    /// <see cref="EscMenu"/> hides itself before invoking the callback, so
    /// the body only has to record that the player backed out.</summary>
    private static EscMenu.Option BackOption(string chooser) => new(
        Strings.Get(StringKeys.MenuBack),
        () => Log.Info(Log.LogCategory.Input, $"MainMenu: {chooser} chooser → Back (dismissed)"));

    /// <summary>Quick Play: skip both setup pages and launch a basic
    /// freeform game — Red human + 5 Computer (all Soldier), a fresh random seed,
    /// default densities, not a campaign. Mirrors the FOUREXHEX_6AI bypass but
    /// user-triggered and with a human in slot 0.</summary>
    private void OnQuickPlay()
    {
        GameSettings.CampaignLevel = null; // freeform — no campaign result recorded
        GameSettings.CalendarDate = null;
        GameSettings.Mode = GameMode.Freeform; // Quick Play is always basic freeform
        // Set the roster explicitly so prior session / campaign / load state
        // can't leak in: Red human, the rest Computer, all Soldier.
        for (int i = 0; i < GameSettings.PlayerKinds.Length; i++)
        {
            GameSettings.PlayerKinds[i] = i == 0 ? PlayerKind.Human : PlayerKind.Computer;
            GameSettings.Difficulties[i] = Difficulty.Soldier;
        }
        // Reset map-gen to the documented defaults so a prior Configure-Game
        // tweak doesn't carry into the "basic" Quick Play map.
        GameSettings.TreeDensity = 5;
        GameSettings.MountainDensity = 0;
        GameSettings.GoldDensity = 0;
        GameSettings.ClumpingFactor = 0;
        GameSettings.NeutralDensity = 0;

        int seed = SeedFormat.NextSeed(new System.Random());
        GameSettings.MasterSeed = seed;
        Log.Info(Log.LogCategory.Input,
            $"MainMenu: Quick Play — seed {SeedFormat.ToHex(seed)} (Red human + 5 AI)");
        LaunchGameScene();
    }

    private void OnMapEditorPressed()
    {
        // Map Editor source chooser: describe the players up-front
        // for a fresh map, or open a saved map for further editing.
        Log.Info(Log.LogCategory.Input, "MainMenu: Map Editor → source chooser");
        _sourceChooser?.Show(Strings.Get(StringKeys.MenuMapEditor), new[]
        {
            new EscMenu.Option(Strings.Get(StringKeys.MenuNewMap), () => ShowPlayConfig(PlayConfigPurpose.EditorNewMap)),
            new EscMenu.Option(Strings.Get(StringKeys.MenuLoadMap), OpenLoadMapToEdit),
            new EscMenu.Option(Strings.Get(StringKeys.MenuImportMap), OpenImportMap),
            BackOption("Map Editor"),
        });
    }

    /// <summary>Import branch of the Map Editor chooser: pick a
    /// <c>.fxhmap</c> file, run it through <see cref="MapImport.Validate"/>
    /// (untrusted input — never written without passing), then show the
    /// refreshed map list with a success/renamed/failure notice on top.</summary>
    private void OpenImportMap()
    {
        Log.Info(Log.LogCategory.Input, "MainMenu: Map Editor → import map");
        // Platforms without a native file picker (iOS) import from the
        // user://import/ drop folder, which accessible_from_files_app
        // exposes in the Files app. FOUREXHEX_FORCE_FOLDER_IMPORT forces
        // that branch on desktop so the mobile UI is testable there.
        bool forceFolder = OS.GetEnvironment("FOUREXHEX_FORCE_FOLDER_IMPORT").Length > 0;
        if (forceFolder)
        {
            Log.Debug(Log.LogCategory.Share, "[share] folder-import branch forced by env");
        }
        if (forceFolder || !DisplayServer.HasFeature(DisplayServer.Feature.NativeDialogFile))
        {
            OpenImportFromFolder();
            return;
        }
        MapFileDialogs.ShowImport(this, OnImportFileChosen);
    }

    /// <summary>Import from the drop folder: an empty folder shows the
    /// copy-files-here hint in a <see cref="NoticeModal"/> (no picker);
    /// otherwise the <c>.fxhmap</c> files list in a text-mode picker
    /// titled "Import Map". Selection funnels into the same
    /// validate-then-write path as the desktop file dialog.</summary>
    private void OpenImportFromFolder()
    {
        System.Collections.Generic.IReadOnlyList<string> files =
            _saveStore.ListImportFolder();
        Log.Debug(Log.LogCategory.Share,
            $"[share] import folder picker: {files.Count} file(s)");
        if (files.Count == 0)
        {
            _noticeModal?.Show(Strings.Get(StringKeys.MenuImportMap),
                Strings.Get(StringKeys.ImportFolderHint));
            return;
        }
        var rows = new System.Collections.Generic.List<SaveSlotInfo>();
        foreach (string file in files)
        {
            rows.Add(new SaveSlotInfo(file, savedAtUnix: 0, turnNumber: 0,
                isAutosave: false));
        }
        _loadDialog?.ShowSlots(
            rows,
            Strings.Get(StringKeys.ImportFolderHint),
            info => info.SlotName,
            fileName => OnImportFileChosen(SaveStore.ImportDirectory + fileName),
            titleOverride: Strings.Get(StringKeys.MenuImportMap));
    }

    private void OnImportFileChosen(string path)
    {
        MapImportFlow.Outcome outcome = MapImportFlow.ImportAtPath(_saveStore, path);
        ShowImportNotice(outcome.Message, showMapListOnClose: outcome.Ok);
    }

    /// <summary>Show an import outcome in the shared <see cref="NoticeModal"/>.
    /// On success, dismissing the notice opens the refreshed editable-map
    /// list so the user sees the imported map landed.</summary>
    private void ShowImportNotice(string message, bool showMapListOnClose = false)
    {
        if (_noticeModal == null) return;
        _loadDialog?.Hide();
        if (showMapListOnClose)
        {
            void OpenListOnce()
            {
                _noticeModal.Closed -= OpenListOnce;
                OpenLoadMapToEdit();
            }
            _noticeModal.Closed += OpenListOnce;
        }
        _noticeModal.Show(Strings.Get(StringKeys.MenuImportMap), message);
    }

    /// <summary>Load-map-to-edit branch of the Map Editor chooser:
    /// the same map picker as the play flow; selection launches the editor with
    /// the map loaded.</summary>
    private void OpenLoadMapToEdit()
    {
        if (_loadDialog == null) return;
        Log.Info(Log.LogCategory.Input, "MainMenu: Map Editor → load map");
        _loadDialog.ShowSlots(
            _saveStore.ListMaps(),
            Strings.Get(StringKeys.MenuNoMapsFound),
            info => info.SlotName + SlotPickerDialog.AuthorSuffix(info),
            OnPickMapToEdit,
            thumbnailStore: _saveStore,
            previewMaps: true);
    }

    private void OnPickMapToEdit(string mapName)
    {
        MapEditorRequest.Pending = new MapEditorRequest.Request
        {
            Source = MapEditorRequest.Source.LoadMap,
            MapName = mapName,
        };
        Log.Info(Log.LogCategory.Input, $"MainMenu: open map \"{mapName}\" in editor");
        GetTree().ChangeSceneToFile("res://scenes/map_editor.tscn");
    }

    /// <summary>Load-starting-map-to-play branch of the New Game chooser:
    /// pick a saved map, preview it + who you're playing as in the
    /// shared <see cref="MapInfoSheet"/>, then launch the game on its baked
    /// roster.</summary>
    private void OpenLoadStartingMapToPlay()
    {
        if (_loadDialog == null) return;
        Log.Info(Log.LogCategory.Input, "MainMenu: New Game → load starting map");
        _loadDialog.ShowSlots(
            _saveStore.ListStartingMaps(),
            Strings.Get(StringKeys.MenuNoMapsFound),
            info => (info.IsBundled
                ? $"{info.SlotName} ({Strings.Get(StringKeys.MenuBundledMapTag)})"
                : info.SlotName) + SlotPickerDialog.AuthorSuffix(info),
            OnPickStartingMapToPlay,
            thumbnailStore: _saveStore,
            previewMaps: true);
    }

    private void OnPickStartingMapToPlay(string mapName)
    {
        LoadedSave loaded;
        try
        {
            loaded = _saveStore.LoadStartingMap(mapName);
        }
        catch (System.Exception ex)
        {
            _loadDialog?.ShowError(Strings.Get(StringKeys.MenuCouldNotLoadMap,
                ("name", mapName), ("error", ex.Message)));
            return;
        }
        // The picker already previews the board, so launch straight into the
        // game on the map's baked roster — no extra confirm step.
        LoadRequest.Pending = loaded;
        GameSettings.MasterSeed = loaded.MasterSeed;
        Log.Info(Log.LogCategory.Input, $"MainMenu: launch starting map \"{mapName}\"");
        GetTree().ChangeSceneToFile("res://scenes/main.tscn");
    }

    private void OnSettingsPressed()
    {
        // Settings is a modal layered over the landing page; leaves
        // the landing buttons visible underneath the backdrop.
        _settingsPanel?.Open();
    }

    private void OnAchievementsPressed()
    {
        // Same modal treatment as Settings: layered over the landing page,
        // buttons still visible under the backdrop.
        _achievementsPanel?.Open();
    }

    private void OnPlayTutorialPressed()
    {
        GetTree().ChangeSceneToFile("res://scenes/play_tutorial.tscn");
    }

    private void BuildQuitConfirmDialog()
    {
        _quitConfirmModal = new ConfirmModal(
            Strings.Get(StringKeys.MenuExitTitle), Strings.Get(StringKeys.MenuExitBody), Strings.Get(StringKeys.MenuExit));
        _quitConfirmModal.Confirmed += OnQuitConfirmed;
        AddChild(_quitConfirmModal);
    }

    // Exit button and the landing-page Escape key both route here — they
    // open the confirmation dialog rather than quitting outright.
    private void OnExitPressed()
    {
        Log.Info(Log.LogCategory.Input, "MainMenu Exit requested — confirming.");
        _quitConfirmModal?.Open();
    }

    private void OnQuitConfirmed()
    {
        Log.Info(Log.LogCategory.Input, "MainMenu quit confirmed — quitting.");
        GetTree().Quit();
    }

    private void OnBackPressed()
    {
        ShowLanding();
    }

    private void BuildLoadDialog()
    {
        _loadDialog = new SlotPickerDialog(Strings.Get(StringKeys.MenuLoadGame), Strings.Get(StringKeys.MenuLoadFailed));
        _loadDialog.Attach(this);
    }

    private void OnLoadPressed()
    {
        if (_loadDialog == null) return;
        _loadDialog.ShowSlots(
            _saveStore.ListSlots(),
            Strings.Get(StringKeys.MenuNoSavesFound),
            info => info.IsAutosave
                ? Strings.Get(StringKeys.SaveAutosaveRow,
                    ("turn", info.TurnNumber.ToString()),
                    ("time", SlotPickerDialog.FormatTimestamp(info.SavedAtUnix)))
                : Strings.Get(StringKeys.SaveSlotRow,
                    ("name", info.SlotName),
                    ("turn", info.TurnNumber.ToString()),
                    ("time", SlotPickerDialog.FormatTimestamp(info.SavedAtUnix))),
            OnLoadSlotPressed,
            thumbnailStore: _saveStore);
    }

    private void OnLoadSlotPressed(string slotName)
    {
        try
        {
            LoadedSave loaded = _saveStore.LoadSlot(slotName);
            LoadRequest.Pending = loaded;
            // Mirror the saved player roster into GameSettings so the
            // menu reflects them next time it opens (and so re-launches
            // from a Play-Again button preserve the saved kinds).
            GameSettings.AdoptRosterFrom(loaded);
            GetTree().ChangeSceneToFile("res://scenes/main.tscn");
        }
        catch (System.Exception ex)
        {
            _loadDialog?.ShowError(Strings.Get(StringKeys.MenuCouldNotLoad,
                ("name", slotName), ("error", ex.Message)));
        }
    }

    private void OnResumePressed()
    {
        ResumeTarget? target = PickResumeTarget(_saveStore.ListSlots());
        Log.Info(Log.LogCategory.Campaign,
            "MainMenu: Resume -> " + (target switch
            {
                null => "none",
                { IsAutosave: true } => "autosave",
                { CampaignLevel: int lv } => $"campaign level {CampaignProgress.LabelFor(lv)}",
                { CalendarDate: System.DateOnly d } => $"calendar {CalendarDay.LabelFor(d)}",
                _ => "?",
            }));
        if (target is { CampaignLevel: int level })
        {
            LoadedSave? attempt = CampaignStore.LoadAttempt(level);
            if (attempt != null)
            {
                ContinueCampaignAttempt(level, attempt, watchReplay: false);
                return;
            }
            // The file vanished under the index: fall through to the
            // autosave, and re-gate below if that fails too.
        }
        if (target is { CalendarDate: System.DateOnly day })
        {
            LoadedSave? attempt = CalendarStore.LoadAttempt(day);
            if (attempt != null)
            {
                ContinueCalendarAttempt(day, attempt, watchReplay: false);
                return;
            }
        }
        Log.Info(Log.LogCategory.Input, "MainMenu Resume pressed — loading autosave.");
        try
        {
            LoadedSave loaded = _saveStore.LoadSlot(SaveStore.AutosaveSlotName);
            LoadRequest.Pending = loaded;
            GameSettings.AdoptRosterFrom(loaded);
            GetTree().ChangeSceneToFile("res://scenes/main.tscn");
        }
        catch (System.Exception ex)
        {
            // Resume has no dialog of its own — log and re-disable so the
            // user falls back to Load Game (which surfaces errors in its
            // own picker dialog).
            Log.Error(Log.LogCategory.Input, $"MainMenu Resume failed: {ex.Message}");
            if (_landingResumeButton != null) _landingResumeButton.Disabled = true;
        }
    }

    private void LaunchGameScene()
    {
        GetTree().ChangeSceneToFile("res://scenes/main.tscn");
    }


    // --- Android system back (#149) ----------------------------------------
    // The OS back button/gesture arrives as NOTIFICATION_WM_GO_BACK_REQUEST
    // (quit_on_go_back=false in project.godot). One rung per press. The rungs
    // mirror the Escape dispatch in _UnhandledInput below, with one twist:
    // open modals consume Escape themselves via their own input handlers,
    // but the notification never reaches them — so back closes the top
    // modal explicitly, via the same close path its own Escape uses.

    public override void _Notification(int what)
    {
        if (what == NotificationWMGoBackRequest) HandleSystemBack();
    }

    private void HandleSystemBack()
    {
        // Modals, topmost first.
        if (_settingsPanel is { IsOpen: true })
        {
            Log.Debug(Log.LogCategory.Input, "[back] close settings");
            _settingsPanel.Close();
            return;
        }
        if (_achievementsPanel is { IsOpen: true })
        {
            Log.Debug(Log.LogCategory.Input, "[back] close achievements");
            _achievementsPanel.Close();
            return;
        }
        if (_quitConfirmModal is { IsOpen: true })
        {
            Log.Debug(Log.LogCategory.Input, "[back] cancel quit confirm");
            _quitConfirmModal.Close();
            return;
        }
        if (_campaignRestartConfirm is { IsOpen: true })
        {
            Log.Debug(Log.LogCategory.Input, "[back] cancel campaign restart confirm");
            DismissCampaignRestartConfirm();
            return;
        }
        if (_campaignSheet is { IsOpen: true })
        {
            Log.Debug(Log.LogCategory.Input, "[back] cancel campaign sheet");
            _campaignSheet.CloseAsCancel();
            return;
        }
        if (_calendarRestartConfirm is { IsOpen: true })
        {
            Log.Debug(Log.LogCategory.Input, "[back] cancel calendar restart confirm");
            DismissCalendarRestartConfirm();
            return;
        }
        if (_calendarSheet is { IsOpen: true })
        {
            Log.Debug(Log.LogCategory.Input, "[back] cancel calendar sheet");
            _calendarSheet.CloseAsCancel();
            return;
        }
        if (_sourceChooser is { IsOpen: true })
        {
            Log.Debug(Log.LogCategory.Input, "[back] close source chooser");
            _sourceChooser.CloseAsEscape();
            return;
        }
        if (_loadDialog is { Visible: true })
        {
            Log.Debug(Log.LogCategory.Input, "[back] close load dialog");
            _loadDialog.Hide();
            return;
        }

        // Panel ladder — same rungs as the Escape keys in
        // HandlePlayConfigKey / the campaign-panel dispatch below.
        if (_playConfigPanel is { Visible: true })
        {
            if (_playConfigPage == PlayConfigPage.PlayerSetup)
            {
                Log.Debug(Log.LogCategory.Input, "[back] play config → landing");
                OnBackPressed();
            }
            else
            {
                Log.Debug(Log.LogCategory.Input, "[back] map setup → player setup");
                GoToPlayerPage();
            }
            return;
        }
        if (_campaignPanel is { Visible: true })
        {
            Log.Debug(Log.LogCategory.Input, "[back] campaign → landing");
            ShowLanding();
            return;
        }
        if (_calendarPanel is { Visible: true })
        {
            Log.Debug(Log.LogCategory.Input, "[back] calendar → landing");
            ShowLanding();
            return;
        }

        // Landing root: Android convention — back exits the app outright
        // (what the engine's quit_on_go_back default did before this
        // ladder). Desktop never receives the notification, so its Escape
        // keeps routing through the quit-confirm modal.
        Log.Debug(Log.LogCategory.Input, "[back] landing root → quit");
        GetTree().Quit();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey keyEvent || !keyEvent.Pressed) return;

        // Settings modal is a CanvasLayer with its own input handler —
        // when it's open, it consumes Escape itself, so any other key
        // that bubbles up here while it's open is meant to be ignored
        // (the player shouldn't trigger landing shortcuts under the
        // backdrop).
        if (_settingsPanel != null && _settingsPanel.IsOpen) return;

        // Achievements is the same shape of modal — it consumes its own
        // Escape, so nothing else here should act while it's open.
        if (_achievementsPanel != null && _achievementsPanel.IsOpen) return;

        // Quit-confirm modal owns its own Escape (cancel) while open; let
        // it consume the key instead of the landing handler re-opening it.
        if (_quitConfirmModal != null && _quitConfirmModal.IsOpen) return;

        // The campaign level confirm sheet owns its own Escape (cancel) while
        // open — don't also back out of the ladder underneath it.
        if (_campaignSheet != null && _campaignSheet.IsOpen) return;
        if (_campaignRestartConfirm != null && _campaignRestartConfirm.IsOpen) return;
        if (_calendarSheet != null && _calendarSheet.IsOpen) return;
        if (_calendarRestartConfirm != null && _calendarRestartConfirm.IsOpen) return;

        // The New Game / Map Editor source chooser owns its own Escape while
        // open.
        if (_sourceChooser != null && _sourceChooser.IsOpen) return;

        // Per-panel input dispatch: each panel only sees the keys that
        // make sense while it's the visible one.
        if (_playConfigPanel != null && _playConfigPanel.Visible)
        {
            HandlePlayConfigKey(keyEvent);
            return;
        }
        // Campaign ladder: Escape backs out to the landing menu (mirrors the
        // panel's Back button).
        if (_campaignPanel != null && _campaignPanel.Visible)
        {
            if (keyEvent.Keycode == Key.Escape && !keyEvent.Echo)
            {
                ShowLanding();
                GetViewport()?.SetInputAsHandled();
            }
            return;
        }
        // Calendar: Escape backs out to the landing menu likewise.
        if (_calendarPanel != null && _calendarPanel.Visible)
        {
            if (keyEvent.Keycode == Key.Escape && !keyEvent.Echo)
            {
                ShowLanding();
                GetViewport()?.SetInputAsHandled();
            }
            return;
        }
        if (_landingPanel != null && _landingPanel.Visible)
        {
            HandleLandingKey(keyEvent);
        }
    }

    private void HandlePlayConfigKey(InputEventKey keyEvent)
    {
        if (keyEvent.Echo) return;

        // Escape and Enter mirror the per-page Back / forward buttons:
        // on the player page Enter advances to map setup and Escape
        // returns to the landing menu; on the map page Enter starts the game
        // and Escape returns to player setup.
        bool onPlayerPage = _playConfigPage == PlayConfigPage.PlayerSetup;

        if (keyEvent.Keycode == Key.Escape)
        {
            if (onPlayerPage) OnBackPressed();
            else GoToPlayerPage();
            GetViewport()?.SetInputAsHandled();
            return;
        }

        if (keyEvent.Keycode != Key.Enter && keyEvent.Keycode != Key.KpEnter) return;

        if (onPlayerPage)
        {
            OnPlayerPageForward();
        }
        else
        {
            // The Load Game dialog handles its own input via the Window focus
            // chain, so when it's open _UnhandledInput won't see the key.
            OnStartPressed();
        }
        // OnStartPressed queues a scene change; if the input event is
        // delivered after Godot has already orphaned this node from the
        // tree, GetViewport() returns null. Null-conditional keeps the
        // handler quiet — the scene swap proceeds either way.
        GetViewport()?.SetInputAsHandled();
    }

    private void HandleLandingKey(InputEventKey keyEvent)
    {
        if (keyEvent.Echo) return;
        // Escape on the landing page acts like clicking Exit — pops the
        // quit-confirmation dialog. (Once the dialog is open it grabs
        // input focus, so a second Escape cancels it rather than reaching
        // here.)
        if (keyEvent.Keycode == Key.Escape)
        {
            OnExitPressed();
            GetViewport()?.SetInputAsHandled();
            return;
        }
        if (keyEvent.Keycode != Key.Enter && keyEvent.Keycode != Key.KpEnter) return;
        // Mirror button state: only fire if Play is actually clickable.
        if (_landingPlayButton != null && !_landingPlayButton.Disabled)
        {
            OnPlayPressed();
            GetViewport()?.SetInputAsHandled();
        }
    }

    private void OnStartPressed()
    {
        // Freeform games never record campaign results — clear any
        // leftover campaign context from a prior launch.
        GameSettings.CampaignLevel = null;
        GameSettings.CalendarDate = null;

        // Persist the dropdown selections — kinds and per-slot difficulty
        // always come from this panel (saved maps don't carry per-color
        // roles). Difficulty is stored per-slot so mixed
        // configurations land directly on the roster and round-trip
        // through the save.
        PersistRosterSelections();
        Log.Info(Log.LogCategory.Input,
            "MainMenu: start — " + string.Join(", ",
                GameSettings.PlayerConfig.Select((config, i) =>
                    $"{config.Name}={GameSettings.PlayerKinds[i]}/{GameSettings.Difficulties[i]}")));

        // Procedural map flow (loading a saved starting map is its own branch
        // off the source chooser): hand the previewed seed to the game.
        GameSettings.MasterSeed = _previewSeed;
        Log.Debug(Log.LogCategory.Input,
            $"MainMenu: start seed={SeedFormat.ToHex(_previewSeed)}");
        GetTree().ChangeSceneToFile("res://scenes/main.tscn");
    }
}
