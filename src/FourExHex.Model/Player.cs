// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;

/// <summary>
/// What kind of agent controls a player slot. Human means the
/// controller waits for input; Computer is automatically driven by
/// <see cref="ComputerAi"/> via <see cref="AiDispatcher"/>.
/// </summary>
public enum PlayerKind
{
    Human,
    Computer,

    /// <summary>
    /// An empty slot: this color does not take part in the game.
    /// <see cref="Player.BuildRoster"/> filters <c>None</c> slots out entirely,
    /// so a <c>None</c> player never enters a live <see cref="TurnState"/> —
    /// it owns no capital, never takes a turn, and is excluded from the win
    /// check. The value exists only as roster-build input and as map-save
    /// metadata (a starting map bakes each color's kind, including which are
    /// <c>None</c>). Lets a match run with 2–6 players.
    /// </summary>
    None,

    /// <summary>
    /// The world itself: the seventh seat at the end of every rotation,
    /// represented by the <see cref="Player.Neutral"/> singleton. Never a
    /// roster slot — <see cref="TurnState"/> synthesizes the seat after the
    /// colored players. Neutral's turn runs tree growth, upkeep, and any
    /// viking-raider actions for <see cref="PlayerId.None"/>-owned pieces.
    /// </summary>
    Neutral,
}

/// <summary>
/// A player in the game. Identified by a Godot-free <see cref="PlayerId"/>
/// (its slot in the roster). The display color is a pure view concern the
/// Godot layer maps from <see cref="Id"/>; the model never carries it. The
/// <see cref="Kind"/> field determines who drives the player's turn:
/// a human (wait for input) or one of the available AIs.
/// </summary>
public class Player
{
    public string Name { get; }
    public PlayerId Id { get; }
    public PlayerKind Kind { get; }

    /// <summary>
    /// Difficulty lever: what this player pays to buy units and towers, via
    /// <see cref="DifficultyRules.UnitBaseCost"/> /
    /// <see cref="DifficultyRules.TowerCost"/>. Default
    /// <see cref="Difficulty.Soldier"/> = the baseline AIs always play at.
    /// Consumed by <see cref="PurchaseRules"/> and the AI buy gates.
    /// </summary>
    public Difficulty Difficulty { get; }

    /// <summary>
    /// Convenience: true iff this slot is computer-controlled.
    /// Equivalent to <c>Kind == PlayerKind.Computer</c>. Used by
    /// <see cref="GameController"/>'s "auto-drive AI players" loop.
    /// </summary>
    public bool IsAi => Kind != PlayerKind.Human;

    /// <summary>
    /// The singleton player behind the neutral seat: owns
    /// <see cref="PlayerId.None"/> pieces (unclaimed land, landed raiders)
    /// and is AI-driven (<see cref="VikingAi"/> chooses its actions).
    /// Never appears in <see cref="TurnState.Players"/>.
    /// </summary>
    public static readonly Player Neutral =
        new("Neutral", PlayerId.None, PlayerKind.Neutral);

    public Player(string name, PlayerId id, PlayerKind kind = PlayerKind.Human, Difficulty difficulty = Difficulty.Soldier)
    {
        Name = name;
        Id = id;
        Kind = kind;
        Difficulty = difficulty;
    }

    /// <summary>
    /// Convenience constructor used by tests that only care whether a
    /// slot is human or computer-controlled. Maps <c>isAi: true</c> to
    /// <see cref="PlayerKind.Computer"/>.
    /// </summary>
    public Player(string name, PlayerId id, bool isAi)
        : this(name, id, isAi ? PlayerKind.Computer : PlayerKind.Human)
    {
    }

    /// <summary>
    /// Build the canonical 6-player roster the game scene uses,
    /// mapping each slot's <see cref="PlayerKind"/> from
    /// <see cref="GameSettings.PlayerKinds"/>. Falls back to
    /// <see cref="PlayerKind.Computer"/> for any slot the kinds array
    /// doesn't cover (defense in depth — the array is the same length
    /// as <see cref="GameSettings.PlayerConfig"/>, so this branch is
    /// unreachable unless someone shortens one without the other).
    /// </summary>
    public static List<Player> BuildRoster()
    {
        var players = new List<Player>();
        for (int i = 0; i < GameSettings.PlayerConfig.Length; i++)
        {
            string name = GameSettings.PlayerConfig[i].Name;
            PlayerKind kind = i < GameSettings.PlayerKinds.Length
                ? GameSettings.PlayerKinds[i]
                : PlayerKind.Computer;
            // A None slot is absent from the match: skip it so the
            // roster compacts to the active players only. Survivors keep their
            // original slot index via PlayerId.FromIndex(i), so display colors
            // (PlayerPalette indexes PlayerConfig by Id.Index) stay correct.
            if (kind == PlayerKind.None) continue;
            Difficulty difficulty = i < GameSettings.Difficulties.Length
                ? GameSettings.Difficulties[i]
                : Difficulty.Soldier;
            players.Add(new Player(name, PlayerId.FromIndex(i), kind, difficulty));
        }
        return players;
    }

    /// <summary>
    /// Build the same 6-slot roster but force every slot to
    /// <see cref="PlayerKind.Human"/>. The map editor and tutorial
    /// builder scenes use this to suppress AI turn-driving while
    /// they share the play harness for previews/recordings.
    /// </summary>
    public static List<Player> BuildAllHumanRoster()
    {
        var players = new List<Player>();
        for (int i = 0; i < GameSettings.PlayerConfig.Length; i++)
        {
            string name = GameSettings.PlayerConfig[i].Name;
            players.Add(new Player(name, PlayerId.FromIndex(i), PlayerKind.Human));
        }
        return players;
    }

    /// <summary>
    /// Build the roster for a campaign level — a deterministic, per-level subset
    /// of 2–6 colors with the single human at
    /// <see cref="CampaignProgress.HumanColorSlotForLevel"/> carrying the level's
    /// tier difficulty (<see cref="CampaignProgress.DifficultyForLevel"/>), every
    /// other active slot a Soldier Computer. The compact roster keeps each
    /// player's original color slot (`PlayerId.FromIndex`). Derived purely from
    /// the level (never the freeform <see cref="GameSettings.PlayerKinds"/>), so
    /// the same level always plays the same players and a campaign launch can't
    /// change your New Game default.
    /// </summary>
    public static List<Player> BuildCampaignRoster(int level) =>
        BuildLadderRoster(
            CampaignProgress.ActiveColorSlotsForLevel(level),
            CampaignProgress.HumanColorSlotForLevel(level),
            CampaignProgress.DifficultyForLevel(level));

    /// <summary>
    /// Build the roster for a calendar day — the day's deterministic 3–6
    /// colors with the single human at <see cref="CalendarDay.HumanColorSlotFor"/>
    /// at <see cref="CalendarDay.HumanDifficulty"/> (Soldier, the same for
    /// everyone), every other active slot a Soldier Computer.
    /// </summary>
    public static List<Player> BuildCalendarRoster(DateOnly date) =>
        BuildLadderRoster(
            CalendarDay.ActiveColorSlotsFor(date),
            CalendarDay.HumanColorSlotFor(date),
            CalendarDay.HumanDifficulty);

    /// <summary>
    /// The one-human ladder roster shared by the campaign and the calendar:
    /// every slot in <paramref name="activeSlots"/> (ascending color slots)
    /// joins, the single human at <paramref name="humanSlot"/> carrying
    /// <paramref name="humanDifficulty"/>, every other active slot a Soldier
    /// Computer. The compact roster keeps each player's original color slot
    /// (`PlayerId.FromIndex`) and never touches the freeform
    /// <see cref="GameSettings.PlayerKinds"/>.
    /// </summary>
    public static List<Player> BuildLadderRoster(
        IReadOnlyList<int> activeSlots, int humanSlot, Difficulty humanDifficulty)
    {
        var players = new List<Player>();
        foreach (int slot in activeSlots)
        {
            bool isHuman = slot == humanSlot;
            players.Add(new Player(
                GameSettings.PlayerConfig[slot].Name,
                PlayerId.FromIndex(slot),
                isHuman ? PlayerKind.Human : PlayerKind.Computer,
                isHuman ? humanDifficulty : Difficulty.Soldier));
        }
        return players;
    }
}
