using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.Rng;

namespace Dracokith.Core.MetaLoops;

/// <summary>
/// Lifecycle state of an active rhythm-tactile fishing session (§9.1).
/// </summary>
public enum FishingSessionPhase
{
    Idle,
    Luring,
    Hooked,
    Caught,
    LineBroken,
    Cancelled
}

/// <summary>
/// Deterministic fish resistance phase during tension reeling (§9.1: 2.2s Calm, 1.6s Thrash).
/// </summary>
public enum FishingFishBehavior
{
    Calm,
    Thrash
}

/// <summary>
/// Result of a single 100 BPM beat-luring twitch input (§9.1).
/// </summary>
public sealed record FishingTwitchResult(
    bool WasOnBeat,
    double TimingDeltaSeconds,
    double BeatWindowSeconds,
    int BeatChain,
    int TechLevel,
    double TechRareMultiplier);

/// <summary>
/// Diagnostic weight entry for deterministic fish species selection.
/// </summary>
public sealed record FishingSpeciesWeight(
    string SpeciesId,
    bool IsRareInStratum,
    double Weight);

/// <summary>
/// Result of a deterministic weighted bite roll via <see cref="IDeterministicRng"/> (§9.1).
/// </summary>
public sealed record FishingBiteResult(
    bool Success,
    FishSpeciesDefinition? HookedFish,
    double RollValue,
    double TotalWeight,
    int TechLevel,
    bool HasOsricCreedBonus,
    IReadOnlyList<FishingSpeciesWeight> CandidateWeights,
    string? Error = null);

/// <summary>
/// Result of advancing the tension/distance reeling loop by <c>dt</c> seconds (§9.1).
/// </summary>
public sealed record FishingReelStepResult(
    FishingSessionPhase Phase,
    FishingFishBehavior Behavior,
    double Distance,
    double Tension,
    double MaxTension,
    bool IsCaught,
    bool IsLineBroken,
    FishingCatchResult? CatchResult = null);

/// <summary>
/// Result of logging a caught fish into inventory, species log, Stamp Card, and Mentor feats.
/// </summary>
public sealed record FishingCatchResult(
    bool Success,
    string FishSpeciesId,
    string FishName,
    bool IsNewSpecies,
    int StampsAdded,
    int CurrentStampBoxes,
    int TotalUniqueSpeciesCaught,
    IReadOnlyList<MentorFeatUnlock> UnlockedMentorFeats,
    string? Error = null);

/// <summary>
/// Result of depositing caught fish with <c>npc_kipp_barter</c> for barter points.
/// </summary>
public sealed record BarterDepositResult(
    bool Success,
    string FishSpeciesId,
    int QuantityTraded,
    int PointsEarned,
    int NewBarterBalance,
    string? Error = null);

/// <summary>
/// Result of purchasing an item from <c>npc_kipp_barter</c> with fish / barter points.
/// </summary>
public sealed record BarterPurchaseResult(
    bool Success,
    string OfferId,
    string ItemId,
    int BarterPointsSpent,
    int RemainingBarterBalance,
    int StampsAdded,
    int CurrentStampBoxes,
    string? Error = null);

/// <summary>
/// Result of claiming a 6-Box Angler Stamp Card milestone reward (3 or 6 boxes).
/// </summary>
public sealed record StampRewardResult(
    bool Success,
    int MilestoneStamps,
    IReadOnlyList<string> GrantedItemIds,
    string? Error = null);

/// <summary>
/// Stateful rhythm-tactile fishing session tracking rod, lure, stratum, cast distance,
/// 100 BPM beat chain (<c>TECH 1–4</c>), hooked fish, tension, and deterministic Calm/Thrash phase (§9.1).
/// </summary>
public sealed class FishingSession
{
    public FishingSession(
        FishingRodDefinition rod,
        FishingLureDefinition lure,
        double beatWindowSeconds)
    {
        Rod = rod ?? throw new ArgumentNullException(nameof(rod));
        Lure = lure ?? throw new ArgumentNullException(nameof(lure));
        BeatWindowSeconds = beatWindowSeconds;
        Stratum = lure.Stratum;
        CastDistance = FishingEngine.GetInitialCastDistance(lure.Stratum);
        Distance = CastDistance;
        Tension = 0.0;
        Phase = FishingSessionPhase.Luring;
        TechLevel = 1;
    }

    public FishingSessionPhase Phase { get; internal set; }
    public FishingRodDefinition Rod { get; }
    public FishingLureDefinition Lure { get; }
    public FishingStratum Stratum { get; }
    public double CastDistance { get; }
    public double MaxCastDistance => FishingEngine.MaxCastDistance;
    public double Distance { get; internal set; }
    public double Tension { get; internal set; }
    public double MaxTension => Rod.MaxTension;
    public double BeatWindowSeconds { get; }
    public int BeatChain { get; internal set; }
    public int TechLevel { get; internal set; }
    public FishSpeciesDefinition? HookedFish { get; internal set; }
    public double ReelElapsedTime { get; internal set; }
    public bool CatchRecorded { get; internal set; }
    public FishingCatchResult? LastCatchResult { get; internal set; }

    public FishingFishBehavior CurrentFishBehavior => FishingEngine.GetFishBehavior(ReelElapsedTime);
    public bool IsCaught => Phase == FishingSessionPhase.Caught;
    public bool IsLineBroken => Phase == FishingSessionPhase.LineBroken;

    /// <summary>
    /// Evaluates a 100 BPM rhythm twitch input against this session's beat window and updates <see cref="TechLevel"/>.
    /// </summary>
    public FishingTwitchResult TwitchOnBeat(double timingOffsetSec) =>
        FishingEngine.TwitchOnBeat(this, timingOffsetSec);

    /// <summary>
    /// Advances tension and line distance physics for one reeling step of <paramref name="dt"/> seconds.
    /// </summary>
    public FishingReelStepResult ReelStep(bool reeling, double dt) =>
        FishingEngine.ReelStep(this, reeling, dt);
}

/// <summary>
/// Pure deterministic Rhythm-Tactile Fishing &amp; Amphibious Barter (<c>npc_kipp_barter</c>) engine (§9.1).
/// </summary>
public static class FishingEngine
{
    public const double MaxCastDistance = 12.0;
    public const double ShallowCastDistance = 8.0;
    public const double MidCastDistance = 9.5;
    public const double DeepCastDistance = 11.0;
    public const double CatchDistanceThreshold = 0.50;

    public const double BeatPeriodSeconds = 0.60; // 100 BPM
    public const double BaseBeatWindowSeconds = 0.12;
    public const double TideMetronomeBonusWindowSeconds = 0.04; // 0.12 + 0.04 = 0.16s

    public const double CalmPhaseDurationSeconds = 2.2;
    public const double ThrashPhaseDurationSeconds = 1.6;
    public const double FullBehaviorCycleSeconds = CalmPhaseDurationSeconds + ThrashPhaseDurationSeconds;

    public const double CalmReelDistanceRate = 1.40;
    public const double CalmReelTensionRate = 8.0;
    public const double ThrashReelDistanceRate = 0.25;
    public const double ThrashReelTensionMult = 1.60;
    public const double SlackTensionDecayRate = 28.0;

    public const int BarterPointsPerStamp = 100;
    public const string BrassCoinLureId = "lure_brass_coin";
    public const string GildedKoiSpeciesId = "fish_gilded_koi";
    public const string TideMetronomeAccessoryId = "acc_tide_metronome";

    /// <summary>
    /// Returns the exact initial hook cast distance for a depth stratum (§9.1):
    /// Shallow = 8.0m, Mid = 9.5m, Deep = 11.0m.
    /// </summary>
    public static double GetInitialCastDistance(FishingStratum stratum) => stratum switch
    {
        FishingStratum.Shallow => ShallowCastDistance,
        FishingStratum.Mid => MidCastDistance,
        FishingStratum.Deep => DeepCastDistance,
        _ => ShallowCastDistance
    };

    /// <summary>
    /// Maps beat-luring <paramref name="beatChain"/> count to <c>TECH 1–4</c> (§9.1).
    /// </summary>
    public static int GetTechLevel(int beatChain) => beatChain switch
    {
        >= 7 => 4,
        >= 4 => 3,
        >= 2 => 2,
        _ => 1
    };

    /// <summary>
    /// Returns the rare-species attraction multiplier for <c>TECH 1–4</c> (§9.1):
    /// 1 -> 1.00, 2 -> 1.25, 3 -> 1.75, 4 -> 3.00.
    /// </summary>
    public static double GetTechRareMultiplier(int techLevel) => techLevel switch
    {
        >= 4 => 3.00,
        3 => 1.75,
        2 => 1.25,
        _ => 1.00
    };

    /// <summary>
    /// Returns the deterministic fish behavior phase at <paramref name="reelElapsedSeconds"/>
    /// (alternating 2.2s Calm and 1.6s Thrash) (§9.1).
    /// </summary>
    public static FishingFishBehavior GetFishBehavior(double reelElapsedSeconds)
    {
        double clamped = Math.Max(0.0, reelElapsedSeconds);
        double cyclePos = clamped % FullBehaviorCycleSeconds;
        return cyclePos < CalmPhaseDurationSeconds
            ? FishingFishBehavior.Calm
            : FishingFishBehavior.Thrash;
    }

    /// <summary>
    /// Computes the party's active on-beat twitch window: <c>0.12s</c> baseline, expanded to <c>0.16s</c>
    /// when <c>acc_tide_metronome</c> (or any equipment with <c>fishing_window_bonus</c>) is equipped or owned (§9.1).
    /// </summary>
    public static double GetEffectiveBeatWindowSeconds(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        double bonus = 0.0;

        foreach (KeyValuePair<string, string?> kvp in game.Party.EquippedAccessories)
        {
            if (!game.Party.HasHero(kvp.Key))
            {
                continue;
            }

            string? accId = kvp.Value;
            if (!string.IsNullOrWhiteSpace(accId) &&
                db.Equipment.TryGetValue(accId, out EquipmentDefinition? eq) &&
                eq.FishingWindowBonus > bonus)
            {
                bonus = eq.FishingWindowBonus;
            }
        }

        if (bonus <= 0.0 &&
            game.Party.GetItemCount(TideMetronomeAccessoryId) > 0 &&
            db.Equipment.TryGetValue(TideMetronomeAccessoryId, out EquipmentDefinition? metronome))
        {
            bonus = metronome.FishingWindowBonus > 0.0 ? metronome.FishingWindowBonus : TideMetronomeBonusWindowSeconds;
        }

        return BaseBeatWindowSeconds + bonus;
    }

    /// <summary>
    /// Selects an owned/unlocked fishing rod as the active equipped rod.
    /// </summary>
    public static bool SelectRod(GameState game, BalanceDatabase db, string rodId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(rodId) || !db.FishingRods.TryGetValue(rodId, out FishingRodDefinition? rod))
        {
            return false;
        }

        bool owned = rod.UnlockedByDefault ||
                     game.Fishing.UnlockedRodIds.Contains(rodId) ||
                     game.Party.GetItemCount(rodId) > 0;
        if (!owned)
        {
            return false;
        }

        game.Fishing.UnlockedRodIds.Add(rodId);
        game.Fishing.EquippedRodId = rodId;
        return true;
    }

    /// <summary>
    /// Selects an owned/starter fishing lure as the active equipped lure.
    /// </summary>
    public static bool SelectLure(GameState game, BalanceDatabase db, string lureId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(lureId) || !db.FishingLures.TryGetValue(lureId, out FishingLureDefinition? lure))
        {
            return false;
        }

        bool owned = lure.UnlockedByDefault ||
                     game.Party.GetItemCount(lureId) > 0 ||
                     string.Equals(game.Fishing.EquippedLureId, lureId, StringComparison.Ordinal);
        if (!owned)
        {
            return false;
        }

        game.Fishing.EquippedLureId = lureId;
        return true;
    }

    /// <summary>
    /// Starts a new stateful fishing cast using the specified (or currently equipped) rod and lure (§9.1).
    /// </summary>
    public static FishingSession StartSession(
        GameState game,
        BalanceDatabase db,
        string? rodId = null,
        string? lureId = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        string resolvedRodId = string.IsNullOrWhiteSpace(rodId) ? game.Fishing.EquippedRodId : rodId;
        string resolvedLureId = string.IsNullOrWhiteSpace(lureId) ? game.Fishing.EquippedLureId : lureId;

        if (!string.IsNullOrWhiteSpace(rodId) && !SelectRod(game, db, rodId))
        {
            throw new InvalidOperationException($"Fishing rod '{rodId}' is not unlocked or does not exist.");
        }

        if (!string.IsNullOrWhiteSpace(lureId) && !SelectLure(game, db, lureId))
        {
            throw new InvalidOperationException($"Fishing lure '{lureId}' is not owned or does not exist.");
        }

        FishingRodDefinition rod = db.FishingRods.TryGetValue(resolvedRodId, out FishingRodDefinition? foundRod)
            ? foundRod
            : throw new KeyNotFoundException($"Fishing rod '{resolvedRodId}' was not found in BalanceDatabase.");

        FishingLureDefinition lure = db.FishingLures.TryGetValue(resolvedLureId, out FishingLureDefinition? foundLure)
            ? foundLure
            : throw new KeyNotFoundException($"Fishing lure '{resolvedLureId}' was not found in BalanceDatabase.");

        double beatWindow = GetEffectiveBeatWindowSeconds(game, db);
        return new FishingSession(rod, lure, beatWindow);
    }

    /// <summary>
    /// Evaluates a 100 BPM rhythm-luring twitch (<c>timingOffsetSec</c> may be either an elapsed clock
    /// timestamp or a direct signed offset from the beat), folding modulo <c>0.60s</c> and updating
    /// <c>BeatChain</c> and <c>TECH 1–4</c> (§9.1).
    /// </summary>
    public static FishingTwitchResult TwitchOnBeat(FishingSession session, double timingOffsetSec)
    {
        ArgumentNullException.ThrowIfNull(session);

        double mod = Math.Abs(timingOffsetSec) % BeatPeriodSeconds;
        double foldedDelta = Math.Min(mod, BeatPeriodSeconds - mod);
        bool onBeat = foldedDelta <= session.BeatWindowSeconds + 1e-9;

        if (session.Phase == FishingSessionPhase.Luring)
        {
            session.BeatChain = onBeat
                ? session.BeatChain + 1
                : Math.Max(0, session.BeatChain - 1);
            session.TechLevel = GetTechLevel(session.BeatChain);
        }

        return new FishingTwitchResult(
            onBeat,
            foldedDelta,
            session.BeatWindowSeconds,
            session.BeatChain,
            session.TechLevel,
            GetTechRareMultiplier(session.TechLevel));
    }

    /// <summary>
    /// Computes deterministic species selection weights for the session's stratum, <c>TECH</c>,
    /// <c>mentor_osric</c> Field Scholar Creed, and <c>lure_brass_coin</c> bonus (§9.1).
    /// </summary>
    public static IReadOnlyList<FishingSpeciesWeight> ComputeSpeciesWeights(
        FishingSession session,
        GameState game,
        BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        double techRareMult = GetTechRareMultiplier(session.TechLevel);
        bool hasOsricCreed = MentorEngine.PartyHasCreed(game, db, CanonicalCreedIds.FieldScholar);
        double osricMult = hasOsricCreed ? 1.15 : 1.00;

        var candidates = db.FishSpecies.Values
            .Where(f => f.Stratum == session.Stratum)
            .OrderBy(f => f.Id, StringComparer.Ordinal)
            .ToList();

        var weights = new List<FishingSpeciesWeight>(candidates.Count);
        for (int i = 0; i < candidates.Count; i++)
        {
            FishSpeciesDefinition f = candidates[i];
            double baseW = f.IsRareInStratum ? 1.0 : 3.0;
            double rareMult = f.IsRareInStratum ? techRareMult * osricMult : 1.0;

            double coinMult = 1.0;
            if (!string.IsNullOrWhiteSpace(session.Lure.BonusTargetSpeciesId) &&
                string.Equals(session.Lure.BonusTargetSpeciesId, f.Id, StringComparison.Ordinal))
            {
                coinMult = session.Lure.BonusWeightMult;
            }
            else if (string.Equals(session.Lure.Id, BrassCoinLureId, StringComparison.Ordinal) &&
                     string.Equals(f.Id, GildedKoiSpeciesId, StringComparison.Ordinal))
            {
                coinMult = 2.00;
            }

            double finalWeight = baseW * rareMult * coinMult;
            weights.Add(new FishingSpeciesWeight(f.Id, f.IsRareInStratum, finalWeight));
        }

        return weights;
    }

    /// <summary>
    /// Deterministically rolls a hooked fish species from the lure's stratum via <see cref="IDeterministicRng"/>
    /// and transitions the session to <see cref="FishingSessionPhase.Hooked"/> (§9.1).
    /// </summary>
    public static FishingBiteResult RollBite(
        FishingSession session,
        GameState game,
        BalanceDatabase db,
        IDeterministicRng rng)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(rng);

        if (session.Phase != FishingSessionPhase.Luring)
        {
            return new FishingBiteResult(false, null, 0.0, 0.0, session.TechLevel, false, [], $"Cannot roll bite in phase '{session.Phase}'.");
        }

        IReadOnlyList<FishingSpeciesWeight> weights = ComputeSpeciesWeights(session, game, db);
        if (weights.Count == 0)
        {
            return new FishingBiteResult(false, null, 0.0, 0.0, session.TechLevel, false, weights, $"No fish species configured for stratum '{session.Stratum}'.");
        }

        double totalWeight = 0.0;
        for (int i = 0; i < weights.Count; i++)
        {
            totalWeight += weights[i].Weight;
        }

        double roll = rng.NextDouble() * totalWeight;
        double cumulative = 0.0;
        string selectedId = weights[^1].SpeciesId;

        for (int i = 0; i < weights.Count; i++)
        {
            cumulative += weights[i].Weight;
            if (roll < cumulative)
            {
                selectedId = weights[i].SpeciesId;
                break;
            }
        }

        FishSpeciesDefinition selected = db.FishSpecies[selectedId];
        session.HookedFish = selected;
        session.Distance = session.CastDistance;
        session.Tension = 0.0;
        session.ReelElapsedTime = 0.0;
        session.CatchRecorded = false;
        session.LastCatchResult = null;
        session.Phase = FishingSessionPhase.Hooked;

        bool hasOsric = MentorEngine.PartyHasCreed(game, db, CanonicalCreedIds.FieldScholar);
        return new FishingBiteResult(true, selected, roll, totalWeight, session.TechLevel, hasOsric, weights);
    }

    /// <summary>
    /// Advances the tension and line-distance reeling physics loop by <paramref name="dt"/> seconds (§9.1).
    /// Call <see cref="CompleteCatch(FishingSession, GameState, BalanceDatabase)"/> or use the
    /// <see cref="ReelStep(FishingSession, GameState, BalanceDatabase, bool, double)"/> overload to log catches into <see cref="GameState"/>.
    /// </summary>
    public static FishingReelStepResult ReelStep(FishingSession session, bool reeling, double dt)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (session.Phase != FishingSessionPhase.Hooked || session.HookedFish is null || dt <= 0.0)
        {
            return new FishingReelStepResult(
                session.Phase,
                session.CurrentFishBehavior,
                session.Distance,
                session.Tension,
                session.MaxTension,
                session.IsCaught,
                session.IsLineBroken,
                session.LastCatchResult);
        }

        FishingFishBehavior behavior = GetFishBehavior(session.ReelElapsedTime);
        FishSpeciesDefinition fish = session.HookedFish;

        if (reeling)
        {
            if (behavior == FishingFishBehavior.Calm)
            {
                session.Distance = Math.Max(0.0, session.Distance - session.Rod.ReelPower * CalmReelDistanceRate * dt);
                session.Tension += CalmReelTensionRate * dt;
            }
            else
            {
                session.Distance = Math.Max(0.0, session.Distance - session.Rod.ReelPower * ThrashReelDistanceRate * dt);
                session.Tension += fish.PullStrength * ThrashReelTensionMult * dt;
            }
        }
        else
        {
            session.Tension = Math.Max(0.0, session.Tension - SlackTensionDecayRate * dt);
            if (behavior == FishingFishBehavior.Thrash)
            {
                session.Distance = Math.Min(MaxCastDistance, session.Distance + fish.EscapeSpeed * dt);
            }
        }

        session.ReelElapsedTime += dt;

        if (session.Tension >= session.Rod.MaxTension)
        {
            session.Tension = session.Rod.MaxTension;
            session.Phase = FishingSessionPhase.LineBroken;
        }
        else if (session.Distance <= CatchDistanceThreshold)
        {
            session.Phase = FishingSessionPhase.Caught;
        }

        return new FishingReelStepResult(
            session.Phase,
            behavior,
            session.Distance,
            session.Tension,
            session.MaxTension,
            session.IsCaught,
            session.IsLineBroken,
            session.LastCatchResult);
    }

    /// <summary>
    /// Advances the reeling physics loop and automatically records the catch into <paramref name="game"/>
    /// (inventory, species log, Stamp Card, and Mentor angler feats) upon landing the fish (§9.1).
    /// </summary>
    public static FishingReelStepResult ReelStep(
        FishingSession session,
        GameState game,
        BalanceDatabase db,
        bool reeling,
        double dt)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        FishingReelStepResult step = ReelStep(session, reeling, dt);
        if (step.IsCaught && !session.CatchRecorded && session.HookedFish is not null)
        {
            FishingCatchResult catchResult = CompleteCatch(session, game, db);
            return step with { CatchResult = catchResult };
        }

        return step;
    }

    /// <summary>
    /// Finalizes a caught session into <paramref name="game"/> idempotently (safe to call once caught).
    /// </summary>
    public static FishingCatchResult CompleteCatch(
        FishingSession session,
        GameState game,
        BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (session.CatchRecorded && session.LastCatchResult is not null)
        {
            return session.LastCatchResult;
        }

        if (session.Phase != FishingSessionPhase.Caught || session.HookedFish is null)
        {
            return new FishingCatchResult(false, string.Empty, string.Empty, false, 0, game.Fishing.StampCardBoxes, game.Fishing.CaughtSpeciesIds.Count, [], "Session has not landed a catch.");
        }

        FishingCatchResult result = RecordCatch(game, db, session.HookedFish.Id);
        if (result.Success)
        {
            session.CatchRecorded = true;
            session.LastCatchResult = result;
        }

        return result;
    }

    /// <summary>
    /// Logs a caught fish species into inventory, species catch counts, 6-box Stamp Card (+1 stamp for
    /// a newly caught unique species), and updates <c>mentor_osric</c>'s <c>unique_fish_caught</c> feat (§9.1).
    /// </summary>
    public static FishingCatchResult RecordCatch(
        GameState game,
        BalanceDatabase db,
        string fishSpeciesId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(fishSpeciesId) || !db.FishSpecies.TryGetValue(fishSpeciesId, out FishSpeciesDefinition? species))
        {
            return new FishingCatchResult(false, fishSpeciesId, string.Empty, false, 0, game.Fishing.StampCardBoxes, game.Fishing.CaughtSpeciesIds.Count, [], $"Fish species '{fishSpeciesId}' does not exist.");
        }

        game.Party.AddItem(species.Id, 1);
        game.Fishing.TotalCatches++;
        game.Fishing.SpeciesCatchCounts[species.Id] =
            (game.Fishing.SpeciesCatchCounts.TryGetValue(species.Id, out int count) ? count : 0) + 1;

        bool isNewSpecies = game.Fishing.CaughtSpeciesIds.Add(species.Id);
        int stampsAdded = 0;

        if (isNewSpecies && game.Fishing.StampCardBoxes < FishingState.MaxStampCardBoxes)
        {
            game.Fishing.StampCardBoxes = Math.Min(FishingState.MaxStampCardBoxes, game.Fishing.StampCardBoxes + 1);
            stampsAdded = 1;
        }

        MentorFeatProgressResult featProgress = MentorEngine.SetFeatMetricValue(
            game,
            db,
            CanonicalFeatMetrics.UniqueFishCaught,
            game.Fishing.CaughtSpeciesIds.Count);

        return new FishingCatchResult(
            true,
            species.Id,
            species.Name,
            isNewSpecies,
            stampsAdded,
            game.Fishing.StampCardBoxes,
            game.Fishing.CaughtSpeciesIds.Count,
            featProgress.NewlyUnlockedFeats);
    }

    /// <summary>
    /// Returns whether Kipp's Secret Barter Stock is unlocked (requires possessing <c>lure_brass_coin</c>).
    /// </summary>
    public static bool HasSecretBarterStockUnlocked(GameState game)
    {
        ArgumentNullException.ThrowIfNull(game);
        return game.Party.GetItemCount(BrassCoinLureId) > 0 ||
               string.Equals(game.Fishing.EquippedLureId, BrassCoinLureId, StringComparison.Ordinal);
    }

    /// <summary>
    /// Lists barter offers currently available from <c>npc_kipp_barter</c>, ordered deterministically.
    /// </summary>
    public static IReadOnlyList<BarterOfferDefinition> GetAvailableBarterOffers(
        GameState game,
        BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        bool secretUnlocked = HasSecretBarterStockUnlocked(game);
        return db.BarterOffers.Values
            .Where(o => !o.RequiresSecretStock || secretUnlocked)
            .OrderBy(o => o.BarterPointsCost)
            .ThenBy(o => o.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Trades caught fish from inventory to <c>npc_kipp_barter</c> in exchange for Barter Points.
    /// </summary>
    public static BarterDepositResult TradeFishForBarterPoints(
        GameState game,
        BalanceDatabase db,
        string fishSpeciesId,
        int quantity = 1)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (quantity <= 0)
        {
            return new BarterDepositResult(false, fishSpeciesId, 0, 0, game.Fishing.BarterPointsBalance, "Trade quantity must be positive.");
        }

        if (string.IsNullOrWhiteSpace(fishSpeciesId) || !db.FishSpecies.TryGetValue(fishSpeciesId, out FishSpeciesDefinition? species))
        {
            return new BarterDepositResult(false, fishSpeciesId, 0, 0, game.Fishing.BarterPointsBalance, $"Fish species '{fishSpeciesId}' does not exist.");
        }

        if (!game.Party.TryConsumeItem(species.Id, quantity))
        {
            return new BarterDepositResult(
                false,
                species.Id,
                0,
                0,
                game.Fishing.BarterPointsBalance,
                $"Insufficient '{species.Id}' in inventory (need {quantity}, have {game.Party.GetItemCount(species.Id)}).");
        }

        int earned = species.BarterPoints * quantity;
        game.Fishing.BarterPointsBalance += earned;

        return new BarterDepositResult(true, species.Id, quantity, earned, game.Fishing.BarterPointsBalance);
    }

    /// <summary>
    /// Exchanges caught fish (optional <paramref name="fishToTrade"/>) and/or accumulated Barter Points
    /// with <c>npc_kipp_barter</c> for an offer item, stamping 1 Stamp Card box per 100 Barter Points spent (§9.1).
    /// </summary>
    public static BarterPurchaseResult BarterFish(
        GameState game,
        BalanceDatabase db,
        string barterOfferId,
        IReadOnlyDictionary<string, int>? fishToTrade = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(barterOfferId) || !db.BarterOffers.TryGetValue(barterOfferId, out BarterOfferDefinition? offer))
        {
            return new BarterPurchaseResult(false, barterOfferId, string.Empty, 0, game.Fishing.BarterPointsBalance, 0, game.Fishing.StampCardBoxes, $"Barter offer '{barterOfferId}' does not exist.");
        }

        if (offer.RequiresSecretStock && !HasSecretBarterStockUnlocked(game))
        {
            return new BarterPurchaseResult(
                false,
                offer.Id,
                offer.ItemId,
                0,
                game.Fishing.BarterPointsBalance,
                0,
                game.Fishing.StampCardBoxes,
                "Secret barter stock requires lure_brass_coin.");
        }

        // Validate optional fish deposit atomically before consuming anything.
        int additionalPoints = 0;
        if (fishToTrade is not null)
        {
            foreach (KeyValuePair<string, int> kvp in fishToTrade)
            {
                if (kvp.Value <= 0)
                {
                    continue;
                }

                if (!db.FishSpecies.TryGetValue(kvp.Key, out FishSpeciesDefinition? species))
                {
                    return new BarterPurchaseResult(false, offer.Id, offer.ItemId, 0, game.Fishing.BarterPointsBalance, 0, game.Fishing.StampCardBoxes, $"Unknown fish species '{kvp.Key}'.");
                }

                if (game.Party.GetItemCount(kvp.Key) < kvp.Value)
                {
                    return new BarterPurchaseResult(false, offer.Id, offer.ItemId, 0, game.Fishing.BarterPointsBalance, 0, game.Fishing.StampCardBoxes, $"Insufficient '{kvp.Key}' to trade.");
                }

                additionalPoints += species.BarterPoints * kvp.Value;
            }
        }

        int projectedBalance = game.Fishing.BarterPointsBalance + additionalPoints;
        if (projectedBalance < offer.BarterPointsCost)
        {
            return new BarterPurchaseResult(
                false,
                offer.Id,
                offer.ItemId,
                0,
                game.Fishing.BarterPointsBalance,
                0,
                game.Fishing.StampCardBoxes,
                $"Insufficient Barter Points (requires {offer.BarterPointsCost}, available {projectedBalance}).");
        }

        // Commit fish trade and spend barter points.
        if (fishToTrade is not null)
        {
            foreach (KeyValuePair<string, int> kvp in fishToTrade)
            {
                if (kvp.Value > 0)
                {
                    game.Party.TryConsumeItem(kvp.Key, kvp.Value);
                }
            }

            game.Fishing.BarterPointsBalance += additionalPoints;
        }

        int prevSpent = game.Fishing.TotalBarterPointsSpent;
        game.Fishing.BarterPointsBalance -= offer.BarterPointsCost;
        game.Fishing.TotalBarterPointsSpent += offer.BarterPointsCost;

        int spendStamps = (game.Fishing.TotalBarterPointsSpent / BarterPointsPerStamp) - (prevSpent / BarterPointsPerStamp);
        int stampsAdded = 0;
        if (spendStamps > 0 && game.Fishing.StampCardBoxes < FishingState.MaxStampCardBoxes)
        {
            int nextBoxes = Math.Min(FishingState.MaxStampCardBoxes, game.Fishing.StampCardBoxes + spendStamps);
            stampsAdded = nextBoxes - game.Fishing.StampCardBoxes;
            game.Fishing.StampCardBoxes = nextBoxes;
        }

        GrantFishingRewardItem(game, db, offer.ItemId);

        return new BarterPurchaseResult(
            true,
            offer.Id,
            offer.ItemId,
            offer.BarterPointsCost,
            game.Fishing.BarterPointsBalance,
            stampsAdded,
            game.Fishing.StampCardBoxes);
    }

    /// <summary>
    /// Claims a 6-Box Angler Stamp Card milestone reward (3 stamps -> <c>acc_angler_cork_ring</c>;
    /// 6 stamps -> <c>rod_river_carbon</c> + <c>acc_tide_metronome</c>) (§9.1).
    /// </summary>
    public static StampRewardResult ClaimStampReward(
        GameState game,
        BalanceDatabase db,
        int milestoneStamps)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        StampCardRewardDefinition? reward = null;
        for (int i = 0; i < db.StampCardRewards.Count; i++)
        {
            if (db.StampCardRewards[i].StampsRequired == milestoneStamps)
            {
                reward = db.StampCardRewards[i];
                break;
            }
        }

        if (reward is null)
        {
            return new StampRewardResult(false, milestoneStamps, [], $"No Stamp Card reward defined for {milestoneStamps} stamps.");
        }

        if (game.Fishing.ClaimedStampMilestones.Contains(milestoneStamps))
        {
            return new StampRewardResult(false, milestoneStamps, [], $"Stamp Card milestone ({milestoneStamps}) has already been claimed.");
        }

        if (game.Fishing.StampCardBoxes < milestoneStamps)
        {
            return new StampRewardResult(
                false,
                milestoneStamps,
                [],
                $"Requires {milestoneStamps} stamps (currently have {game.Fishing.StampCardBoxes}).");
        }

        game.Fishing.ClaimedStampMilestones.Add(milestoneStamps);
        var granted = new List<string>(reward.RewardItemIds.Count);

        for (int i = 0; i < reward.RewardItemIds.Count; i++)
        {
            string itemId = reward.RewardItemIds[i];
            GrantFishingRewardItem(game, db, itemId);
            granted.Add(itemId);
        }

        return new StampRewardResult(true, milestoneStamps, granted);
    }

    /// <summary>
    /// Lists Stamp Card milestones currently eligible to be claimed.
    /// </summary>
    public static IReadOnlyList<StampCardRewardDefinition> GetClaimableStampRewards(
        GameState game,
        BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        return db.StampCardRewards
            .Where(r => game.Fishing.StampCardBoxes >= r.StampsRequired &&
                        !game.Fishing.ClaimedStampMilestones.Contains(r.StampsRequired))
            .OrderBy(r => r.StampsRequired)
            .ToList();
    }

    private static void GrantFishingRewardItem(GameState game, BalanceDatabase db, string itemId)
    {
        if (db.FishingRods.ContainsKey(itemId))
        {
            game.Fishing.UnlockedRodIds.Add(itemId);
        }

        game.Party.AddItem(itemId, 1);
    }
}
