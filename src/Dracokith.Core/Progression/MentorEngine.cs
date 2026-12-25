using Dracokith.Core.Data;
using Dracokith.Core.Models;

namespace Dracokith.Core.Progression;

/// <summary>
/// Represents a newly completed tracked party feat and its unlocked open-codex mentor skill.
/// </summary>
public sealed record MentorFeatUnlock(
    string MentorId,
    string FeatId,
    string UnlockedSkillId,
    string Metric,
    int CurrentValue,
    int Threshold);

/// <summary>
/// Result of updating a canonical tracked party feat metric.
/// </summary>
public sealed record MentorFeatProgressResult(
    string Metric,
    int PreviousValue,
    int CurrentValue,
    IReadOnlyList<MentorFeatUnlock> NewlyUnlockedFeats);

/// <summary>
/// Transparent multi-level stat growth projection under a candidate or active mentor (§2.1, §7.2).
/// </summary>
public sealed record GrowthPreviewResult(
    string HeroId,
    string? MentorId,
    int CurrentLevel,
    int ProjectedLevel,
    int ProjectedLevelGain,
    StatBlock CurrentBaseStats,
    StatBlock ProjectedBaseStats,
    StatBlock TotalStatGain,
    StatBlock PerLevelGrowthWithMentor,
    StatBlock MentorDeltaPerLevel,
    StatBlock ProjectedMentorContribution);

/// <summary>
/// Result of freely assigning or unassigning a hero's active mentor at Camp.
/// </summary>
public sealed record MentorAssignResult(
    bool Success,
    string HeroId,
    string? PreviousMentorId,
    string? NewMentorId,
    string? Error = null);

/// <summary>
/// Result of a single hero level-up recording a <see cref="MentorLevelSegment"/> delta.
/// </summary>
public sealed record LevelUpResult(
    bool LeveledUp,
    string HeroId,
    int OldLevel,
    int NewLevel,
    string? MentorId,
    StatBlock StatGains,
    StatBlock NewBaseStats);

/// <summary>
/// Result of awarding EXP to an individual hero.
/// </summary>
public sealed record ExpAwardResult(
    string HeroId,
    int ExpAwarded,
    int OldLevel,
    int NewLevel,
    int RemainingExp,
    IReadOnlyList<LevelUpResult> LevelUps);

/// <summary>
/// Result of awarding universal 6-way EXP plus optional Efficiency Bonus to <see cref="GameState.PartyXpBank"/>.
/// </summary>
public sealed record PartyExpAwardResult(
    int BaseExpPerHero,
    int PartyXpBankAdded,
    int NewPartyXpBankBalance,
    IReadOnlyList<ExpAwardResult> HeroResults);

/// <summary>
/// Result of spending banked Party XP on a single hero.
/// </summary>
public sealed record SpendPartyXpBankResult(
    bool Success,
    string HeroId,
    int AmountSpent,
    int RemainingBank,
    int LevelsGained,
    int NewLevel,
    IReadOnlyList<LevelUpResult> LevelUps,
    string? Error = null);

/// <summary>
/// Result of Mentor Growth Recalibration (Respec) at <c>plot_respec_shrine</c> (§2.1, §7.2).
/// </summary>
public sealed record RespecResult(
    bool Success,
    string HeroId,
    string? TargetMentorId,
    int GoldCostPaid,
    StatBlock StatsBefore,
    StatBlock StatsAfter,
    StatBlock NewCumulativeMentorDelta,
    string? Error = null);

/// <summary>
/// Manages the 3 Task-Based Mentors (<c>mentor_vess</c>, <c>mentor_osric</c>, <c>mentor_halda</c>),
/// all 9 canonical party feat metrics, transparent 10-level growth previews, level-up segment
/// tracking, 150 Zenny Growth Recalibration (Respec), and Party XP Bank distribution (§2.1, §7.2, §9.3).
/// </summary>
public static class MentorEngine
{
    public const int MaxHeroLevel = 99;
    public const string RespecShrinePlotId = "plot_respec_shrine";

    /// <summary>
    /// Exact level-up EXP threshold formula: <c>100 * L + 25 * L * L</c> (§9.3).
    /// Returns <c>0</c> at max level (99).
    /// </summary>
    public static int GetExpToNextLevel(int currentLevel)
    {
        if (currentLevel >= MaxHeroLevel)
        {
            return 0;
        }

        int clampedLevel = Math.Max(1, currentLevel);
        return 100 * clampedLevel + 25 * clampedLevel * clampedLevel;
    }

    /// <summary>
    /// Unlocks a mentor so heroes can freely apprentice under them at Camp.
    /// </summary>
    public static bool UnlockMentor(GameState game, BalanceDatabase db, string mentorId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(mentorId) || !db.Mentors.ContainsKey(mentorId))
        {
            return false;
        }

        return game.Mentors.UnlockedMentorIds.Add(mentorId);
    }

    /// <summary>
    /// Returns whether the specified mentor is currently unlocked.
    /// </summary>
    public static bool IsMentorUnlocked(GameState game, string mentorId)
    {
        ArgumentNullException.ThrowIfNull(game);
        return !string.IsNullOrWhiteSpace(mentorId) && game.Mentors.UnlockedMentorIds.Contains(mentorId);
    }

    /// <summary>
    /// Returns whether a specific hero currently holds the given passive Mentor Creed.
    /// </summary>
    public static bool HeroHasCreed(GameState game, BalanceDatabase db, string heroId, string creedId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        HeroRuntimeState? hero = game.Party.GetHero(heroId);
        if (hero is null || string.IsNullOrWhiteSpace(hero.ActiveMentorId))
        {
            return false;
        }

        return db.Mentors.TryGetValue(hero.ActiveMentorId, out MentorDefinition? mentor) &&
               string.Equals(mentor.CreedId, creedId, StringComparison.Ordinal);
    }

    /// <summary>
    /// Returns whether any hero in the party currently holds the given passive Mentor Creed.
    /// </summary>
    public static bool PartyHasCreed(GameState game, BalanceDatabase db, string creedId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        for (int i = 0; i < game.Party.Heroes.Count; i++)
        {
            string? activeMentorId = game.Party.Heroes[i].ActiveMentorId;
            if (!string.IsNullOrWhiteSpace(activeMentorId) &&
                db.Mentors.TryGetValue(activeMentorId, out MentorDefinition? mentor) &&
                string.Equals(mentor.CreedId, creedId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Records progress on any of the 9 canonical tracked party feat metrics and immediately
    /// unlocks any newly qualified mentor skills into the open Party Skill Codex.
    /// For <see cref="CanonicalFeatMetrics.MaxSingleComboDamage"/>, applies high-water mark semantics.
    /// </summary>
    public static MentorFeatProgressResult RecordFeatProgress(
        GameState game,
        BalanceDatabase db,
        string metric,
        int delta)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(metric))
        {
            throw new ArgumentException("Feat metric key cannot be null or whitespace.", nameof(metric));
        }

        game.Mentors.EnsureCanonicalMetrics();
        int previous = game.Mentors.GetMetric(metric);
        int current;

        if (string.Equals(metric, CanonicalFeatMetrics.MaxSingleComboDamage, StringComparison.Ordinal))
        {
            current = delta > 0 ? game.Mentors.SetMaxMetric(metric, delta) : previous;
        }
        else
        {
            current = delta != 0 ? game.Mentors.IncrementMetric(metric, delta) : previous;
            if (current < 0)
            {
                current = 0;
                game.Mentors.FeatCounters[metric] = 0;
            }
        }

        IReadOnlyList<MentorFeatUnlock> unlocks = EvaluateAllFeats(game, db);
        return new MentorFeatProgressResult(metric, previous, current, unlocks);
    }

    /// <summary>
    /// Monotonically sets a canonical feat metric to at least <paramref name="value"/> (ideal for
    /// derived set counts such as unique scanned enemies, caught species, Tier-2 plots, or meals)
    /// and immediately unlocks any newly qualified mentor skills.
    /// </summary>
    public static MentorFeatProgressResult SetFeatMetricValue(
        GameState game,
        BalanceDatabase db,
        string metric,
        int value)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(metric))
        {
            throw new ArgumentException("Feat metric key cannot be null or whitespace.", nameof(metric));
        }

        game.Mentors.EnsureCanonicalMetrics();
        int previous = game.Mentors.GetMetric(metric);
        int current = game.Mentors.SetMaxMetric(metric, Math.Max(0, value));
        IReadOnlyList<MentorFeatUnlock> unlocks = EvaluateAllFeats(game, db);
        return new MentorFeatProgressResult(metric, previous, current, unlocks);
    }

    /// <summary>
    /// Records a distinct Directional Fusion skill ID for <see cref="CanonicalFeatMetrics.UniqueFusionsTriggered"/>.
    /// </summary>
    public static MentorFeatProgressResult RecordUniqueFusion(
        GameState game,
        BalanceDatabase db,
        string fusionSkillId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (!string.IsNullOrWhiteSpace(fusionSkillId))
        {
            game.Mentors.UniqueFusionsTriggered.Add(fusionSkillId);
        }

        return SetFeatMetricValue(
            game,
            db,
            CanonicalFeatMetrics.UniqueFusionsTriggered,
            game.Mentors.UniqueFusionsTriggered.Count);
    }

    /// <summary>
    /// Records peak damage from a single combo chain for <see cref="CanonicalFeatMetrics.MaxSingleComboDamage"/>.
    /// </summary>
    public static MentorFeatProgressResult RecordComboDamage(
        GameState game,
        BalanceDatabase db,
        int singleComboDamage)
    {
        return RecordFeatProgress(game, db, CanonicalFeatMetrics.MaxSingleComboDamage, singleComboDamage);
    }

    /// <summary>
    /// Evaluates every mentor feat across all 3 mentors against current tracked metrics and unlocks
    /// any newly met skills immediately into the open Party Skill Codex.
    /// </summary>
    public static IReadOnlyList<MentorFeatUnlock> EvaluateAllFeats(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        game.Mentors.EnsureCanonicalMetrics();
        var newlyUnlocked = new List<MentorFeatUnlock>();

        foreach (MentorDefinition mentor in db.Mentors.Values.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            for (int i = 0; i < mentor.Feats.Count; i++)
            {
                MentorFeatDefinition feat = mentor.Feats[i];
                if (game.Mentors.CompletedFeatIds.Contains(feat.FeatId))
                {
                    continue;
                }

                int currentValue = game.Mentors.GetMetric(feat.Metric);
                if (currentValue >= feat.Threshold)
                {
                    game.Mentors.CompletedFeatIds.Add(feat.FeatId);
                    game.Mentors.UnlockedMentorSkillIds.Add(feat.UnlockSkillId);
                    game.Party.LearnedCodexSkillIds.Add(feat.UnlockSkillId);

                    newlyUnlocked.Add(new MentorFeatUnlock(
                        mentor.Id,
                        feat.FeatId,
                        feat.UnlockSkillId,
                        feat.Metric,
                        currentValue,
                        feat.Threshold));
                }
            }
        }

        return newlyUnlocked;
    }

    /// <summary>
    /// Computes cumulative mentor growth deltas from a hero's recorded <see cref="HeroRuntimeState.MentorHistory"/>.
    /// </summary>
    public static StatBlock ComputeAccumulatedMentorDelta(HeroRuntimeState hero, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(db);

        StatBlock total = StatBlock.Zero;
        for (int i = 0; i < hero.MentorHistory.Count; i++)
        {
            MentorLevelSegment segment = hero.MentorHistory[i];
            if (segment.Levels <= 0 || string.IsNullOrWhiteSpace(segment.MentorId))
            {
                continue;
            }

            if (db.Mentors.TryGetValue(segment.MentorId, out MentorDefinition? mentor))
            {
                total += mentor.GrowthDeltas.Scale(segment.Levels);
            }
        }

        return total;
    }

    /// <summary>
    /// Computes exact protected base stats at a hero's current level (§2.1):
    /// <c>Math.Max(StatFloor, BaseLv1 + (L - 1) * BaseGrowth + AccumulatedMentorDelta)</c>.
    /// </summary>
    public static StatBlock ComputeHeroBaseStats(HeroRuntimeState hero, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(db);

        if (!db.Heroes.TryGetValue(hero.HeroId, out HeroDefinition? heroDef))
        {
            throw new KeyNotFoundException($"Hero '{hero.HeroId}' was not found in BalanceDatabase.");
        }

        StatBlock accumulatedDelta = ComputeAccumulatedMentorDelta(hero, db);
        return ComputeHeroBaseStats(heroDef, hero.Level, accumulatedDelta);
    }

    /// <summary>
    /// Computes exact protected base stats from a <see cref="HeroDefinition"/>, level, and accumulated mentor delta (§2.1).
    /// </summary>
    public static StatBlock ComputeHeroBaseStats(
        HeroDefinition heroDef,
        int level,
        StatBlock accumulatedMentorDelta)
    {
        ArgumentNullException.ThrowIfNull(heroDef);
        ArgumentNullException.ThrowIfNull(accumulatedMentorDelta);

        int clampedLevel = Math.Clamp(level, 1, MaxHeroLevel);
        StatBlock raw = heroDef.BaseStatsLv1
            + heroDef.GrowthPerLevel.Scale(clampedLevel - 1)
            + accumulatedMentorDelta;
        return raw.WithHeroFloors();
    }

    /// <summary>
    /// Computes a hero's current Effective MaxHP including equipped gear HP bonuses, active meal
    /// multipliers, KO Exhaustion stacks, and <c>status_drained</c> penalty (§2.1).
    /// </summary>
    public static int ComputeEffectiveMaxHp(GameState game, BalanceDatabase db, HeroRuntimeState hero)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(hero);

        StatBlock baseStats = ComputeHeroBaseStats(hero, db);
        int equipHpBonus = 0;

        string? weaponId = game.Party.GetWeaponId(hero.HeroId);
        if (!string.IsNullOrWhiteSpace(weaponId) && db.Equipment.TryGetValue(weaponId, out EquipmentDefinition? weapon))
        {
            equipHpBonus += weapon.StatBonuses.Hp;
        }

        string? armorId = game.Party.GetArmorId(hero.HeroId);
        if (!string.IsNullOrWhiteSpace(armorId) && db.Equipment.TryGetValue(armorId, out EquipmentDefinition? armor))
        {
            equipHpBonus += armor.StatBonuses.Hp;
        }

        string? accessoryId = game.Party.GetAccessoryId(hero.HeroId);
        if (!string.IsNullOrWhiteSpace(accessoryId) && db.Equipment.TryGetValue(accessoryId, out EquipmentDefinition? accessory))
        {
            equipHpBonus += accessory.StatBonuses.Hp;
        }

        MealBuffSpec mealBuffs = MealBuffSpec.Neutral;
        if (!string.IsNullOrWhiteSpace(game.Party.ActiveMealId) &&
            db.Meals.TryGetValue(game.Party.ActiveMealId, out MealDefinition? activeMeal))
        {
            mealBuffs = activeMeal.Buffs;
        }

        int exhaustion = Math.Clamp(hero.ExhaustionStacks, 0, 3);
        double exhaustionMult = 1.0 - 0.10 * exhaustion;
        double drainedMult = hero.HasDrained ? 0.85 : 1.00;

        return Math.Max(
            1,
            (int)Math.Floor((baseStats.Hp + equipHpBonus) * mealBuffs.MaxHpMult * mealBuffs.AllStatsMult * exhaustionMult * drainedMult));
    }

    /// <summary>
    /// Computes a hero's current Effective MaxAP including equipped gear AP bonuses and active meal
    /// <c>all_stats_mult</c> (matching <c>HeroStatCalculator.ComputeEffectiveMaxAp</c>) (§2.1, §9.2).
    /// </summary>
    public static int ComputeEffectiveMaxAp(GameState game, BalanceDatabase db, HeroRuntimeState hero)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(hero);

        StatBlock baseStats = ComputeHeroBaseStats(hero, db);
        int equipApBonus = 0;

        string? weaponId = game.Party.GetWeaponId(hero.HeroId);
        if (!string.IsNullOrWhiteSpace(weaponId) && db.Equipment.TryGetValue(weaponId, out EquipmentDefinition? weapon))
        {
            equipApBonus += weapon.StatBonuses.Ap;
        }

        string? armorId = game.Party.GetArmorId(hero.HeroId);
        if (!string.IsNullOrWhiteSpace(armorId) && db.Equipment.TryGetValue(armorId, out EquipmentDefinition? armor))
        {
            equipApBonus += armor.StatBonuses.Ap;
        }

        string? accessoryId = game.Party.GetAccessoryId(hero.HeroId);
        if (!string.IsNullOrWhiteSpace(accessoryId) && db.Equipment.TryGetValue(accessoryId, out EquipmentDefinition? accessory))
        {
            equipApBonus += accessory.StatBonuses.Ap;
        }

        MealBuffSpec mealBuffs = MealBuffSpec.Neutral;
        if (!string.IsNullOrWhiteSpace(game.Party.ActiveMealId) &&
            db.Meals.TryGetValue(game.Party.ActiveMealId, out MealDefinition? activeMeal))
        {
            mealBuffs = activeMeal.Buffs;
        }

        return Math.Max(1, (int)Math.Floor((baseStats.Ap + equipApBonus) * mealBuffs.AllStatsMult));
    }

    /// <summary>
    /// Projects transparent numeric stat growth over the next <paramref name="levels"/> levels
    /// (clamped to Level 99) for a hero under <paramref name="mentor"/> (§2.1, §7.2).
    /// </summary>
    public static GrowthPreviewResult ProjectGrowthPreview(
        HeroRuntimeState hero,
        MentorDefinition? mentor,
        BalanceDatabase db,
        int levels = 10)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(db);

        if (!db.Heroes.TryGetValue(hero.HeroId, out HeroDefinition? heroDef))
        {
            throw new KeyNotFoundException($"Hero '{hero.HeroId}' was not found in BalanceDatabase.");
        }

        return ProjectGrowthPreview(hero, heroDef, mentor, ComputeAccumulatedMentorDelta(hero, db), levels);
    }

    /// <summary>
    /// Projects transparent numeric stat growth over the next <paramref name="levels"/> levels
    /// for <paramref name="heroId"/> under either an explicit candidate <paramref name="candidateMentorId"/>
    /// or their currently assigned mentor.
    /// </summary>
    public static GrowthPreviewResult ProjectGrowthPreview(
        GameState game,
        BalanceDatabase db,
        string heroId,
        string? candidateMentorId = null,
        int levels = 10)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        HeroRuntimeState hero = game.Party.GetHero(heroId)
            ?? throw new KeyNotFoundException($"Hero '{heroId}' was not found in PartyState.");

        string? effectiveMentorId = candidateMentorId ?? hero.ActiveMentorId;
        MentorDefinition? mentor = null;
        if (!string.IsNullOrWhiteSpace(effectiveMentorId) &&
            !db.Mentors.TryGetValue(effectiveMentorId, out mentor))
        {
            throw new KeyNotFoundException($"Mentor '{effectiveMentorId}' was not found in BalanceDatabase.");
        }

        return ProjectGrowthPreview(hero, mentor, db, levels);
    }

    /// <summary>
    /// Projects transparent numeric stat growth directly from a <see cref="HeroRuntimeState"/>,
    /// <see cref="HeroDefinition"/>, and optional <see cref="MentorDefinition"/> (§2.1).
    /// </summary>
    public static GrowthPreviewResult ProjectGrowthPreview(
        HeroRuntimeState hero,
        HeroDefinition heroDef,
        MentorDefinition? mentor,
        StatBlock? accumulatedMentorDelta = null,
        int levels = 10)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(heroDef);

        int currentLevel = Math.Clamp(hero.Level, 1, MaxHeroLevel);
        int requestedLevels = Math.Max(0, levels);
        int projectedGain = Math.Min(requestedLevels, MaxHeroLevel - currentLevel);
        int projectedLevel = currentLevel + projectedGain;

        StatBlock currentDelta = accumulatedMentorDelta ?? StatBlock.Zero;
        StatBlock currentBaseStats = ComputeHeroBaseStats(heroDef, currentLevel, currentDelta);

        StatBlock mentorDelta = mentor?.GrowthDeltas ?? StatBlock.Zero;
        StatBlock perLevelGrowth = heroDef.GrowthPerLevel + mentorDelta;
        StatBlock projectedStats = (currentBaseStats + perLevelGrowth.Scale(projectedGain)).WithHeroFloors();
        StatBlock totalGain = projectedStats - currentBaseStats;
        StatBlock projectedMentorContribution = mentorDelta.Scale(projectedGain);

        return new GrowthPreviewResult(
            hero.HeroId,
            mentor?.Id,
            currentLevel,
            projectedLevel,
            projectedGain,
            currentBaseStats,
            projectedStats,
            totalGain,
            perLevelGrowth,
            mentorDelta,
            projectedMentorContribution);
    }

    /// <summary>
    /// Freely assigns or unassigns a hero's active mentor at Camp (0 Zenny cost).
    /// </summary>
    public static MentorAssignResult AssignMentor(
        GameState game,
        BalanceDatabase db,
        string heroId,
        string? mentorId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        HeroRuntimeState? hero = game.Party.GetHero(heroId);
        if (hero is null)
        {
            return new MentorAssignResult(false, heroId, null, mentorId, $"Hero '{heroId}' not found in party.");
        }

        string? previousMentorId = hero.ActiveMentorId;

        if (string.IsNullOrWhiteSpace(mentorId))
        {
            hero.ActiveMentorId = null;
            return new MentorAssignResult(true, heroId, previousMentorId, null);
        }

        if (!db.Mentors.ContainsKey(mentorId))
        {
            return new MentorAssignResult(false, heroId, previousMentorId, mentorId, $"Mentor '{mentorId}' does not exist.");
        }

        if (!game.Mentors.UnlockedMentorIds.Contains(mentorId))
        {
            return new MentorAssignResult(false, heroId, previousMentorId, mentorId, $"Mentor '{mentorId}' is not yet unlocked.");
        }

        hero.ActiveMentorId = mentorId;
        return new MentorAssignResult(true, heroId, previousMentorId, mentorId);
    }

    /// <summary>
    /// Applies a single level-up to <paramref name="hero"/>, appending/extending their
    /// <see cref="MentorLevelSegment"/> history, updating cumulative mentor deltas, and increasing
    /// current HP/AP proportionally when alive.
    /// </summary>
    public static LevelUpResult ApplyLevelUp(
        HeroRuntimeState hero,
        BalanceDatabase db,
        GameState game)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);

        int oldLevel = Math.Clamp(hero.Level, 1, MaxHeroLevel);
        StatBlock statsBefore = ComputeHeroBaseStats(hero, db);

        if (oldLevel >= MaxHeroLevel)
        {
            return new LevelUpResult(false, hero.HeroId, oldLevel, oldLevel, hero.ActiveMentorId, StatBlock.Zero, statsBefore);
        }

        int effectiveMaxHpBefore = ComputeEffectiveMaxHp(game, db, hero);
        int effectiveMaxApBefore = ComputeEffectiveMaxAp(game, db, hero);
        hero.Level = oldLevel + 1;

        AppendMentorLevelSegment(hero, hero.ActiveMentorId, 1);

        StatBlock accumulatedDelta = ComputeAccumulatedMentorDelta(hero, db);
        game.Mentors.CumulativeMentorGrowthDeltas[hero.HeroId] = accumulatedDelta;

        StatBlock statsAfter = ComputeHeroBaseStats(hero, db);
        StatBlock statGains = statsAfter - statsBefore;
        int effectiveMaxHpAfter = ComputeEffectiveMaxHp(game, db, hero);
        int effectiveMaxApAfter = ComputeEffectiveMaxAp(game, db, hero);

        if (hero.CurrentHp > 0)
        {
            int hpIncrease = Math.Max(0, effectiveMaxHpAfter - effectiveMaxHpBefore);
            hero.CurrentHp = Math.Clamp(hero.CurrentHp + hpIncrease, 1, effectiveMaxHpAfter);
        }

        int apIncrease = Math.Max(0, effectiveMaxApAfter - effectiveMaxApBefore);
        hero.CurrentAp = Math.Clamp(hero.CurrentAp + apIncrease, 0, effectiveMaxApAfter);

        return new LevelUpResult(
            true,
            hero.HeroId,
            oldLevel,
            hero.Level,
            hero.ActiveMentorId,
            statGains,
            statsAfter);
    }

    /// <summary>
    /// Awards EXP to a single hero and processes all resulting level-ups deterministically.
    /// </summary>
    public static ExpAwardResult AwardExpToHero(
        GameState game,
        BalanceDatabase db,
        string heroId,
        int expAmount)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        HeroRuntimeState hero = game.Party.GetHero(heroId)
            ?? throw new KeyNotFoundException($"Hero '{heroId}' was not found in PartyState.");

        int oldLevel = hero.Level;
        int granted = Math.Max(0, expAmount);
        var levelUps = new List<LevelUpResult>();

        if (hero.Level >= MaxHeroLevel)
        {
            hero.Exp = 0;
            return new ExpAwardResult(hero.HeroId, 0, oldLevel, hero.Level, 0, levelUps);
        }

        hero.Exp += granted;

        while (hero.Level < MaxHeroLevel)
        {
            int needed = GetExpToNextLevel(hero.Level);
            if (needed <= 0 || hero.Exp < needed)
            {
                break;
            }

            hero.Exp -= needed;
            LevelUpResult lvl = ApplyLevelUp(hero, db, game);
            if (!lvl.LeveledUp)
            {
                break;
            }

            levelUps.Add(lvl);
        }

        if (hero.Level >= MaxHeroLevel)
        {
            hero.Exp = 0;
        }

        return new ExpAwardResult(hero.HeroId, granted, oldLevel, hero.Level, hero.Exp, levelUps);
    }

    /// <summary>
    /// Awards universal 6-way EXP (100% of <paramref name="baseExpPerHero"/> to all 6 heroes)
    /// and optionally credits the 25% Efficiency Bonus to <see cref="GameState.PartyXpBank"/> (§9.3).
    /// </summary>
    public static PartyExpAwardResult AwardPartyExp(
        GameState game,
        BalanceDatabase db,
        int baseExpPerHero,
        bool earnedEfficiencyBonus = false)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int sanitizedExp = Math.Max(0, baseExpPerHero);
        var heroResults = new List<ExpAwardResult>(game.Party.Heroes.Count);

        for (int i = 0; i < game.Party.Heroes.Count; i++)
        {
            heroResults.Add(AwardExpToHero(game, db, game.Party.Heroes[i].HeroId, sanitizedExp));
        }

        int bankAdded = earnedEfficiencyBonus && sanitizedExp > 0
            ? (int)Math.Ceiling(sanitizedExp * 0.25)
            : 0;

        game.PartyXpBank += bankAdded;

        return new PartyExpAwardResult(
            sanitizedExp,
            bankAdded,
            game.PartyXpBank,
            heroResults);
    }

    /// <summary>
    /// Spends banked Party Efficiency XP on a chosen hero and applies any triggered level-ups.
    /// </summary>
    public static SpendPartyXpBankResult SpendPartyXpBank(
        GameState game,
        BalanceDatabase db,
        string heroId,
        int amount)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (amount <= 0)
        {
            return new SpendPartyXpBankResult(false, heroId, 0, game.PartyXpBank, 0, 0, [], "Amount to spend must be positive.");
        }

        HeroRuntimeState? hero = game.Party.GetHero(heroId);
        if (hero is null)
        {
            return new SpendPartyXpBankResult(false, heroId, 0, game.PartyXpBank, 0, 0, [], $"Hero '{heroId}' not found in party.");
        }

        if (hero.Level >= MaxHeroLevel)
        {
            return new SpendPartyXpBankResult(false, heroId, 0, game.PartyXpBank, 0, hero.Level, [], $"Hero '{heroId}' is already at max level ({MaxHeroLevel}).");
        }

        if (game.PartyXpBank < amount)
        {
            return new SpendPartyXpBankResult(
                false,
                heroId,
                0,
                game.PartyXpBank,
                0,
                hero.Level,
                [],
                $"Insufficient Party XP Bank (requested {amount}, available {game.PartyXpBank}).");
        }

        game.PartyXpBank -= amount;
        ExpAwardResult award = AwardExpToHero(game, db, heroId, amount);

        return new SpendPartyXpBankResult(
            true,
            heroId,
            amount,
            game.PartyXpBank,
            award.LevelUps.Count,
            award.NewLevel,
            award.LevelUps);
    }

    /// <summary>
    /// Computes the Zenny cost for Mentor Growth Recalibration (base 150 Zenny, reduced by
    /// <c>resident_sable</c>'s specialty discount when Sable is assigned to <c>plot_respec_shrine</c>).
    /// </summary>
    public static int GetRespecCost(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int baseCost = Math.Max(0, db.RespecGoldCost);
        if (db.HavenPlots.TryGetValue(RespecShrinePlotId, out HavenPlotDefinition? shrinePlot) &&
            !string.IsNullOrWhiteSpace(shrinePlot.SpecialtyResidentId) &&
            game.Haven.ResidentAssignments.TryGetValue(shrinePlot.SpecialtyResidentId, out string? assignedPlotId) &&
            string.Equals(assignedPlotId, RespecShrinePlotId, StringComparison.Ordinal) &&
            db.HavenResidents.TryGetValue(shrinePlot.SpecialtyResidentId, out HavenResidentDefinition? resident) &&
            resident.DiscountPct > 0.0)
        {
            return Math.Max(0, (int)Math.Floor(baseCost * (1.0 - Math.Clamp(resident.DiscountPct, 0.0, 1.0))));
        }

        return baseCost;
    }

    /// <summary>
    /// Performs Mentor Growth Recalibration (Respec) at <c>plot_respec_shrine</c> Tier 2:
    /// strips all historical mentor deltas across <c>Level - 1</c> level-ups and cleanly replays them
    /// under <paramref name="targetMentorId"/> (or unapprenticed if null) with protected stat floors (§2.1).
    /// </summary>
    public static RespecResult RespecHeroGrowth(
        GameState game,
        BalanceDatabase db,
        string heroId,
        string? targetMentorId,
        bool requireShrineTier2 = true)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        HeroRuntimeState? hero = game.Party.GetHero(heroId);
        if (hero is null)
        {
            return new RespecResult(false, heroId, targetMentorId, 0, StatBlock.Zero, StatBlock.Zero, StatBlock.Zero, $"Hero '{heroId}' not found in party.");
        }

        StatBlock statsBefore = ComputeHeroBaseStats(hero, db);

        if (requireShrineTier2 && game.Haven.GetPlotLevel(RespecShrinePlotId) < 2)
        {
            return new RespecResult(
                false,
                heroId,
                targetMentorId,
                0,
                statsBefore,
                statsBefore,
                game.Mentors.GetCumulativeDelta(heroId),
                "Mentor Growth Recalibration requires plot_respec_shrine Tier 2.");
        }

        if (!string.IsNullOrWhiteSpace(targetMentorId))
        {
            if (!db.Mentors.ContainsKey(targetMentorId))
            {
                return new RespecResult(
                    false,
                    heroId,
                    targetMentorId,
                    0,
                    statsBefore,
                    statsBefore,
                    game.Mentors.GetCumulativeDelta(heroId),
                    $"Target mentor '{targetMentorId}' does not exist.");
            }

            if (!game.Mentors.UnlockedMentorIds.Contains(targetMentorId))
            {
                return new RespecResult(
                    false,
                    heroId,
                    targetMentorId,
                    0,
                    statsBefore,
                    statsBefore,
                    game.Mentors.GetCumulativeDelta(heroId),
                    $"Target mentor '{targetMentorId}' is not unlocked.");
            }
        }
        else
        {
            targetMentorId = null;
        }

        int cost = GetRespecCost(game, db);
        if (game.Zenny < cost)
        {
            return new RespecResult(
                false,
                heroId,
                targetMentorId,
                0,
                statsBefore,
                statsBefore,
                game.Mentors.GetCumulativeDelta(heroId),
                $"Insufficient Zenny for Growth Recalibration (requires {cost}, have {game.Zenny}).");
        }

        game.Zenny -= cost;

        int totalLevelUps = Math.Max(0, Math.Clamp(hero.Level, 1, MaxHeroLevel) - 1);
        hero.MentorHistory = totalLevelUps > 0
            ? [new MentorLevelSegment { MentorId = targetMentorId, Levels = totalLevelUps }]
            : [];
        hero.ActiveMentorId = targetMentorId;

        StatBlock newCumulativeDelta = ComputeAccumulatedMentorDelta(hero, db);
        game.Mentors.CumulativeMentorGrowthDeltas[hero.HeroId] = newCumulativeDelta;

        StatBlock statsAfter = ComputeHeroBaseStats(hero, db);
        int newEffectiveMaxHp = ComputeEffectiveMaxHp(game, db, hero);
        int newEffectiveMaxAp = ComputeEffectiveMaxAp(game, db, hero);

        if (hero.CurrentHp > 0)
        {
            hero.CurrentHp = Math.Clamp(hero.CurrentHp, 1, newEffectiveMaxHp);
        }

        hero.CurrentAp = Math.Clamp(hero.CurrentAp, 0, newEffectiveMaxAp);

        return new RespecResult(
            true,
            heroId,
            targetMentorId,
            cost,
            statsBefore,
            statsAfter,
            newCumulativeDelta);
    }

    private static void AppendMentorLevelSegment(HeroRuntimeState hero, string? mentorId, int levels)
    {
        if (levels <= 0)
        {
            return;
        }

        if (hero.MentorHistory.Count > 0)
        {
            MentorLevelSegment last = hero.MentorHistory[^1];
            if (string.Equals(last.MentorId, mentorId, StringComparison.Ordinal))
            {
                hero.MentorHistory[^1] = last with { Levels = last.Levels + levels };
                return;
            }
        }

        hero.MentorHistory.Add(new MentorLevelSegment
        {
            MentorId = mentorId,
            Levels = levels
        });
    }
}
