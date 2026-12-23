// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// File-system layer for save games. Wraps Godot's <see cref="FileAccess"/>
/// and <see cref="DirAccess"/> against the <c>user://saves/</c> folder
/// (resolves to <c>~/Library/Application Support/Godot/app_userdata/FourExHex/saves/</c>
/// on macOS).
///
/// Test-excluded — depends on Godot's resource paths. The pure C# work
/// (DTOs, JSON encode/decode) lives in <see cref="SaveSerializer"/> and
/// IS tested.
/// </summary>
public sealed class SaveStore
{
    public const string SaveDirectory = "user://saves/";
    public const string MapsDirectory = "user://maps/";
    public const string TutorialsDirectory = "user://tutorials/";
    // Read-only directory shipped with the game (e.g. tutorial map).
    // res:// resolves into the PCK in exported builds and into the
    // project tree in the editor — FileAccess handles both transparently.
    public const string BundledMapsDirectory = "res://tutorials/";
    // Authored starting maps shipped with the game, named by
    // StartingMapCatalog (never directory-scanned — res:// listing is
    // unreliable inside an exported PCK; reading known paths is fine).
    public const string BundledStartingMapsDirectory = "res://maps/";
    public const string AutosaveSlotName = "autosave";
    // Per-level campaign attempts (issue #259): one gzipped save per level,
    // level_XX.json.gz, written on the autosave cadence plus at game end.
    // Independent of SaveDirectory so a campaign attempt and the freeform
    // autosave never clobber each other.
    public const string CampaignAttemptsDirectory = "user://campaign_saves/";
    // Per-day calendar attempts: the same shape keyed by date, day_yyyyMMdd.json.gz.
    public const string CalendarAttemptsDirectory = "user://calendar_saves/";
    private const string CompressedSaveExtension = ".json.gz";
    // Map-sharing staging dirs (issue #92). Export holds files being handed
    // to the OS share sheet; Import is the drop folder users copy .fxhmap
    // files into on platforms without a native file picker (visible in the
    // iOS Files app via the accessible_from_files_app export flag).
    public const string ExportDirectory = "user://export/";
    public const string ImportDirectory = "user://import/";
    public const string MapFileExtension =
        FourExHex.Controller.ShareReceiveRules.MapFileExtension;
    private const string SaveExtension = ".json";

    /// <summary>
    /// Write the autosave slot. Called from <see cref="Main"/> on every
    /// <see cref="GameController.HumanTurnStarted"/> event.
    /// </summary>
    public void WriteAutosave(
        GameState state,
        int masterSeed,
        IReadOnlyList<Player> players,
        int maxTurnNumber,
        string? originMapName = null,
        IReadOnlyDictionary<PlayerId, int>? claimVictoryPromptedHighestThreshold = null,
        Replay? replay = null,
        int? campaignLevel = null,
        DateOnly? calendarDate = null)
    {
        WriteSlot(AutosaveSlotName, state, masterSeed, players, maxTurnNumber,
            originMapName, claimVictoryPromptedHighestThreshold, replay, campaignLevel, calendarDate);
    }

    /// <summary>
    /// Write a manual save slot. <paramref name="slotName"/> is sanitized
    /// to safe filename chars; the displayed slot name and file basename
    /// are the sanitized form so the load picker matches what the user
    /// typed (modulo special chars).
    /// </summary>
    public void WriteSlot(
        string slotName,
        GameState state,
        int masterSeed,
        IReadOnlyList<Player> players,
        int maxTurnNumber,
        string? originMapName = null,
        IReadOnlyDictionary<PlayerId, int>? claimVictoryPromptedHighestThreshold = null,
        Replay? replay = null,
        int? campaignLevel = null,
        DateOnly? calendarDate = null)
    {
        WriteSlotIn(SaveDirectory, slotName, state, masterSeed, players,
            maxTurnNumber, originMapName, claimVictoryPromptedHighestThreshold, replay,
            campaignLevel, calendarDate);
    }

    /// <summary>
    /// Persist a "starting map" from the editor. Same JSON format as a
    /// regular save but written to <see cref="MapsDirectory"/> so it
    /// shows up separately, and the caller is expected to construct
    /// <paramref name="state"/> with TurnNumber == 0 — the on-disk
    /// marker that distinguishes a starting map from an in-progress
    /// game when we add a "Load Map" entry point.
    /// </summary>
    public void WriteMapSlot(
        string slotName,
        GameState state,
        int masterSeed,
        IReadOnlyList<Player> players,
        string? author = null)
    {
        EnsureDirectory(MapsDirectory);
        string sanitized = SanitizeSlotName(slotName);
        string json = SaveSerializer.SerializeMap(state, masterSeed, players, sanitized,
            author: author);
        AtomicWrite(MapsDirectory, sanitized, json);
    }

    /// <summary>
    /// Persist an imported map payload that already passed
    /// <see cref="MapImport.Validate"/> (which sanitized and
    /// collision-resolved <paramref name="finalName"/> and rewrote the
    /// JSON's SlotName to match). The extra Sanitize here is belt-and-braces
    /// against a caller handing an unvalidated name.
    /// </summary>
    public void ImportMap(string normalizedJson, string finalName)
    {
        EnsureDirectory(MapsDirectory);
        string sanitized = SanitizeSlotName(finalName);
        AtomicWrite(MapsDirectory, sanitized, normalizedJson);
        Log.Info(Log.LogCategory.Share,
            $"[share] import wrote '{sanitized}' ({normalizedJson.Length} chars)");
    }

    /// <summary>
    /// Stage a <c>.fxhmap</c> payload for the OS share sheet. Returns the
    /// absolute (globalized) path the share plugin needs.
    /// </summary>
    public string WriteExportTemp(string fileName, string json)
    {
        EnsureDirectory(ExportDirectory);
        string path = ExportDirectory + fileName;
        using FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (f == null)
        {
            throw new System.IO.IOException(
                $"Could not open {path} for writing: {FileAccess.GetOpenError()}");
        }
        f.StoreString(json);
        return ProjectSettings.GlobalizePath(path);
    }

    /// <summary>
    /// Create-if-missing and list the import drop folder's <c>.fxhmap</c>
    /// files (sorted for a stable listing). Creating the folder up front is
    /// what makes it appear in the iOS Files app for users to drop into.
    /// </summary>
    public IReadOnlyList<string> ListImportFolder()
    {
        EnsureDirectory(ImportDirectory);
        var names = new List<string>();
        using DirAccess dir = DirAccess.Open(ImportDirectory)!;
        if (dir == null) return names;
        dir.ListDirBegin();
        for (string name = dir.GetNext(); name.Length > 0; name = dir.GetNext())
        {
            if (dir.CurrentIsDir()) continue;
            if (!name.EndsWith(MapFileExtension, System.StringComparison.OrdinalIgnoreCase))
                continue;
            names.Add(name);
        }
        dir.ListDirEnd();
        names.Sort(System.StringComparer.OrdinalIgnoreCase);
        return names;
    }

    /// <summary>
    /// The name-collision set for <see cref="MapImport.Validate"/>: every
    /// user map basename plus the bundled catalog names, so an import can
    /// never overwrite a local map nor shadow a shipped one.
    /// </summary>
    public IReadOnlyCollection<string> UserMapNames()
    {
        var names = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        if (DirAccess.DirExistsAbsolute(MapsDirectory))
        {
            using DirAccess dir = DirAccess.Open(MapsDirectory)!;
            dir.ListDirBegin();
            for (string name = dir.GetNext(); name.Length > 0; name = dir.GetNext())
            {
                if (dir.CurrentIsDir()) continue;
                if (!name.EndsWith(SaveExtension)) continue;
                names.Add(name.Substring(0, name.Length - SaveExtension.Length));
            }
            dir.ListDirEnd();
        }
        foreach (string bundled in StartingMapCatalog.Names) names.Add(bundled);
        return names;
    }

    /// <summary>
    /// Persist a tutorial to <see cref="TutorialsDirectory"/>. Mirrors
    /// <see cref="WriteMapSlot"/>'s shape — same JSON format (turn 0
    /// marker via <see cref="SaveSerializer.SerializeMap"/>) plus the
    /// optional Tutorial block. The map state is the *starting* map
    /// the tutorial plays out on; the dev paints it in Map Edit mode.
    /// </summary>
    public void WriteTutorial(
        string slotName,
        GameState mapState,
        int masterSeed,
        IReadOnlyList<Player> players,
        Tutorial tutorial)
    {
        EnsureDirectory(TutorialsDirectory);
        string sanitized = SanitizeSlotName(slotName);
        string json = SaveSerializer.SerializeMap(mapState, masterSeed, players, sanitized, tutorial);
        AtomicWrite(TutorialsDirectory, sanitized, json);
    }

    private static void WriteSlotIn(
        string directory,
        string slotName,
        GameState state,
        int masterSeed,
        IReadOnlyList<Player> players,
        int maxTurnNumber,
        string? originMapName,
        IReadOnlyDictionary<PlayerId, int>? claimVictoryPromptedHighestThreshold,
        Replay? replay,
        int? campaignLevel,
        DateOnly? calendarDate)
    {
        EnsureDirectory(directory);
        string sanitized = SanitizeSlotName(slotName);
        string json = SerializeSlot(state, masterSeed, players, sanitized, maxTurnNumber,
            originMapName, claimVictoryPromptedHighestThreshold, replay, campaignLevel,
            winnerIndex: null, calendarDate: calendarDate);
        AtomicWrite(directory, sanitized, json);
    }

    /// <summary>The one in-progress-save serialize call every slot writer shares.</summary>
    private static string SerializeSlot(
        GameState state,
        int masterSeed,
        IReadOnlyList<Player> players,
        string sanitizedSlotName,
        int maxTurnNumber,
        string? originMapName,
        IReadOnlyDictionary<PlayerId, int>? claimVictoryPromptedHighestThreshold,
        Replay? replay,
        int? campaignLevel,
        int? winnerIndex,
        DateOnly? calendarDate = null) =>
        SaveSerializer.Serialize(
            state, masterSeed, players, sanitizedSlotName, maxTurnNumber,
            originMapName, claimVictoryPromptedHighestThreshold,
            tutorial: null,
            replay: replay,
            campaignLevel: campaignLevel,
            winnerIndex: winnerIndex,
            calendarDate: calendarDate);

    // --- Campaign attempts --------------------------------------------------

    /// <summary>
    /// Write a level's stored attempt: the normal in-progress save payload
    /// (with <paramref name="winnerIndex"/> set once the game has ended),
    /// gzipped, into <see cref="CampaignAttemptsDirectory"/>. Returns
    /// (raw, compressed) byte counts for the caller's log line. Throws on
    /// I/O failure like <see cref="WriteSlot"/>.
    /// </summary>
    public (int RawBytes, int CompressedBytes) WriteCampaignAttempt(
        int level,
        GameState state,
        int masterSeed,
        IReadOnlyList<Player> players,
        int maxTurnNumber,
        IReadOnlyDictionary<PlayerId, int>? claimVictoryPromptedHighestThreshold,
        Replay? replay,
        int? winnerIndex) =>
        WriteAttemptFile(CampaignAttemptsDirectory, CampaignAttemptPath(level),
            CampaignAttempts.FileNameFor(level), state, masterSeed, players, maxTurnNumber,
            claimVictoryPromptedHighestThreshold, replay, campaignLevel: level, calendarDate: null,
            winnerIndex);

    /// <summary>The calendar twin of <see cref="WriteCampaignAttempt"/>: a
    /// day's stored attempt in <see cref="CalendarAttemptsDirectory"/>.</summary>
    public (int RawBytes, int CompressedBytes) WriteCalendarAttempt(
        DateOnly date,
        GameState state,
        int masterSeed,
        IReadOnlyList<Player> players,
        int maxTurnNumber,
        IReadOnlyDictionary<PlayerId, int>? claimVictoryPromptedHighestThreshold,
        Replay? replay,
        int? winnerIndex) =>
        WriteAttemptFile(CalendarAttemptsDirectory, CalendarAttemptPath(date),
            CalendarDay.FileNameFor(date), state, masterSeed, players, maxTurnNumber,
            claimVictoryPromptedHighestThreshold, replay, campaignLevel: null, calendarDate: date,
            winnerIndex);

    private (int RawBytes, int CompressedBytes) WriteAttemptFile(
        string directory,
        string path,
        string slot,
        GameState state,
        int masterSeed,
        IReadOnlyList<Player> players,
        int maxTurnNumber,
        IReadOnlyDictionary<PlayerId, int>? claimVictoryPromptedHighestThreshold,
        Replay? replay,
        int? campaignLevel,
        DateOnly? calendarDate,
        int? winnerIndex)
    {
        EnsureDirectory(directory);
        string json = SerializeSlot(state, masterSeed, players, slot, maxTurnNumber,
            originMapName: null, claimVictoryPromptedHighestThreshold, replay,
            campaignLevel: campaignLevel, winnerIndex: winnerIndex, calendarDate: calendarDate);
        byte[] packed = SaveCompression.Compress(json);
        AtomicUserFile.WriteBytes(path, packed);
        return (System.Text.Encoding.UTF8.GetByteCount(json), packed.Length);
    }

    /// <summary>
    /// Load a level's stored attempt, or null when none is stored. Any read
    /// or parse failure (corrupt gzip, unknown FormatVersion) is a warning
    /// plus null — "no stored attempt", never a crash; the caller decides
    /// whether to drop the level's index entry.
    /// </summary>
    public LoadedSave? TryLoadCampaignAttempt(int level) =>
        TryLoadAttemptFile(CampaignAttemptPath(level),
            $"campaign attempt for level {CampaignProgress.LabelFor(level)}", Log.LogCategory.Campaign);

    /// <summary>The calendar twin of <see cref="TryLoadCampaignAttempt"/>.</summary>
    public LoadedSave? TryLoadCalendarAttempt(DateOnly date) =>
        TryLoadAttemptFile(CalendarAttemptPath(date),
            $"calendar attempt for {CalendarDay.LabelFor(date)}", Log.LogCategory.Calendar);

    private static LoadedSave? TryLoadAttemptFile(string path, string what, Log.LogCategory category)
    {
        if (!FileAccess.FileExists(path)) return null;
        try
        {
            using FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
            if (f == null)
            {
                throw new System.IO.IOException(
                    $"Could not open {path} for reading: {FileAccess.GetOpenError()}");
            }
            byte[] bytes = f.GetBuffer((long)f.GetLength());
            return SaveSerializer.Deserialize(SaveCompression.Decompress(bytes));
        }
        catch (System.Exception ex)
        {
            GD.PushWarning($"Failed to read {what}: {ex.Message}");
            Log.Warn(category, $"SaveStore: {what} unreadable ({ex.Message}) -> none");
            return null;
        }
    }

    /// <summary>Remove a level's stored attempt file. No-op when absent.</summary>
    public void DeleteCampaignAttempt(int level) => DeleteAttemptFile(CampaignAttemptPath(level));

    /// <summary>Remove a day's stored attempt file. No-op when absent.</summary>
    public void DeleteCalendarAttempt(DateOnly date) => DeleteAttemptFile(CalendarAttemptPath(date));

    private static void DeleteAttemptFile(string path)
    {
        if (!FileAccess.FileExists(path)) return;
        Error err = DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
        if (err != Error.Ok)
        {
            throw new System.IO.IOException($"Could not delete {path}: {err}");
        }
    }

    /// <summary>Levels that have an attempt file on disk (for rebuilding a
    /// missing index). Empty when the directory doesn't exist.</summary>
    public IReadOnlyList<int> ListCampaignAttemptLevels()
    {
        var levels = new List<int>();
        if (!DirAccess.DirExistsAbsolute(CampaignAttemptsDirectory)) return levels;
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            if (FileAccess.FileExists(CampaignAttemptPath(level))) levels.Add(level);
        }
        return levels;
    }

    /// <summary>File modification time (unix seconds) of a level's attempt
    /// file, or 0 when absent — the recency stamp when the index is rebuilt.</summary>
    public long CampaignAttemptSavedAtUnix(int level)
    {
        string path = CampaignAttemptPath(level);
        if (!FileAccess.FileExists(path)) return 0;
        return (long)FileAccess.GetModifiedTime(path);
    }

    /// <summary>Days that have an attempt file on disk (for rebuilding a
    /// missing index): every <c>day_yyyyMMdd.json.gz</c> whose name parses as a
    /// real date. Empty when the directory doesn't exist.</summary>
    public IReadOnlyList<DateOnly> ListCalendarAttemptDates()
    {
        var dates = new List<DateOnly>();
        if (!DirAccess.DirExistsAbsolute(CalendarAttemptsDirectory)) return dates;
        using DirAccess? dir = DirAccess.Open(CalendarAttemptsDirectory);
        if (dir == null) return dates;
        dir.ListDirBegin();
        for (string name = dir.GetNext(); name != ""; name = dir.GetNext())
        {
            if (dir.CurrentIsDir()) continue;
            if (!name.StartsWith("day_") || !name.EndsWith(CompressedSaveExtension)) continue;
            string digits = name.Substring(4, name.Length - 4 - CompressedSaveExtension.Length);
            if (int.TryParse(digits, out int key) && CalendarDay.TryFromKey(key, out DateOnly date))
            {
                dates.Add(date);
            }
        }
        dir.ListDirEnd();
        dates.Sort();
        return dates;
    }

    /// <summary>File modification time (unix seconds) of a day's attempt
    /// file, or 0 when absent.</summary>
    public long CalendarAttemptSavedAtUnix(DateOnly date)
    {
        string path = CalendarAttemptPath(date);
        if (!FileAccess.FileExists(path)) return 0;
        return (long)FileAccess.GetModifiedTime(path);
    }

    private static string CampaignAttemptPath(int level) =>
        CampaignAttemptsDirectory + CampaignAttempts.FileNameFor(level) + CompressedSaveExtension;

    private static string CalendarAttemptPath(DateOnly date) =>
        CalendarAttemptsDirectory + CalendarDay.FileNameFor(date) + CompressedSaveExtension;

    private static void AtomicWrite(string directory, string sanitized, string json) =>
        AtomicUserFile.Write(directory + sanitized + SaveExtension, json);

    /// <summary>
    /// List every slot in the save directory. Sorted by save time
    /// descending (most recent first), with the autosave slot
    /// always at the top regardless of timestamp.
    /// </summary>
    public IReadOnlyList<SaveSlotInfo> ListSlots() => ListSlotsIn(SaveDirectory);

    /// <summary>List every starting map in <see cref="MapsDirectory"/>.</summary>
    public IReadOnlyList<SaveSlotInfo> ListMaps() => ListSlotsIn(MapsDirectory);

    private IReadOnlyList<SaveSlotInfo> ListSlotsIn(string directory)
    {
        var infos = new List<SaveSlotInfo>();
        if (!DirAccess.DirExistsAbsolute(directory))
        {
            return infos;
        }

        using DirAccess dir = DirAccess.Open(directory)!;
        dir.ListDirBegin();
        for (string name = dir.GetNext(); name.Length > 0; name = dir.GetNext())
        {
            if (dir.CurrentIsDir()) continue;
            if (!name.EndsWith(SaveExtension)) continue;
            string slot = name.Substring(0, name.Length - SaveExtension.Length);
            SaveSlotInfo? info = TryReadHeader(directory, slot);
            if (info != null) infos.Add(info);
        }
        dir.ListDirEnd();

        infos.Sort((a, b) =>
        {
            if (a.IsAutosave && !b.IsAutosave) return -1;
            if (!a.IsAutosave && b.IsAutosave) return 1;
            return b.SavedAtUnix.CompareTo(a.SavedAtUnix);
        });
        return infos;
    }

    /// <summary>
    /// Load a slot by sanitized name. Throws if the file is missing or
    /// the format version doesn't match.
    /// </summary>
    public LoadedSave LoadSlot(string slotName) => LoadSlotIn(SaveDirectory, slotName);

    /// <summary>Load a starting map by sanitized name from <see cref="MapsDirectory"/>.</summary>
    public LoadedSave LoadMap(string slotName) => LoadSlotIn(MapsDirectory, slotName);

    /// <summary>Load a map shipped with the game from <see cref="BundledMapsDirectory"/>.</summary>
    public LoadedSave LoadBundledMap(string slotName) => LoadSlotIn(BundledMapsDirectory, slotName);

    /// <summary>Load an authored starting map shipped with the game from
    /// <see cref="BundledStartingMapsDirectory"/> (res://maps/). The shipped
    /// set is named by <see cref="StartingMapCatalog"/>.</summary>
    public LoadedSave LoadBundledStartingMap(string slotName) =>
        LoadSlotIn(BundledStartingMapsDirectory, slotName);

    /// <summary>
    /// The Load Starting Map listing: the user's maps (recency-sorted,
    /// as <see cref="ListMaps"/>) plus the bundled catalog maps not
    /// shadowed by a same-named user map, each header-read from
    /// <see cref="BundledStartingMapsDirectory"/> and flagged
    /// <see cref="SaveSlotInfo.IsBundled"/>. Catalog-driven rather than a
    /// res:// directory scan — listing inside an exported PCK is
    /// unreliable; reading known paths is not.
    /// </summary>
    public IReadOnlyList<SaveSlotInfo> ListStartingMaps()
    {
        IReadOnlyList<SaveSlotInfo> merged = StartingMapCatalog.MergeWithUser(
            ListMaps(),
            name => TryReadHeader(BundledStartingMapsDirectory, name, isBundled: true));
        Log.Debug(Log.LogCategory.LevelDesign,
            $"[maps] starting-map list: {merged.Count} total, "
            + $"{merged.Count(i => i.IsBundled)} bundled");
        return merged;
    }

    /// <summary>Load a tutorial by sanitized name from <see cref="TutorialsDirectory"/>.</summary>
    public LoadedSave LoadTutorial(string slotName) => LoadSlotIn(TutorialsDirectory, slotName);

    /// <summary>Load a tutorial shipped with the game from
    /// <see cref="BundledMapsDirectory"/> (res://tutorials/). Used by the
    /// main-menu "Play Tutorial" flow, which plays a bundled tutorial the
    /// end-user never authored.</summary>
    public LoadedSave LoadBundledTutorial(string slotName) => LoadSlotIn(BundledMapsDirectory, slotName);

    /// <summary>List every tutorial in <see cref="TutorialsDirectory"/>.</summary>
    public IReadOnlyList<SaveSlotInfo> ListTutorials() => ListSlotsIn(TutorialsDirectory);

    /// <summary>
    /// Slot names of the demo-replay tutorials shipped with the game:
    /// the <c>demo_*</c> subset of <see cref="BundledMapsDirectory"/>
    /// (see <see cref="DemoCatalog"/>). Names only — the demo picker
    /// doesn't need headers, and bundled files carry no timestamps.
    /// </summary>
    public IReadOnlyList<string> ListBundledDemoNames()
    {
        using DirAccess? dir = DirAccess.Open(BundledMapsDirectory);
        if (dir == null) return new List<string>();

        var fileNames = new List<string>();
        dir.ListDirBegin();
        for (string name = dir.GetNext(); name.Length > 0; name = dir.GetNext())
        {
            if (!dir.CurrentIsDir()) fileNames.Add(name);
        }
        dir.ListDirEnd();
        return DemoCatalog.FilterDemoNames(fileNames);
    }

    /// <summary>
    /// Load a starting map by name from wherever it lives: the user maps
    /// directory, the bundled starting maps (res://maps/), or the bundled
    /// tutorials directory (some saves' origin maps are tutorial files).
    /// User maps win on name collision, mirroring
    /// <see cref="ListStartingMaps"/>'s shadowing.
    /// </summary>
    public LoadedSave LoadStartingMap(string slotName)
    {
        string sanitized = SanitizeSlotName(slotName);
        string source =
            FileAccess.FileExists(MapsDirectory + sanitized + SaveExtension) ? "user"
            : FileAccess.FileExists(BundledStartingMapsDirectory + sanitized + SaveExtension) ? "bundled"
            : "tutorial";
        Log.Debug(Log.LogCategory.LevelDesign,
            $"[maps] load starting map '{sanitized}' -> {source}");
        return source switch
        {
            "user" => LoadMap(slotName),
            "bundled" => LoadBundledStartingMap(slotName),
            _ => LoadBundledMap(slotName),
        };
    }

    private LoadedSave LoadSlotIn(string directory, string slotName)
    {
        string sanitized = SanitizeSlotName(slotName);
        string path = directory + sanitized + SaveExtension;
        if (!FileAccess.FileExists(path))
        {
            throw new System.IO.FileNotFoundException(
                $"Slot '{sanitized}' not found at {path}.");
        }
        using FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Read)!;
        if (f == null)
        {
            throw new System.IO.IOException(
                $"Could not open {path} for reading: {FileAccess.GetOpenError()}");
        }
        string json = f.GetAsText();
        return SaveSerializer.Deserialize(json);
    }

    private SaveSlotInfo? TryReadHeader(string directory, string slotName,
        bool isBundled = false)
    {
        string path = directory + slotName + SaveExtension;
        try
        {
            using FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
            if (f == null) return null;
            string json = f.GetAsText();
            // Reuse Deserialize for header info — saves are small
            // enough that we don't need a streaming header parser.
            LoadedSave save = SaveSerializer.Deserialize(json);
            // Pull SavedAt out of the raw DTO since LoadedSave doesn't
            // surface it (we only need it here for slot listing). Source-gen
            // path (FourExHexJsonContext) so this survives iOS AOT, where
            // reflection-based deserialization throws.
            using System.IO.MemoryStream ms = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
            SaveData? data = System.Text.Json.JsonSerializer.Deserialize(ms, FourExHex.Model.FourExHexJsonContext.Default.SaveData);
            long savedAt = data?.SavedAtUnix ?? 0;
            return new SaveSlotInfo(
                slotName: save.SlotName,
                savedAtUnix: savedAt,
                turnNumber: save.State.Turns.TurnNumber,
                isAutosave: save.SlotName == AutosaveSlotName,
                isBundled: isBundled,
                author: save.Author);
        }
        catch (System.Exception ex)
        {
            GD.PushWarning($"Failed to read save header for '{slotName}': {ex.Message}");
            return null;
        }
    }

    /// <summary>Create-if-missing, throwing on failure. Public so callers
    /// that write into one of the <c>user://</c> dirs above without going
    /// through a Write* helper (<see cref="BugReportBundle"/> packs a zip
    /// straight into <see cref="ExportDirectory"/>) share this one
    /// implementation.</summary>
    public static void EnsureDirectory(string directory)
    {
        if (DirAccess.DirExistsAbsolute(directory)) return;
        Error err = DirAccess.MakeDirRecursiveAbsolute(directory);
        if (err != Error.Ok)
        {
            throw new System.IO.IOException(
                $"Could not create directory {directory}: {err}");
        }
    }

    /// <summary>
    /// See <see cref="SaveNames.Sanitize"/> — shared with the headless
    /// level-design CLI so both produce identical on-disk names.
    /// </summary>
    public static string SanitizeSlotName(string raw) => SaveNames.Sanitize(raw);
}
