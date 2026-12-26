using Dracokith.Core.Data;
using Dracokith.Core.Models;

namespace Dracokith.Core.Progression;

/// <summary>
/// Result of awarding bond affinity XP to a companion (harmonious pro-harem romance or loyal bro-bond).
/// </summary>
public sealed record BondAwardResult(
    bool Success,
    string HeroId,
    int XpRequested,
    int XpApplied,
    int NewAffinityScore,
    int OldBondRank,
    int NewBondRank,
    bool RankedUp,
    IReadOnlyList<string> NewlyUnlockedMilestones,
    string? Error = null);

/// <summary>
/// Result of viewing and completing a Campfire Bond Vignette.
/// </summary>
public sealed record VignetteResult(
    bool Success,
    bool AlreadySeen,
    string VignetteId,
    string HeroId,
    string Title,
    string BondType,
    IReadOnlyList<DialogueLine> Lines,
    BondAwardResult? BondAward,
    string? Error = null);

/// <summary>
/// Result of triggering a reactive Campfire Banter conversation.
/// </summary>
public sealed record CampfireBanterResult(
    bool Success,
    bool AlreadyTriggered,
    string BanterId,
    string? Title,
    IReadOnlyList<DialogueLine> Lines,
    IReadOnlyList<BondAwardResult> BondAwards,
    string? Error = null);

/// <summary>
/// Transparent UI summary of a companion's current bond state and mechanical bonuses.
/// </summary>
public sealed record CompanionBondSummary(
    string HeroId,
    string DisplayName,
    bool IsRomanceable,
    bool IsBroBond,
    int AffinityScore,
    int BondRank,
    int? NextRankThreshold,
    double KithArtPotencyBonus,
    double AllyHybridStatBonus,
    bool VignetteSeen);

/// <summary>
/// Manages companion affinity accrual, harmonious pro-harem romance milestone tracking across all
/// 4 female companions (<c>hero_lyra</c>, <c>hero_brenna</c>, <c>hero_juno</c>, <c>hero_nyssa</c> —
/// zero jealousy lockouts!), loyal Sworn Brotherhood tracking for <c>hero_torin</c> (preserving his
/// hometown sweetheart Mina at Amberhearth), Campfire Bond Vignettes/banter, and Rank 2+ Kith/Hybrid
/// synergy bonuses (§3.3 of Cast &amp; Slice Spec).
/// </summary>
public static class BondEngine
{
    public const int MaxBondRank = 5;
    public const int FavoriteMealBondXp = 10;
    public const int DefaultCombatSynergyBondXp = 5;
    public const int BanterBondXp = 5;
    public const double Rank2KithArtPotencyBonus = 0.05;
    public const double DefaultRank2HybridStatBonus = 0.05;

    private static readonly int[] RankThresholds = [0, 0, BondState.BondRank2XpThreshold, 60, 110, 175];

    /// <summary>
    /// Computes the Bond Rank [1..5] corresponding to an affinity XP total (Rank 2 at &gt;= 25 XP).
    /// </summary>
    public static int ComputeBondRank(int affinityScore)
    {
        int score = Math.Max(0, affinityScore);
        for (int rank = MaxBondRank; rank >= 2; rank--)
        {
            if (score >= RankThresholds[rank])
            {
                return rank;
            }
        }

        return 1;
    }

    /// <summary>
    /// Returns the XP threshold required to reach the next Bond Rank, or <c>null</c> if already at max rank.
    /// </summary>
    public static int? GetNextRankThreshold(int currentRank)
    {
        int nextRank = currentRank + 1;
        return nextRank is >= 2 and <= MaxBondRank ? RankThresholds[nextRank] : null;
    }

    /// <summary>
    /// Resets per-battle combat synergy XP caps (called at battle start or battle end).
    /// </summary>
    public static void ResetBattleBondXpCaps(GameState game)
    {
        ArgumentNullException.ThrowIfNull(game);
        game.Bonds.BattleBondXpEarnedThisFight.Clear();
    }

    /// <summary>
    /// Awards combat synergy Bond XP (+5 default, capped at +15 per companion per battle) when a
    /// companion fires a Front-Row Kith Art, executes a Back-Row Reserve Vent, or merges into their
    /// <c>chassis_bond</c> Ally-Resonance Hybrid.
    /// </summary>
    public static BondAwardResult RecordCombatSynergy(
        GameState game,
        BalanceDatabase db,
        string heroId,
        int xpAmount = DefaultCombatSynergyBondXp)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (!game.Party.HasHero(heroId))
        {
            return new BondAwardResult(false, heroId, xpAmount, 0, 0, 1, 1, false, [], $"Hero '{heroId}' is not currently recruited in the party.");
        }

        if (xpAmount <= 0)
        {
            int score = game.Bonds.GetAffinityScore(heroId);
            int rank = game.Bonds.GetBondRank(heroId);
            return new BondAwardResult(false, heroId, xpAmount, 0, score, rank, rank, false, [], "Bond XP amount must be positive.");
        }

        int earnedSoFar = game.Bonds.BattleBondXpEarnedThisFight.TryGetValue(heroId, out int earned) ? earned : 0;
        int remainingCap = Math.Max(0, BondState.MaxBattleBondXpPerFight - earnedSoFar);
        int clampedXp = Math.Min(xpAmount, remainingCap);

        if (clampedXp <= 0)
        {
            int score = game.Bonds.GetAffinityScore(heroId);
            int rank = game.Bonds.GetBondRank(heroId);
            return new BondAwardResult(true, heroId, xpAmount, 0, score, rank, rank, false, []);
        }

        BondAwardResult result = AddAffinity(game, db, heroId, clampedXp);
        if (result.Success)
        {
            game.Bonds.BattleBondXpEarnedThisFight[heroId] = earnedSoFar + result.XpApplied;
        }

        return result;
    }

    /// <summary>
    /// Awards +10 Bond XP to every bondable companion whose favorite meal matches <paramref name="mealId"/>.
    /// </summary>
    public static IReadOnlyList<BondAwardResult> RecordFavoriteMealBond(
        GameState game,
        BalanceDatabase db,
        string mealId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(mealId) || !db.Meals.TryGetValue(mealId, out MealDefinition? meal))
        {
            return [];
        }

        var results = new List<BondAwardResult>();
        for (int i = 0; i < meal.FavoriteHeroIds.Count; i++)
        {
            string heroId = meal.FavoriteHeroIds[i];
            if (game.Party.HasHero(heroId) &&
                db.Heroes.TryGetValue(heroId, out HeroDefinition? heroDef) &&
                (heroDef.Romanceable || heroDef.BroBond))
            {
                results.Add(AddAffinity(game, db, heroId, FavoriteMealBondXp));
            }
        }

        return results;
    }

    /// <summary>
    /// Adds affinity XP directly to a bondable companion (zero jealousy decay or lockouts across companions!)
    /// and updates Bond Rank + romance/bro-bond milestone flags and ending flags.
    /// </summary>
    public static BondAwardResult AddAffinity(
        GameState game,
        BalanceDatabase db,
        string heroId,
        int xpAmount)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(heroId) || !db.Heroes.TryGetValue(heroId, out HeroDefinition? heroDef))
        {
            return new BondAwardResult(false, heroId, xpAmount, 0, 0, 1, 1, false, [], $"Hero '{heroId}' does not exist.");
        }

        if (!game.Party.HasHero(heroId))
        {
            return new BondAwardResult(false, heroId, xpAmount, 0, 0, 1, 1, false, [], $"Hero '{heroId}' is not currently recruited in the party.");
        }

        if (!heroDef.Romanceable && !heroDef.BroBond)
        {
            return new BondAwardResult(false, heroId, xpAmount, 0, 0, 1, 1, false, [], $"Hero '{heroId}' does not track companion bond affinity.");
        }

        if (xpAmount <= 0)
        {
            int curScore = game.Bonds.GetAffinityScore(heroId);
            int curRank = game.Bonds.GetBondRank(heroId);
            return new BondAwardResult(true, heroId, xpAmount, 0, curScore, curRank, curRank, false, []);
        }

        int oldScore = game.Bonds.GetAffinityScore(heroId);
        int oldRank = game.Bonds.GetBondRank(heroId);

        int newScore = oldScore + xpAmount;
        int newRank = Math.Max(oldRank, ComputeBondRank(newScore));

        game.Bonds.AffinityScores[heroId] = newScore;
        game.Bonds.BondRanks[heroId] = newRank;

        var newlyUnlockedMilestones = new List<string>();
        SyncMilestoneFlags(game, db, heroDef, newRank, newlyUnlockedMilestones);

        return new BondAwardResult(
            true,
            heroId,
            xpAmount,
            xpAmount,
            newScore,
            oldRank,
            newRank,
            newRank > oldRank,
            newlyUnlockedMilestones);
    }

    /// <summary>
    /// Completes a companion's Campfire Bond Vignette, granting its Bond XP reward (+15) on first viewing
    /// and recording harmonious romance or loyal bro-bond milestone flags (preserving Torin's partner Mina).
    /// </summary>
    public static VignetteResult CompleteVignette(
        GameState game,
        BalanceDatabase db,
        string vignetteId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(vignetteId) || !db.BondVignettes.TryGetValue(vignetteId, out BondVignetteDefinition? vignette))
        {
            return new VignetteResult(false, false, vignetteId, string.Empty, string.Empty, string.Empty, [], null, $"Vignette '{vignetteId}' does not exist.");
        }

        if (!db.Heroes.TryGetValue(vignette.HeroId, out HeroDefinition? heroDef))
        {
            return new VignetteResult(false, false, vignetteId, vignette.HeroId, vignette.Title, vignette.BondType, vignette.Lines, null, $"Hero '{vignette.HeroId}' does not exist.");
        }

        if (!game.Party.HasHero(vignette.HeroId))
        {
            return new VignetteResult(false, false, vignetteId, vignette.HeroId, vignette.Title, vignette.BondType, [], null, $"Hero '{vignette.HeroId}' has not joined the party yet.");
        }

        if (game.Bonds.SeenVignetteIds.Contains(vignetteId))
        {
            return new VignetteResult(true, true, vignette.Id, vignette.HeroId, vignette.Title, vignette.BondType, vignette.Lines, null);
        }

        game.Bonds.SeenVignetteIds.Add(vignette.Id);

        if (heroDef.Romanceable || string.Equals(vignette.BondType, "romance_harmonious", StringComparison.Ordinal))
        {
            game.Bonds.RomanceMilestoneFlags.Add($"romance_{vignette.HeroId}_{vignette.Id}");
        }
        else if (heroDef.BroBond || string.Equals(vignette.BondType, "bro_bond", StringComparison.Ordinal))
        {
            game.Bonds.BroBondMilestoneFlags.Add($"bro_bond_{vignette.HeroId}_{vignette.Id}");
            if (string.Equals(vignette.HeroId, "hero_torin", StringComparison.Ordinal))
            {
                game.Bonds.BroBondMilestoneFlags.Add("bro_bond_torin_mina_amberhearth");
            }
        }

        BondAwardResult bondAward = AddAffinity(game, db, vignette.HeroId, vignette.BondXpReward);

        return new VignetteResult(
            true,
            false,
            vignette.Id,
            vignette.HeroId,
            vignette.Title,
            vignette.BondType,
            vignette.Lines,
            bondAward);
    }

    /// <summary>
    /// Returns all Campfire Bond Vignettes available (optionally filtered by hub ID), ordered deterministically.
    /// </summary>
    public static IReadOnlyList<BondVignetteDefinition> GetAvailableVignettes(
        GameState game,
        BalanceDatabase db,
        string? hubId = null,
        bool includeSeen = true)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        return db.BondVignettes.Values
            .Where(v => game.Party.HasHero(v.HeroId) &&
                        (string.IsNullOrWhiteSpace(hubId) || string.Equals(v.HubId, hubId, StringComparison.Ordinal)) &&
                        (includeSeen || !game.Bonds.SeenVignetteIds.Contains(v.Id)))
            .OrderBy(v => v.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Returns reactive Campfire Banter scenes whose trigger conditions are currently satisfied
    /// and whose participating heroes are all currently recruited.
    /// </summary>
    public static IReadOnlyList<CampfireBanterDefinition> GetAvailableCampfireBanter(
        GameState game,
        BalanceDatabase db,
        bool includeTriggered = false)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        var available = new List<CampfireBanterDefinition>();
        foreach (CampfireBanterDefinition banter in db.CampfireBanter.Values.OrderBy(b => b.Id, StringComparer.Ordinal))
        {
            if (!includeTriggered && game.WorldSlice.TriggeredBanterIds.Contains(banter.Id))
            {
                continue;
            }

            if (AreAllParticipantsRecruited(game, banter) &&
                IsBanterConditionMet(game, db, banter.TriggerCondition))
            {
                available.Add(banter);
            }
        }

        return available;
    }

    /// <summary>
    /// Triggers a reactive Campfire Banter scene, awarding camaraderie Bond XP (+5) to participating
    /// bondable companions on first trigger.
    /// </summary>
    public static CampfireBanterResult TriggerCampfireBanter(
        GameState game,
        BalanceDatabase db,
        string banterId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(banterId) || !db.CampfireBanter.TryGetValue(banterId, out CampfireBanterDefinition? banter))
        {
            return new CampfireBanterResult(false, false, banterId, null, [], [], $"Campfire banter '{banterId}' does not exist.");
        }

        if (!AreAllParticipantsRecruited(game, banter))
        {
            return new CampfireBanterResult(false, false, banter.Id, banter.Title, [], [], $"Not all participants for campfire banter '{banter.Id}' are currently recruited.");
        }

        if (!IsBanterConditionMet(game, db, banter.TriggerCondition))
        {
            return new CampfireBanterResult(false, false, banter.Id, banter.Title, [], [], $"Trigger condition '{banter.TriggerCondition}' is not currently met.");
        }

        if (game.WorldSlice.TriggeredBanterIds.Contains(banter.Id))
        {
            return new CampfireBanterResult(true, true, banter.Id, banter.Title, banter.Lines, []);
        }

        game.WorldSlice.TriggeredBanterIds.Add(banter.Id);

        var awards = new List<BondAwardResult>();
        for (int i = 0; i < banter.ParticipantHeroIds.Count; i++)
        {
            string heroId = banter.ParticipantHeroIds[i];
            if (game.Party.HasHero(heroId) &&
                db.Heroes.TryGetValue(heroId, out HeroDefinition? heroDef) &&
                (heroDef.Romanceable || heroDef.BroBond))
            {
                awards.Add(AddAffinity(game, db, heroId, BanterBondXp));
            }
        }

        return new CampfireBanterResult(true, false, banter.Id, banter.Title, banter.Lines, awards);
    }

    /// <summary>
    /// Returns the Front-Row Kith Art potency bonus for <paramref name="heroId"/> (<c>+0.05</c> at Bond Rank 2+, else <c>0.0</c>).
    /// </summary>
    public static double GetKithArtPotencyBonus(GameState game, string heroId)
    {
        ArgumentNullException.ThrowIfNull(game);
        return game.Bonds.GetBondRank(heroId) >= 2 ? Rank2KithArtPotencyBonus : 0.0;
    }

    /// <summary>
    /// Returns the Ally-Resonance Hybrid all-stats multiplier bonus when Kael merges via <c>chassis_bond</c>
    /// with <paramref name="partnerHeroId"/> (<c>+0.05</c> at Bond Rank 2+, else <c>0.0</c>).
    /// </summary>
    public static double GetAllyHybridStatBonus(GameState game, BalanceDatabase db, string partnerHeroId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (game.Bonds.GetBondRank(partnerHeroId) < 2)
        {
            return 0.0;
        }

        return db.AllyHybridsByPartnerHeroId.TryGetValue(partnerHeroId, out AllyHybridDefinition? hybrid)
            ? hybrid.BondRank2Bonus
            : DefaultRank2HybridStatBonus;
    }

    /// <summary>
    /// Counts how many of the 4 romanceable female companions have reached at least <paramref name="minRank"/>.
    /// </summary>
    public static int CountRomanceCompanionsAtRank(GameState game, BalanceDatabase db, int minRank = 2)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int count = 0;
        foreach (HeroDefinition hero in db.Heroes.Values)
        {
            if (hero.Romanceable &&
                game.Party.HasHero(hero.Id) &&
                game.Bonds.GetBondRank(hero.Id) >= minRank)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Returns whether harmonious multi-partner romance (2 or more female companions at Rank 2+) is active.
    /// </summary>
    public static bool IsHarmoniousMultiRomanceActive(GameState game, BalanceDatabase db) =>
        CountRomanceCompanionsAtRank(game, db, 2) >= 2;

    /// <summary>
    /// Returns a UI-friendly summary of a companion's current bond progression and synergy bonuses.
    /// </summary>
    public static CompanionBondSummary GetCompanionBondSummary(
        GameState game,
        BalanceDatabase db,
        string heroId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        HeroDefinition heroDef = db.Heroes.TryGetValue(heroId, out HeroDefinition? def)
            ? def
            : throw new KeyNotFoundException($"Hero '{heroId}' was not found in BalanceDatabase.");

        int score = game.Bonds.GetAffinityScore(heroId);
        int rank = game.Bonds.GetBondRank(heroId);
        bool vignetteSeen = !string.IsNullOrWhiteSpace(heroDef.BondVignetteId) &&
                            game.Bonds.SeenVignetteIds.Contains(heroDef.BondVignetteId);

        return new CompanionBondSummary(
            heroDef.Id,
            heroDef.Name,
            heroDef.Romanceable,
            heroDef.BroBond,
            score,
            rank,
            GetNextRankThreshold(rank),
            GetKithArtPotencyBonus(game, heroId),
            GetAllyHybridStatBonus(game, db, heroId),
            vignetteSeen);
    }

    private static void SyncMilestoneFlags(
        GameState game,
        BalanceDatabase db,
        HeroDefinition heroDef,
        int newRank,
        List<string> newlyUnlocked)
    {
        for (int rank = 2; rank <= newRank; rank++)
        {
            if (heroDef.Romanceable)
            {
                string flag = $"romance_{heroDef.Id}_rank_{rank}";
                if (game.Bonds.RomanceMilestoneFlags.Add(flag))
                {
                    newlyUnlocked.Add(flag);
                }

                if (rank == 2)
                {
                    game.WorldSlice.EndingFlags.Add($"ending_bond_{heroDef.Id}_rank2");
                }
            }
            else if (heroDef.BroBond)
            {
                string flag = $"bro_bond_{heroDef.Id}_rank_{rank}";
                if (game.Bonds.BroBondMilestoneFlags.Add(flag))
                {
                    newlyUnlocked.Add(flag);
                }

                if (rank == 2)
                {
                    game.WorldSlice.EndingFlags.Add($"ending_bond_{heroDef.Id}_rank2");
                }
            }
        }

        int totalRomanceable = db.Heroes.Values.Count(h => h.Romanceable);
        int romanceRank2Count = CountRomanceCompanionsAtRank(game, db, 2);

        if (romanceRank2Count >= 2)
        {
            if (game.Bonds.RomanceMilestoneFlags.Add("romance_harmonious_multi"))
            {
                newlyUnlocked.Add("romance_harmonious_multi");
            }

            game.WorldSlice.EndingFlags.Add("ending_flag_harmonious_hearth");
        }

        if (totalRomanceable > 0 && romanceRank2Count >= totalRomanceable)
        {
            if (game.Bonds.RomanceMilestoneFlags.Add("romance_harmonious_all_four"))
            {
                newlyUnlocked.Add("romance_harmonious_all_four");
            }
        }
    }

    private static bool IsBanterConditionMet(GameState game, BalanceDatabase db, string? triggerCondition)
    {
        if (string.IsNullOrWhiteSpace(triggerCondition))
        {
            return true;
        }

        return triggerCondition switch
        {
            "zone_pastoral_valley" => string.Equals(game.ActiveZoneId, "zone_pastoral_valley", StringComparison.Ordinal) ||
                                      game.WorldSlice.VisitedZoneIds.Contains("zone_pastoral_valley"),
            "delve_strain_gte_50" => game.Party.DelveLingeringStrain >= 50,
            "multi_romance_rank2" => IsHarmoniousMultiRomanceActive(game, db),
            _ => game.WorldSlice.EndingFlags.Contains(triggerCondition) ||
                 game.WorldSlice.VisitedZoneIds.Contains(triggerCondition)
        };
    }

    private static bool AreAllParticipantsRecruited(GameState game, CampfireBanterDefinition banter)
    {
        for (int i = 0; i < banter.ParticipantHeroIds.Count; i++)
        {
            if (!game.Party.HasHero(banter.ParticipantHeroIds[i]))
            {
                return false;
            }
        }

        return true;
    }
}
