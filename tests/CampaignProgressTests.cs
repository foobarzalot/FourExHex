// SPDX-License-Identifier: MIT
// Copyright (c) 2026 FooBarzalot
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace FourExHex.Tests;

/// <summary>
/// Tests for <see cref="CampaignProgress"/>: the 256-level
/// campaign ladder model. Status transitions (Won is terminal),
/// derived stats (won counts, next-up), the tier → <see cref="Difficulty"/>
/// mapping, hex labels, and the identity level → seed mapping.
/// </summary>
public class CampaignProgressTests
{
    [Fact]
    public void FreshProgress_AllUntried_NextUpIsZero()
    {
        var p = new CampaignProgress();

        Assert.Equal(0, p.WonCount);
        Assert.Equal(0, p.NextUp);
        Assert.All(Enumerable.Range(0, CampaignProgress.LevelCount),
            i => Assert.Equal(CampaignLevelStatus.Untried, p.StatusOf(i)));
    }

    // ── Launch: Untried | Lost → Underway; Won terminal ─────────

    [Fact]
    public void MarkUnderway_UntriedBecomesUnderway()
    {
        var p = new CampaignProgress();

        bool changed = p.MarkUnderway(5);

        Assert.True(changed);
        Assert.Equal(CampaignLevelStatus.Underway, p.StatusOf(5));
    }

    [Fact]
    public void MarkUnderway_LostBecomesUnderway()
    {
        // The status describes the latest attempt: relaunching a lost
        // level puts a new game underway.
        var p = new CampaignProgress();
        p.MarkLost(5);

        bool changed = p.MarkUnderway(5);

        Assert.True(changed);
        Assert.Equal(CampaignLevelStatus.Underway, p.StatusOf(5));
    }

    [Fact]
    public void MarkUnderway_UnderwayReportsNoChange()
    {
        var p = new CampaignProgress();
        p.MarkUnderway(5);

        Assert.False(p.MarkUnderway(5));
        Assert.Equal(CampaignLevelStatus.Underway, p.StatusOf(5));
    }

    [Fact]
    public void MarkUnderway_WonIsTerminal_ReplayCannotUnwin()
    {
        var p = new CampaignProgress();
        p.MarkWon(5);

        bool changed = p.MarkUnderway(5);

        Assert.False(changed);
        Assert.Equal(CampaignLevelStatus.Won, p.StatusOf(5));
    }

    // ── Game end without a human win: Untried | Underway → Lost ──

    [Fact]
    public void MarkLost_UntriedBecomesLost()
    {
        var p = new CampaignProgress();

        Assert.True(p.MarkLost(5));
        Assert.Equal(CampaignLevelStatus.Lost, p.StatusOf(5));
    }

    [Fact]
    public void MarkLost_UnderwayBecomesLost()
    {
        var p = new CampaignProgress();
        p.MarkUnderway(5);

        Assert.True(p.MarkLost(5));
        Assert.Equal(CampaignLevelStatus.Lost, p.StatusOf(5));
    }

    [Fact]
    public void MarkLost_LostReportsNoChange()
    {
        var p = new CampaignProgress();
        p.MarkLost(5);

        Assert.False(p.MarkLost(5));
        Assert.Equal(CampaignLevelStatus.Lost, p.StatusOf(5));
    }

    [Fact]
    public void MarkLost_WonIsTerminal()
    {
        var p = new CampaignProgress();
        p.MarkWon(5);

        Assert.False(p.MarkLost(5));
        Assert.Equal(CampaignLevelStatus.Won, p.StatusOf(5));
    }

    // ── Reconcile with the stored attempts ──────────────────────

    [Fact]
    public void ReconcileWithAttempts_LostWithUnfinishedAttempt_BecomesUnderway()
    {
        // A file written before Underway existed marked every launch Lost;
        // a stored unfinished game proves the level is really underway.
        var p = new CampaignProgress();
        p.MarkLost(2);
        p.MarkLost(3);   // finished attempt: stays Lost
        p.MarkWon(4);    // won: terminal, even with an unfinished attempt stored
        p.MarkLost(5);   // no attempt at all: stays Lost

        int changed = p.ReconcileWithAttempts(new[]
        {
            new AttemptEntry(2, 100, 4, null),
            new AttemptEntry(3, 100, 9, 1),
            new AttemptEntry(4, 100, 2, null),
        });

        Assert.Equal(1, changed);
        Assert.Equal(CampaignLevelStatus.Underway, p.StatusOf(2));
        Assert.Equal(CampaignLevelStatus.Lost, p.StatusOf(3));
        Assert.Equal(CampaignLevelStatus.Won, p.StatusOf(4));
        Assert.Equal(CampaignLevelStatus.Lost, p.StatusOf(5));
    }

    [Fact]
    public void ReconcileWithAttempts_NothingToFix_ReportsZero()
    {
        var p = new CampaignProgress();
        p.MarkUnderway(2);
        Assert.Equal(0, p.ReconcileWithAttempts(new[] { new AttemptEntry(2, 100, 4, null) }));
        Assert.Equal(0, p.ReconcileWithAttempts(System.Array.Empty<AttemptEntry>()));
    }

    [Fact]
    public void MarkWon_FromUntriedUnderwayAndLost()
    {
        var p = new CampaignProgress();
        p.MarkUnderway(3);
        p.MarkLost(5);

        Assert.True(p.MarkWon(3));
        Assert.True(p.MarkWon(4));
        Assert.True(p.MarkWon(5));

        Assert.Equal(CampaignLevelStatus.Won, p.StatusOf(3));
        Assert.Equal(CampaignLevelStatus.Won, p.StatusOf(4));
        Assert.Equal(CampaignLevelStatus.Won, p.StatusOf(5));
        Assert.Equal(3, p.WonCount);
    }

    [Fact]
    public void MarkWon_AlreadyWon_ReportsNoChange()
    {
        var p = new CampaignProgress();
        p.MarkWon(7);

        Assert.False(p.MarkWon(7));
        Assert.Equal(1, p.WonCount);
    }

    [Fact]
    public void NextUp_IsLowestNonWonLevel_LostOrUnderwayDoesNotAdvanceIt()
    {
        var p = new CampaignProgress();
        p.MarkWon(0);
        p.MarkWon(1);
        p.MarkLost(2); // lost — still the next target
        p.MarkWon(3);
        Assert.Equal(2, p.NextUp);

        p.MarkUnderway(2); // relaunched — still the next target
        Assert.Equal(2, p.NextUp);
    }

    [Fact]
    public void NextUp_NullWhenAllWon()
    {
        var p = new CampaignProgress();
        for (int i = 0; i < CampaignProgress.LevelCount; i++) p.MarkWon(i);

        Assert.Null(p.NextUp);
        Assert.Equal(CampaignProgress.LevelCount, p.WonCount);
    }

    [Fact]
    public void TierWonCount_SplitsAtTierBoundaries()
    {
        var p = new CampaignProgress();
        p.MarkWon(0);    // Recruit tier
        p.MarkWon(63);   // Recruit tier (last)
        p.MarkWon(64);   // Soldier tier (first)
        p.MarkWon(255);  // Commander tier (last)

        Assert.Equal(2, p.TierWonCount(0));
        Assert.Equal(1, p.TierWonCount(1));
        Assert.Equal(0, p.TierWonCount(2));
        Assert.Equal(1, p.TierWonCount(3));
    }

    [Theory]
    [InlineData(0, Difficulty.Recruit)]
    [InlineData(63, Difficulty.Recruit)]
    [InlineData(64, Difficulty.Soldier)]
    [InlineData(127, Difficulty.Soldier)]
    [InlineData(128, Difficulty.Captain)]
    [InlineData(191, Difficulty.Captain)]
    [InlineData(192, Difficulty.Commander)]
    [InlineData(255, Difficulty.Commander)]
    public void DifficultyForLevel_TierIsHighHexDigitPair(int level, Difficulty expected)
    {
        Assert.Equal(expected, CampaignProgress.DifficultyForLevel(level));
    }

    [Theory]
    [InlineData(0, "00")]
    [InlineData(10, "0A")]
    [InlineData(79, "4F")]
    [InlineData(255, "FF")]
    public void LabelFor_TwoDigitUppercaseHex(int level, string expected)
    {
        Assert.Equal(expected, CampaignProgress.LabelFor(level));
    }

    // SeedForLevel reads the baked winnable-seed table (#73): each level's
    // seed is the first candidate whose all-AI game at Soldier is won by the
    // level's hash-assigned human slot. Candidate 0 is the level number
    // itself, so a level whose original map was already winnable keeps it
    // byte-identically; the rest are re-seeded. The expectations below are
    // facts established by the CampaignWinnerSweepTests sweep/search harness.
    [Theory]
    [InlineData(9)]
    [InlineData(47)]
    public void SeedForLevel_KeepsIdentityWhereOriginalMapIsWinnable(int level)
    {
        Assert.Equal(level, CampaignProgress.SeedForLevel(level));
    }

    [Theory]
    [InlineData(23)]  // won on the next candidate after the identity seed
    [InlineData(41)]  // won on candidate 4
    [InlineData(140)] // deepest search in the table: candidate 94
    public void SeedForLevel_ReseedsLevelsWhoseOriginalMapIsNotWinnable(int level)
    {
        Assert.NotEqual(level, CampaignProgress.SeedForLevel(level));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(256)]
    public void OutOfRangeLevel_Throws(int level)
    {
        var p = new CampaignProgress();

        Assert.Throws<ArgumentOutOfRangeException>(() => p.StatusOf(level));
        Assert.Throws<ArgumentOutOfRangeException>(() => p.MarkUnderway(level));
        Assert.Throws<ArgumentOutOfRangeException>(() => p.MarkLost(level));
        Assert.Throws<ArgumentOutOfRangeException>(() => p.MarkWon(level));
        Assert.Throws<ArgumentOutOfRangeException>(() => CampaignProgress.DifficultyForLevel(level));
        Assert.Throws<ArgumentOutOfRangeException>(() => CampaignProgress.LabelFor(level));
        Assert.Throws<ArgumentOutOfRangeException>(() => CampaignProgress.ModeForLevel(level));
        Assert.Throws<ArgumentOutOfRangeException>(() => CampaignProgress.SeedForLevel(level));
    }

    // ── Per-level game mode ─────────────────────────────────────

    [Theory]
    [InlineData(0)]
    [InlineData(64)]
    [InlineData(150)]
    [InlineData(255)]
    public void ModeForLevel_IsDeterministic(int level)
    {
        Assert.Equal(CampaignProgress.ModeForLevel(level), CampaignProgress.ModeForLevel(level));
    }

    [Fact]
    public void ModeForLevel_RecruitTierIsAlwaysFreeform()
    {
        // The sea is a later-game complication — Rising Tides never appears in
        // the Recruit tier (levels 0..63).
        for (int level = 0; level < CampaignProgress.TierSize; level++)
        {
            Assert.Equal(GameMode.Freeform, CampaignProgress.ModeForLevel(level));
        }
    }

    [Fact]
    public void ModeForLevel_IntroducedInEverySoldierAndAboveTier()
    {
        // Rising Tides is introduced at Soldier and present in each higher tier.
        for (int tier = 1; tier < CampaignProgress.TierCount; tier++)
        {
            int start = tier * CampaignProgress.TierSize;
            int risingTides = 0;
            for (int level = start; level < start + CampaignProgress.TierSize; level++)
            {
                if (CampaignProgress.ModeForLevel(level) == GameMode.RisingTides) risingTides++;
            }
            Assert.True(risingTides > 0, $"tier {tier} has no Rising Tides level");
        }
    }

    [Fact]
    public void ModeForLevel_RarerThanFreeformOverall()
    {
        int risingTides = 0, freeform = 0;
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            if (CampaignProgress.ModeForLevel(level) == GameMode.RisingTides) risingTides++;
            else freeform++;
        }
        Assert.True(risingTides > 0);
        Assert.True(risingTides < freeform, $"Rising Tides ({risingTides}) not rarer than Freeform ({freeform})");
    }

    [Fact]
    public void ModeForLevel_FogOfWar_NeverInRecruitTier()
    {
        for (int level = 0; level < CampaignProgress.TierSize; level++)
        {
            Assert.NotEqual(GameMode.FogOfWar, CampaignProgress.ModeForLevel(level));
        }
    }

    [Fact]
    public void ModeForLevel_FogOfWar_PresentInEverySoldierAndAboveTier()
    {
        for (int tier = 1; tier < CampaignProgress.TierCount; tier++)
        {
            int start = tier * CampaignProgress.TierSize;
            int fog = 0;
            for (int level = start; level < start + CampaignProgress.TierSize; level++)
            {
                if (CampaignProgress.ModeForLevel(level) == GameMode.FogOfWar) fog++;
            }
            Assert.True(fog > 0, $"tier {tier} has no Fog Of War level");
        }
    }

    [Fact]
    public void ModeForLevel_FogOfWar_RarerThanFreeformOverall()
    {
        int fog = 0, freeform = 0;
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            GameMode m = CampaignProgress.ModeForLevel(level);
            if (m == GameMode.FogOfWar) fog++;
            else if (m == GameMode.Freeform) freeform++;
        }
        Assert.True(fog > 0);
        Assert.True(fog < freeform, $"Fog Of War ({fog}) not rarer than Freeform ({freeform})");
    }

    [Fact]
    public void ModeForLevel_VikingRaiders_NeverInRecruitTier()
    {
        for (int level = 0; level < CampaignProgress.TierSize; level++)
        {
            Assert.NotEqual(GameMode.VikingRaiders, CampaignProgress.ModeForLevel(level));
        }
    }

    [Fact]
    public void ModeForLevel_ExactQuotaPerModePerTier()
    {
        // The complication rotation is quota-based: every Soldier+ tier holds
        // exactly ComplicationLevelsPerModePerTier levels of each complication
        // mode — guaranteed counts, not a probabilistic draw.
        GameMode[] modes = { GameMode.RisingTides, GameMode.FogOfWar, GameMode.VikingRaiders };
        for (int tier = 1; tier < CampaignProgress.TierCount; tier++)
        {
            int start = tier * CampaignProgress.TierSize;
            foreach (GameMode mode in modes)
            {
                int count = 0;
                for (int level = start; level < start + CampaignProgress.TierSize; level++)
                {
                    if (CampaignProgress.ModeForLevel(level) == mode) count++;
                }
                Assert.True(CampaignProgress.ComplicationLevelsPerModePerTier == count,
                    $"tier {tier}: {mode} count {count} != quota {CampaignProgress.ComplicationLevelsPerModePerTier}");
            }
        }
    }

    [Theory]
    [InlineData(0, GameMode.Freeform)]    // Recruit tier — never a complication
    [InlineData(64, GameMode.Freeform)]   // Soldier tier, outside every mode slice
    [InlineData(71, GameMode.RisingTides)]
    [InlineData(78, GameMode.FogOfWar)]
    [InlineData(77, GameMode.VikingRaiders)]
    public void ModeForLevel_PinsKnownAssignments(int level, GameMode expected)
    {
        // Campaign level identity is forever: these spot pins make an accidental
        // reshuffle of the tier-seeded slice assignment a visible test failure.
        Assert.Equal(expected, CampaignProgress.ModeForLevel(level));
    }

    [Fact]
    public void ModeForLevel_AppendingAModeNeverMovesExistingAssignments()
    {
        // Modes take consecutive slices of one tier shuffle, so any prefix of
        // the rotation must assign its modes to exactly the same levels as the
        // full rotation — the guarantee that lets a future mode join without
        // invalidating existing levels' baked winnable seeds.
        GameMode[][] prefixes =
        {
            new[] { GameMode.RisingTides },
            new[] { GameMode.RisingTides, GameMode.FogOfWar },
        };
        foreach (GameMode[] prefix in prefixes)
        {
            for (int level = 0; level < CampaignProgress.LevelCount; level++)
            {
                GameMode withPrefix = CampaignProgress.ModeForLevel(level, prefix);
                if (withPrefix != GameMode.Freeform)
                    Assert.Equal(withPrefix, CampaignProgress.ModeForLevel(level));
            }
        }
    }

    // ── Per-level map-generation densities ────────────────

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(255)]
    public void MapGenOptionsForLevel_IsDeterministic(int level)
    {
        MapGenOptions a = CampaignProgress.MapGenOptionsForLevel(level);
        MapGenOptions b = CampaignProgress.MapGenOptionsForLevel(level);
        Assert.Equal(a.TreeDensity, b.TreeDensity);
        Assert.Equal(a.MountainDensity, b.MountainDensity);
        Assert.Equal(a.GoldDensity, b.GoldDensity);
        Assert.Equal(a.ClumpingFactor, b.ClumpingFactor);
        Assert.Equal(a.NeutralDensity, b.NeutralDensity);
    }

    [Fact]
    public void MapGenOptionsForLevel_VikingLevelsClumpingFlooredAt90()
    {
        // Empirically (10-game all-AI probes per clumping stop), fragmented
        // starts are near-unwinnable in Viking Raiders — AI survival jumps
        // from ~20% at clumping ≤75 to ~80% at ≥90. Viking levels clamp the
        // drawn clumping to ≥90; every other level keeps its raw draw.
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            // The raw draw, replicated verbatim: mountain, gold, tree, then
            // clumping off the same per-level rng.
            var rng = new DeterministicRng(unchecked(level * 2671 + 40503));
            rng.NextBounded(100); rng.NextBounded(100); rng.NextBounded(0, 3);
            int rawClumping = MapGenOptions.ClumpingFactorStops[
                rng.NextBounded(MapGenOptions.ClumpingFactorStops.Length)];

            int actual = CampaignProgress.MapGenOptionsForLevel(level).ClumpingFactor;
            GameMode mode = CampaignProgress.ModeForLevel(level);
            if (mode == GameMode.VikingRaiders)
                Assert.Equal(Math.Max(rawClumping, 90), actual);
            else if (mode == GameMode.FogOfWar)
                Assert.Equal(100, actual);
            else
                Assert.Equal(rawClumping, actual);
        }
    }

    [Fact]
    public void MapGenOptionsForLevel_FogLevels_ClumpingLockedAt100()
    {
        // Fog of War plays best as one compact blob per player exploring
        // fogged unclaimed land, so fog levels ignore the drawn clumping
        // entirely: every fog map is locked to 100.
        int fogLevels = 0;
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            if (CampaignProgress.ModeForLevel(level) != GameMode.FogOfWar) continue;
            fogLevels++;
            Assert.Equal(100, CampaignProgress.MapGenOptionsForLevel(level).ClumpingFactor);
        }
        Assert.True(fogLevels > 0, "Expected fog levels on the ladder");
    }

    // The clumping→unclaimed coupling: unclaimed land plays well only with
    // few, large territories, so NeutralDensity is a pure function of the
    // final clumping stop — nothing below 90 gets any.
    private static int ExpectedNeutralForClumping(int clumping) => clumping switch
    {
        90 => 50,
        95 => 60,
        100 => 75,
        _ => 0,
    };

    [Fact]
    public void MapGenOptionsForLevel_NeutralScalesWithClumping()
    {
        // Freeform and Fog of War levels derive their unclaimed share from the
        // final clumping stop; the other complication modes never get any
        // (Viking's ≥90 floor must not drag unclaimed land into that mode).
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            MapGenOptions o = CampaignProgress.MapGenOptionsForLevel(level);
            GameMode mode = CampaignProgress.ModeForLevel(level);
            int expected = mode == GameMode.Freeform || mode == GameMode.FogOfWar
                ? ExpectedNeutralForClumping(o.ClumpingFactor)
                : 0;
            Assert.Equal(expected, o.NeutralDensity);
        }
    }

    [Fact]
    public void MapGenOptionsForLevel_FogLevels_AlwaysHaveNonzeroNeutral()
    {
        // The ≥90 clumping floor puts every fog level in the nonzero band of
        // the clumping→unclaimed map: exploring neutral ground is part of the
        // fog experience on every such level.
        int fogLevels = 0;
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            if (CampaignProgress.ModeForLevel(level) != GameMode.FogOfWar) continue;
            fogLevels++;
            Assert.True(CampaignProgress.MapGenOptionsForLevel(level).NeutralDensity > 0,
                $"Fog level {level} has no unclaimed share");
        }
        Assert.True(fogLevels > 0, "Expected fog levels on the ladder");
    }

    [Fact]
    public void MapGenOptionsForLevel_VikingAndTidesLevels_NeutralZero()
    {
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            GameMode mode = CampaignProgress.ModeForLevel(level);
            if (mode != GameMode.VikingRaiders && mode != GameMode.RisingTides) continue;
            Assert.Equal(0, CampaignProgress.MapGenOptionsForLevel(level).NeutralDensity);
        }
    }

    [Fact]
    public void MapGenOptionsForLevel_ClumpingStaysWithinStops()
    {
        // Each level's clumping is drawn from the shared nonlinear stop set;
        // pin membership so a retune is a deliberate, visible change.
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            MapGenOptions o = CampaignProgress.MapGenOptionsForLevel(level);
            Assert.Contains(o.ClumpingFactor, MapGenOptions.ClumpingFactorStops);
        }
    }

    [Fact]
    public void MapGenOptionsForLevel_ClumpingVariesAcrossTheLadder()
    {
        // Clumping should genuinely vary level-to-level — and over 256 levels every
        // stop should turn up, so no clumping degree is unreachable in the campaign.
        var seen = new HashSet<int>();
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            seen.Add(CampaignProgress.MapGenOptionsForLevel(level).ClumpingFactor);
        }
        foreach (int stop in MapGenOptions.ClumpingFactorStops)
        {
            Assert.Contains(stop, seen);
        }
    }

    [Fact]
    public void MapGenOptionsForLevel_VariesAcrossTheLadder()
    {
        int mtnOn = 0, mtnOff = 0, goldOn = 0, goldOff = 0;
        var treeValues = new HashSet<int>();
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            MapGenOptions o = CampaignProgress.MapGenOptionsForLevel(level);
            if (o.MountainDensity > 0) mtnOn++; else mtnOff++;
            if (o.GoldDensity > 0) goldOn++; else goldOff++;
            treeValues.Add(o.TreeDensity);
        }
        // Mountains and gold should appear present and absent across the 256 levels —
        // neither pinned, neither absent — and tree density should genuinely vary.
        Assert.True(mtnOn > 0 && mtnOff > 0, $"mountains on={mtnOn} off={mtnOff}");
        Assert.True(goldOn > 0 && goldOff > 0, $"gold on={goldOn} off={goldOff}");
        Assert.True(treeValues.Count > 1, $"tree density did not vary: {string.Join(",", treeValues)}");
    }

    [Fact]
    public void MapGenOptionsForLevel_MountainsAndGoldAreNotPerfectlyCorrelated()
    {
        // The presence draws are independent, so the ladder should contain at
        // least one level of each of the four combinations.
        bool both = false, neither = false, mtnOnly = false, goldOnly = false;
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            MapGenOptions o = CampaignProgress.MapGenOptionsForLevel(level);
            bool mtn = o.MountainDensity > 0;
            bool gold = o.GoldDensity > 0;
            if (mtn && gold) both = true;
            else if (!mtn && !gold) neither = true;
            else if (mtn) mtnOnly = true;
            else goldOnly = true;
        }
        Assert.True(both && neither && mtnOnly && goldOnly,
            $"combos both={both} neither={neither} mtnOnly={mtnOnly} goldOnly={goldOnly}");
    }

    [Fact]
    public void MapGenOptionsForLevel_DensitiesStayWithinTheirAllowedSets()
    {
        // Mountains/gold use a single "on" density (or 0); trees vary across
        // {0, 5, 10}. Pin those sets so a retune is a deliberate, visible change.
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            MapGenOptions o = CampaignProgress.MapGenOptionsForLevel(level);
            Assert.Contains(o.MountainDensity, new[] { 0, 10 });
            Assert.Contains(o.GoldDensity, new[] { 0, 5 });
            Assert.Contains(o.TreeDensity, new[] { 0, 5, 10 });
            Assert.Contains(o.NeutralDensity, new[] { 0, 50, 60, 75 });
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(256)]
    public void MapGenOptionsForLevel_RejectsOutOfRange(int level)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CampaignProgress.MapGenOptionsForLevel(level));
    }

    // ── Per-level human slot assignment ─────────────────────────

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(171)]
    [InlineData(255)]
    public void HumanSlotForLevel_IsDeterministic(int level)
    {
        int a = CampaignProgress.HumanSlotForLevel(level, 6);
        int b = CampaignProgress.HumanSlotForLevel(level, 6);
        Assert.Equal(a, b);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public void HumanSlotForLevel_StaysInRangeForEveryLevel(int playerCount)
    {
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            int slot = CampaignProgress.HumanSlotForLevel(level, playerCount);
            Assert.InRange(slot, 0, playerCount - 1);
        }
    }

    [Fact]
    public void HumanSlotForLevel_SpreadsAcrossAllSlots()
    {
        const int playerCount = 6;
        var hit = new HashSet<int>();
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            hit.Add(CampaignProgress.HumanSlotForLevel(level, playerCount));
        }
        // Every real color slot should be the human's at least once across the
        // ladder — it must not collapse to one slot (e.g. always 0).
        Assert.Equal(playerCount, hit.Count);
    }

    [Fact]
    public void HumanSlotForLevel_DoesNotTriviallyCycle()
    {
        // Guard against accidentally shipping plain `level % playerCount`,
        // which would map levels 0..5 to exactly 0,1,2,3,4,5.
        int[] firstSix = Enumerable.Range(0, 6)
            .Select(level => CampaignProgress.HumanSlotForLevel(level, 6))
            .ToArray();
        Assert.NotEqual(new[] { 0, 1, 2, 3, 4, 5 }, firstSix);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(256)]
    public void HumanSlotForLevel_RejectsOutOfRangeLevel(int level)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CampaignProgress.HumanSlotForLevel(level, 6));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void HumanSlotForLevel_RejectsNonPositivePlayerCount(int playerCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CampaignProgress.HumanSlotForLevel(0, playerCount));
    }

    // --- Per-level roster (deterministic player count + color set) -----------

    [Theory]
    [InlineData(0)]
    [InlineData(42)]
    [InlineData(255)]
    public void PlayerCountForLevel_IsDeterministic(int level)
    {
        Assert.Equal(
            CampaignProgress.PlayerCountForLevel(level),
            CampaignProgress.PlayerCountForLevel(level));
    }

    [Fact]
    public void PlayerCountForLevel_InRange_AndVariesAcrossLadder()
    {
        var counts = new HashSet<int>();
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            int n = CampaignProgress.PlayerCountForLevel(level);
            Assert.InRange(n, CampaignProgress.MinPlayers, 6);
            counts.Add(n);
        }
        // Every count 3..6 should occur somewhere on the ladder.
        Assert.Equal(new HashSet<int> { 3, 4, 5, 6 }, counts);
    }

    [Fact]
    public void PlayerCountForLevel_BiasesTowardMorePlayers()
    {
        // Counts should descend in frequency across the ladder: 6 the plurality,
        // then 5, 4, 3 — and 2 never.
        var freq = new int[7];
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            freq[CampaignProgress.PlayerCountForLevel(level)]++;
        }
        Assert.True(freq[6] > freq[5], $"6 ({freq[6]}) should beat 5 ({freq[5]})");
        Assert.True(freq[5] > freq[4], $"5 ({freq[5]}) should beat 4 ({freq[4]})");
        Assert.True(freq[4] > freq[3], $"4 ({freq[4]}) should beat 3 ({freq[3]})");
        Assert.Equal(0, freq[2]);
    }

    [Fact]
    public void PlayerCountForLevel_NeverFieldsTwoPlayers()
    {
        // A 2-player start splits the board at parity, so the >50%
        // claim-victory tier is reachable almost immediately (#205). The
        // weighted draw can still land on 2; those levels are re-apportioned.
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            Assert.True(
                CampaignProgress.PlayerCountForLevel(level) >= CampaignProgress.MinPlayers,
                $"level {CampaignProgress.LabelFor(level)} fields " +
                $"{CampaignProgress.PlayerCountForLevel(level)} players");
        }
    }

    // The levels whose weighted count draw lands on 2 — the ones re-apportioned
    // across the four legal roster sizes.
    private static readonly int[] ReapportionedLevels =
        { 3, 9, 15, 24, 47, 52, 74, 77, 78, 95, 111, 122, 184, 207, 250 };

    [Fact]
    public void PlayerCountForLevel_SpreadsReapportionedLevelsAcrossSizes()
    {
        var freq = new Dictionary<int, int> { [3] = 0, [4] = 0, [5] = 0, [6] = 0 };
        foreach (int level in ReapportionedLevels)
        {
            freq[CampaignProgress.PlayerCountForLevel(level)]++;
        }
        // Dealt in turn, so the four sizes are within one of each other
        // (15 levels → 4/4/4/3), never piled onto one size.
        Assert.True(freq.Values.Max() - freq.Values.Min() <= 1,
            "re-apportioned sizes: " +
            string.Join(", ", freq.Select(kv => $"{kv.Key}p={kv.Value}")));
    }

    [Theory]
    // The re-apportioned levels, dealt 3/4/5/6 in ladder order.
    [InlineData(3, new[] { 0, 1, 4 }, 4)]
    [InlineData(9, new[] { 1, 3, 4, 5 }, 3)]
    [InlineData(15, new[] { 0, 1, 2, 3, 4 }, 1)]
    [InlineData(24, new[] { 0, 1, 2, 3, 4, 5 }, 4)]
    [InlineData(47, new[] { 0, 1, 5 }, 0)]
    [InlineData(250, new[] { 0, 1, 2, 4, 5 }, 1)]
    public void ActiveColorSlots_ReapportionedLevels(
        int level, int[] expectedSlots, int expectedHuman)
    {
        Assert.Equal(expectedSlots, CampaignProgress.ActiveColorSlotsForLevel(level));
        Assert.Equal(expectedHuman, CampaignProgress.HumanColorSlotForLevel(level));
    }

    [Theory]
    // Goldens captured before the re-apportionment: levels whose draw never
    // hit 2 keep their exact roster, so their baked winnable seeds stay valid.
    [InlineData(1, new[] { 0, 1, 2, 3, 5 }, 1)]
    [InlineData(6, new[] { 0, 4, 5 }, 0)]
    [InlineData(13, new[] { 1, 2, 4, 5 }, 2)]
    [InlineData(100, new[] { 1, 2, 3, 4 }, 1)]
    [InlineData(199, new[] { 2, 3, 4, 5 }, 5)]
    public void ActiveColorSlots_UnchangedForLevelsThatNeverDrewTwo(
        int level, int[] expectedSlots, int expectedHuman)
    {
        Assert.Equal(expectedSlots, CampaignProgress.ActiveColorSlotsForLevel(level));
        Assert.Equal(expectedHuman, CampaignProgress.HumanColorSlotForLevel(level));
    }

    [Fact]
    public void ActiveColorSlots_AreDistinctSortedInRange_SizedToCount()
    {
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            int[] slots = CampaignProgress.ActiveColorSlotsForLevel(level);
            Assert.Equal(CampaignProgress.PlayerCountForLevel(level), slots.Length);
            Assert.Equal(slots.Length, slots.Distinct().Count());
            Assert.True(slots.SequenceEqual(slots.OrderBy(s => s)), "slots must be sorted");
            Assert.All(slots, s => Assert.InRange(s, 0, 5));
        }
    }

    [Fact]
    public void ActiveColorSlots_AreDeterministic_AndNotAlwaysTheSameSubset()
    {
        Assert.True(CampaignProgress.ActiveColorSlotsForLevel(42)
            .SequenceEqual(CampaignProgress.ActiveColorSlotsForLevel(42)));

        // Every color slot is active on some level — not a fixed "first N" subset.
        var everActive = new HashSet<int>();
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            everActive.UnionWith(CampaignProgress.ActiveColorSlotsForLevel(level));
        }
        Assert.Equal(new HashSet<int> { 0, 1, 2, 3, 4, 5 }, everActive);
    }

    [Fact]
    public void HumanColorSlot_IsDeterministic_AndAlwaysActive()
    {
        for (int level = 0; level < CampaignProgress.LevelCount; level++)
        {
            int human = CampaignProgress.HumanColorSlotForLevel(level);
            Assert.Equal(human, CampaignProgress.HumanColorSlotForLevel(level));
            Assert.Contains(human, CampaignProgress.ActiveColorSlotsForLevel(level));
        }
    }

    // ── Characterization pins: the ladder's derived identity is frozen ──
    // The baked winnable-seed table (CampaignSeeds) proves each level on
    // exactly this mode / roster / terrain. Any refactor of the derivation
    // cores must leave every value here byte-identical.

    [Theory]
    [InlineData(0, GameMode.Freeform, 10, 10, 0, 0, 0, "0,1,2,3,4,5", 0)]
    [InlineData(17, GameMode.Freeform, 5, 10, 5, 90, 50, "0,1,2,3,4,5", 1)]
    [InlineData(63, GameMode.Freeform, 5, 10, 5, 0, 0, "0,1,2,3,4,5", 1)]
    [InlineData(64, GameMode.Freeform, 5, 0, 5, 90, 50, "0,1,2,3,5", 0)]
    [InlineData(71, GameMode.RisingTides, 0, 0, 0, 75, 0, "0,1,3,4", 4)]
    [InlineData(77, GameMode.VikingRaiders, 0, 0, 5, 95, 0, "0,1,2,3,4,5", 3)]
    [InlineData(78, GameMode.FogOfWar, 10, 10, 0, 100, 75, "1,4,5", 1)]
    [InlineData(130, GameMode.Freeform, 10, 0, 5, 90, 50, "0,1,2,3,4,5", 2)]
    [InlineData(200, GameMode.FogOfWar, 0, 10, 5, 100, 75, "0,3,5", 5)]
    [InlineData(255, GameMode.Freeform, 10, 0, 0, 100, 75, "0,1,2,3,4,5", 5)]
    public void DerivedLevelIdentity_IsFrozen(
        int level, GameMode mode, int trees, int mountains, int gold, int clumping,
        int neutral, string activeSlots, int humanSlot)
    {
        MapGenOptions opts = CampaignProgress.MapGenOptionsForLevel(level);

        Assert.Equal(mode, CampaignProgress.ModeForLevel(level));
        Assert.Equal(trees, opts.TreeDensity);
        Assert.Equal(mountains, opts.MountainDensity);
        Assert.Equal(gold, opts.GoldDensity);
        Assert.Equal(clumping, opts.ClumpingFactor);
        Assert.Equal(neutral, opts.NeutralDensity);
        Assert.Equal(activeSlots, string.Join(",", CampaignProgress.ActiveColorSlotsForLevel(level)));
        Assert.Equal(humanSlot, CampaignProgress.HumanColorSlotForLevel(level));
    }
}
