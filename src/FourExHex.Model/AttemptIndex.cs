// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FourExHex.Model;

/// <summary>
/// One row of an attempt index: enough to rank attempts by recency and
/// tell finished from unfinished without opening the gzipped file. The
/// <see cref="Key"/> is the ladder's integer identity for the level — the
/// level number (0..255) for the campaign, <see cref="CalendarDay.Key"/> for
/// the calendar.
/// </summary>
public readonly record struct AttemptEntry(
    int Key, long SavedAtUnix, int TurnNumber, int? WinnerIndex)
{
    public bool IsFinished => WinnerIndex != null;
}

/// <summary>
/// A ladder's recency index sidecar (<c>user://campaign_attempts.json</c>,
/// <c>user://calendar_attempts.json</c>), one entry per level with a stored
/// attempt. It exists so the landing page's Resume pick
/// (<see cref="ResumeTarget.Pick"/>) never has to inflate every attempt
/// file; the attempt file stays authoritative when a level is opened.
/// Mutate via <see cref="Set"/> / <see cref="Remove"/>.
/// </summary>
public sealed class AttemptIndex
{
    private readonly Dictionary<int, AttemptEntry> _byKey = new();

    public IReadOnlyCollection<AttemptEntry> Entries => _byKey.Values;

    public void Set(AttemptEntry entry) => _byKey[entry.Key] = entry;

    public bool Remove(int key) => _byKey.Remove(key);

    /// <summary>
    /// Tolerant read, like <see cref="CampaignProgress.FromStatuses"/>:
    /// keys the ladder rejects (<paramref name="keyIsValid"/>) are dropped,
    /// duplicate keys keep the newest <c>SavedAtUnix</c>, negative timestamps
    /// and turns clamp to zero.
    /// </summary>
    public static AttemptIndex FromEntries(IEnumerable<AttemptEntry>? entries, Func<int, bool> keyIsValid)
    {
        var index = new AttemptIndex();
        if (entries == null) return index;
        foreach (AttemptEntry raw in entries)
        {
            if (!keyIsValid(raw.Key)) continue;
            var entry = new AttemptEntry(
                raw.Key, Math.Max(0, raw.SavedAtUnix), Math.Max(0, raw.TurnNumber), raw.WinnerIndex);
            if (index._byKey.TryGetValue(entry.Key, out AttemptEntry existing)
                && existing.SavedAtUnix >= entry.SavedAtUnix)
            {
                continue;
            }
            index._byKey[entry.Key] = entry;
        }
        return index;
    }
}

/// <summary>
/// JSON (de)serialization for <see cref="AttemptIndex"/>. Same posture as
/// <see cref="CampaignSerializer"/>: unreadable input throws (the store
/// catches and rebuilds), readable damage degrades via
/// <see cref="AttemptIndex.FromEntries"/>. An entry's key is written as
/// <c>Key</c>; a file written as <c>Level</c> (the campaign index's earlier
/// spelling) still reads.
/// </summary>
public static class AttemptIndexSerializer
{
    public const int CurrentFormatVersion = 1;

    public static string Serialize(AttemptIndex index)
    {
        var data = new AttemptIndexData
        {
            FormatVersion = CurrentFormatVersion,
            Entries = index.Entries
                .OrderBy(e => e.Key)
                .Select(e => new AttemptEntryData
                {
                    Key = e.Key,
                    SavedAtUnix = e.SavedAtUnix,
                    TurnNumber = e.TurnNumber,
                    WinnerIndex = e.WinnerIndex,
                })
                .ToList(),
        };
        return JsonSerializer.Serialize(data, FourExHexJsonContext.Default.AttemptIndexData);
    }

    public static AttemptIndex Deserialize(string json, Func<int, bool> keyIsValid)
    {
        AttemptIndexData? data = JsonSerializer.Deserialize(
            json, FourExHexJsonContext.Default.AttemptIndexData);
        if (data == null)
        {
            throw new InvalidOperationException("Attempt index is empty or malformed.");
        }
        if (data.FormatVersion is < 1 or > CurrentFormatVersion)
        {
            throw new InvalidOperationException(
                $"Unsupported attempt index version {data.FormatVersion} " +
                $"(expected 1..{CurrentFormatVersion}).");
        }
        return AttemptIndex.FromEntries(
            data.Entries?
                .Where(d => (d.Key ?? d.Level) != null)
                .Select(d => new AttemptEntry(
                    (d.Key ?? d.Level)!.Value, d.SavedAtUnix, d.TurnNumber, d.WinnerIndex)),
            keyIsValid);
    }
}

/// <summary>Wire DTO for <see cref="AttemptIndexSerializer"/>.</summary>
public sealed class AttemptIndexData
{
    public int FormatVersion { get; set; }
    public List<AttemptEntryData>? Entries { get; set; }
}

public sealed class AttemptEntryData
{
    public int? Key { get; set; }
    /// <summary>The campaign index's earlier spelling of <see cref="Key"/>;
    /// read when <see cref="Key"/> is absent, never written.</summary>
    public int? Level { get; set; }
    public long SavedAtUnix { get; set; }
    public int TurnNumber { get; set; }
    public int? WinnerIndex { get; set; }
}
