using Dracokith.Core.Data;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.Rng;

namespace Dracokith.Core.World;

/// <summary>
/// Result of zone traversal via connected roads, Illustrated Fast-Travel Map, or Camp Fast-Beacon.
/// </summary>
public sealed record ZoneTravelResult(
    bool Success,
    string PreviousZoneId,
    string CurrentZoneId,
    Vec3 ArrivalPosition,
    int ForageNodesRespawned,
    string? Error = null);

/// <summary>
/// Result of resolving a zero-backtrack 6-hero field-verb obstacle or Ruins puzzle.
/// </summary>
public sealed record ObstacleResolutionResult(
    bool Success,
    bool AlreadyCleared,
    string ObstacleId,
    IReadOnlyList<string> ParticipatingHeroIds,
    IReadOnlyList<string> RewardItemIds,
    string? UnlockedTargetId,
    HavenTickResult? HavenTick,
    string? Error = null);

/// <summary>
/// Result of activating a Hidden Aspect Shrine (e.g., <c>shrine_stone_bastion</c>).
/// </summary>
public sealed record AspectShrineResult(
    bool Success,
    bool AlreadyLooted,
    string ShrineId,
    string? ExecutingHeroId,
    IReadOnlyList<string> NewlyUnlockedAspectIds,
    HavenTickResult? HavenTick,
    string? Error = null);

/// <summary>
/// Result of striking a weak roaming encounter pack for Instant Field-Clear (<c>PartyAvgLevel &gt;= PackLevel + 8</c>).
/// </summary>
public sealed record InstantFieldClearResult(
    bool Cleared,
    string PackId,
    double PartyAverageLevel,
    int PackLevel,
    int ExpAwardedPerHero,
    int GoldAwarded,
    IReadOnlyList<string> DroppedItemIds,
    HavenTickResult? HavenTick,
    PartyExpAwardResult? ExpResult,
    string? Reason = null);

/// <summary>
/// Result of resting at a Diegetic Campfire (<c>RestAtCamp</c>) or Town Inn / Haven Sanctuary (<c>RestAtInn</c>).
/// </summary>
public sealed record RestResult(
    bool IsInnSanctuaryRest,
    int PreviousDelveStrain,
    int TotalExhaustionStacksCleared,
    string? ClearedMealId,
    int ForageNodesRespawned);

/// <summary>
/// Computed ending projection combining telegraphed Moral Choice flags, harmonious companion bonds,
/// Haven progress, and Ironbound/NG+ flags.
/// </summary>
public sealed record EndingSummary(
    string PrimaryEndingId,
    string PrimaryEndingTitle,
    IReadOnlyList<string> EndingFlags,
    IReadOnlyList<string> HarmoniousRomanceRank2HeroIds,
    bool IsHarmoniousMultiRomanceEnding,
    bool IsTorinSwornBrotherEnding,
    int HavenPlotsAtTier2,
    bool IsNgPlus,
    bool IsIronbound);

/// <summary>
/// Result of selecting a clearly telegraphed Moral Choice option (e.g., <c>choice_reliquary_seal</c>).
/// </summary>
public sealed record MoralChoiceResult(
    bool Success,
    bool AlreadySelectedSameOption,
    string ChoiceId,
    string OptionId,
    string EndingFlag,
    string? RewardItemId,
    IReadOnlyList<string> AffirmingHeroIds,
    IReadOnlyList<DialogueLine> ReactionLines,
    IReadOnlyList<BondAwardResult> AffirmingBondAwards,
    EndingSummary EndingSummary,
    string? Error = null);

/// <summary>
/// Result of inspecting or opening a Replay-Rewarded NG+ Antagonist Perspective Vault (<c>vault_solvayne_echo_01</c>).
/// </summary>
public sealed record NgPlusVaultResult(
    bool Success,
    bool IsLocked,
    bool IsFirstView,
    string VaultId,
    string Title,
    string? LockedHint,
    string? LogText,
    IReadOnlyList<DialogueLine> Lines,
    string? RewardItemId,
    string? RewardBannerId,
    string? Error = null);

/// <summary>
/// Manages Sunspire Reach micro-continent exploration: zone traversal, Illustrated Fast-Travel Map,
/// Camp Fast-Beacon, zero-backtrack 6-hero field-verb obstacles, Hidden Aspect Shrines,
/// Instant Field-Clear (<c>&gt;= +8</c> levels), Diegetic Campfire vs Inn Rest (Strain Grounding vs KO Exhaustion),
/// telegraphed Moral Choices &amp; Ending synthesis, and NG+ Perspective Vaults (§2.4, §4.1–§4.4).
/// </summary>
public static class MicroContinentEngine
{
    public const string ValleyZoneId = "zone_pastoral_valley";
    public const string RuinsZoneId = "zone_ancient_ruins";
    public const string HavenZoneId = "zone_frontier_haven";
    public const int InstantFieldClearLevelDelta = 8;
    public const int MoralAffirmationBondXp = 5;

    /// <summary>
    /// Computes the party's arithmetic average hero level across all 6 heroes.
    /// </summary>
    public static double GetAveragePartyLevel(GameState game)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (game.Party.Heroes.Count == 0)
        {
            return 1.0;
        }

        double sum = 0.0;
        for (int i = 0; i < game.Party.Heroes.Count; i++)
        {
            sum += game.Party.Heroes[i].Level;
        }

        return sum / game.Party.Heroes.Count;
    }

    /// <summary>
    /// Cycles the active field leader index (<c>L1</c>/<c>R1</c>) instantaneously across all 6 heroes.
    /// </summary>
    public static HeroRuntimeState? CycleFieldLeader(GameState game, int delta = 1)
    {
        ArgumentNullException.ThrowIfNull(game);
        int count = game.Party.Heroes.Count;
        if (count == 0)
        {
            game.ActiveFieldLeaderIndex = 0;
            return null;
        }

        int next = ((game.ActiveFieldLeaderIndex + delta) % count + count) % count;
        game.ActiveFieldLeaderIndex = next;
        return game.Party.Heroes[next];
    }

    /// <summary>
    /// Travels to <paramref name="targetZoneId"/> via the Illustrated Fast-Travel Map (default) or
    /// direct zone connection, refreshing hunting/foraging nodes on zone re-entry.
    /// </summary>
    public static ZoneTravelResult TravelToZone(
        GameState game,
        BalanceDatabase db,
        string targetZoneId,
        bool viaFastTravelMap = true,
        Vec3? arrivalPosition = null,
        bool bypassProgressionGate = false)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        string previousZone = game.ActiveZoneId;

        if (string.IsNullOrWhiteSpace(targetZoneId) || !db.Zones.ContainsKey(targetZoneId))
        {
            return new ZoneTravelResult(false, previousZone, previousZone, game.PlayerPosition, 0, $"Zone '{targetZoneId}' does not exist.");
        }

        if (!bypassProgressionGate && !StoryProgressionEngine.IsZoneAccessible(game, db, targetZoneId))
        {
            return new ZoneTravelResult(
                false,
                previousZone,
                previousZone,
                game.PlayerPosition,
                0,
                $"Zone '{targetZoneId}' is not yet unlocked in story progression.");
        }

        if (!bypassProgressionGate &&
            viaFastTravelMap &&
            !string.Equals(previousZone, targetZoneId, StringComparison.Ordinal) &&
            !game.Progression.HasFeature(CanonicalFeatureFlags.FastTravel))
        {
            return new ZoneTravelResult(
                false,
                previousZone,
                previousZone,
                game.PlayerPosition,
                0,
                "Fast travel is not yet unlocked in story progression.");
        }

        if (!viaFastTravelMap &&
            !string.Equals(previousZone, targetZoneId, StringComparison.Ordinal) &&
            db.Zones.TryGetValue(previousZone, out ZoneDefinition? currentZone) &&
            !currentZone.ConnectedZoneIds.Contains(targetZoneId, StringComparer.Ordinal))
        {
            return new ZoneTravelResult(
                false,
                previousZone,
                previousZone,
                game.PlayerPosition,
                0,
                $"Zone '{targetZoneId}' is not directly connected to '{previousZone}'.");
        }

        game.ActiveZoneId = targetZoneId;
        game.PlayerPosition = arrivalPosition ?? Vec3.Zero;
        game.WorldSlice.VisitedZoneIds.Add(targetZoneId);

        int respawned = HuntingForagingEngine.RespawnForageNodes(game, db, targetZoneId);

        return new ZoneTravelResult(true, previousZone, targetZoneId, game.PlayerPosition, respawned);
    }

    /// <summary>
    /// Uses the instant Camp Fast-Beacon to jump directly between <c>zone_pastoral_valley</c>
    /// (<c>camp_alder_hearth</c>) and <c>zone_frontier_haven</c>.
    /// </summary>
    public static ZoneTravelResult UseCampFastBeacon(
        GameState game,
        BalanceDatabase db,
        bool bypassProgressionGate = false)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        string destination = string.Equals(game.ActiveZoneId, HavenZoneId, StringComparison.Ordinal)
            ? ValleyZoneId
            : HavenZoneId;

        return TravelToZone(
            game,
            db,
            destination,
            viaFastTravelMap: true,
            arrivalPosition: null,
            bypassProgressionGate: bypassProgressionGate);
    }

    /// <summary>
    /// Returns all zones selectable on the Illustrated Fast-Travel Map, ordered deterministically.
    /// </summary>
    public static IReadOnlyList<ZoneDefinition> GetFastTravelDestinations(BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Zones.Values.OrderBy(z => z.VisualRegister).ThenBy(z => z.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Returns all currently accessible zones for <paramref name="game"/> on the Illustrated Fast-Travel Map.
    /// </summary>
    public static IReadOnlyList<ZoneDefinition> GetFastTravelDestinations(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        return db.Zones.Values
            .Where(z => StoryProgressionEngine.IsZoneAccessible(game, db, z.Id))
            .OrderBy(z => z.VisualRegister)
            .ThenBy(z => z.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Resolves a zero-backtrack 6-hero field-verb obstacle or Ruins puzzle by automatically checking
    /// whether the active 6-hero party possesses all required verbs (no Camp swap needed!).
    /// Grants configured item rewards and +1 Haven Battle Tick on first resolution.
    /// </summary>
    public static ObstacleResolutionResult TryResolveObstacle(
        GameState game,
        BalanceDatabase db,
        string obstacleId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(obstacleId) || !db.FieldObstacles.TryGetValue(obstacleId, out FieldObstacleDefinition? obstacle))
        {
            return new ObstacleResolutionResult(false, false, obstacleId, [], [], null, null, $"Field obstacle '{obstacleId}' does not exist.");
        }

        if (game.WorldSlice.ClearedObstacleIds.Contains(obstacle.Id))
        {
            return new ObstacleResolutionResult(true, true, obstacle.Id, [], [], obstacle.UnlocksTargetId, null);
        }

        var participatingHeroes = new List<string>(obstacle.RequiredVerbIds.Count);
        for (int i = 0; i < obstacle.RequiredVerbIds.Count; i++)
        {
            string requiredVerb = obstacle.RequiredVerbIds[i];
            string? heroId = HuntingForagingEngine.FindHeroWithFieldVerb(game, db, requiredVerb);
            if (heroId is null)
            {
                return new ObstacleResolutionResult(
                    false,
                    false,
                    obstacle.Id,
                    [],
                    [],
                    obstacle.UnlocksTargetId,
                    null,
                    $"Party does not have a hero with required field verb '{requiredVerb}'.");
            }

            if (!participatingHeroes.Contains(heroId, StringComparer.Ordinal))
            {
                participatingHeroes.Add(heroId);
            }
        }

        game.WorldSlice.ClearedObstacleIds.Add(obstacle.Id);

        var grantedItems = new List<string>(obstacle.RewardItemIds.Count);
        for (int i = 0; i < obstacle.RewardItemIds.Count; i++)
        {
            string itemId = obstacle.RewardItemIds[i];
            if (db.FishingRods.ContainsKey(itemId))
            {
                game.Fishing.UnlockedRodIds.Add(itemId);
            }

            game.Party.AddItem(itemId, 1);
            grantedItems.Add(itemId);
        }

        HavenTickResult? tickResult = obstacle.GrantsHavenTick
            ? HavenEngine.AdvanceBattleTicks(game, db, 1)
            : null;

        return new ObstacleResolutionResult(
            true,
            false,
            obstacle.Id,
            participatingHeroes,
            grantedItems,
            obstacle.UnlocksTargetId,
            tickResult);
    }

    /// <summary>
    /// Activates a Hidden Aspect Shrine (e.g., <c>shrine_stone_bastion</c>), unlocking its Aspect Loom
    /// components (<c>affinity_stone</c>, <c>catalyst_anchor</c>) and advancing +1 Haven Tick on first discovery.
    /// </summary>
    public static AspectShrineResult TryUnlockAspectShrine(
        GameState game,
        BalanceDatabase db,
        string shrineId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(shrineId) || !db.AspectShrines.TryGetValue(shrineId, out AspectShrineDefinition? shrine))
        {
            return new AspectShrineResult(false, false, shrineId, null, [], null, $"Aspect shrine '{shrineId}' does not exist.");
        }

        if (game.WorldSlice.LootedShrineIds.Contains(shrine.Id))
        {
            return new AspectShrineResult(true, true, shrine.Id, null, [], null);
        }

        string? executingHeroId = HuntingForagingEngine.FindHeroWithFieldVerb(game, db, shrine.RequiredVerbId);
        if (executingHeroId is null)
        {
            return new AspectShrineResult(
                false,
                false,
                shrine.Id,
                null,
                [],
                null,
                $"Party does not have a hero with required field verb '{shrine.RequiredVerbId}'.");
        }

        game.WorldSlice.LootedShrineIds.Add(shrine.Id);

        var newlyUnlocked = new List<string>(shrine.UnlockAspectIds.Count);
        for (int i = 0; i < shrine.UnlockAspectIds.Count; i++)
        {
            string aspectId = shrine.UnlockAspectIds[i];
            if (game.Party.UnlockedAspectIds.Add(aspectId))
            {
                newlyUnlocked.Add(aspectId);
            }
        }

        HavenTickResult? tickResult = shrine.GrantsHavenTick
            ? HavenEngine.AdvanceBattleTicks(game, db, 1)
            : null;

        return new AspectShrineResult(true, false, shrine.Id, executingHeroId, newlyUnlocked, tickResult);
    }

    /// <summary>
    /// Returns whether <paramref name="packId"/> qualifies for Instant Field-Clear
    /// (non-boss pack with <c>PartyAvgLevel &gt;= Pack.PackLevel + 8</c>) (§2.4).
    /// </summary>
    public static bool CanInstantFieldClear(GameState game, BalanceDatabase db, string packId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(packId) || !db.EncounterPacks.TryGetValue(packId, out EncounterPackDefinition? pack))
        {
            return false;
        }

        if (pack.IsBossEncounter)
        {
            return false;
        }

        return GetAveragePartyLevel(game) >= pack.PackLevel + InstantFieldClearLevelDelta;
    }

    /// <summary>
    /// Resolves Instant Field-Clear when <c>PartyAvgLevel &gt;= Pack.PackLevel + 8</c> on a non-boss pack:
    /// awards <c>Ceiling(BaseExp * 0.50)</c> to all 6 heroes, enemy gold &amp; drop rolls via
    /// <see cref="IDeterministicRng"/>, and +1 Haven Battle Tick with zero combat cut (§2.4).
    /// </summary>
    public static InstantFieldClearResult TryInstantFieldClear(
        GameState game,
        BalanceDatabase db,
        string packId,
        IDeterministicRng? rng = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        double avgLevel = GetAveragePartyLevel(game);

        if (string.IsNullOrWhiteSpace(packId) || !db.EncounterPacks.TryGetValue(packId, out EncounterPackDefinition? pack))
        {
            return new InstantFieldClearResult(false, packId, avgLevel, 0, 0, 0, [], null, null, $"Encounter pack '{packId}' does not exist.");
        }

        if (pack.IsBossEncounter)
        {
            return new InstantFieldClearResult(false, pack.Id, avgLevel, pack.PackLevel, 0, 0, [], null, null, "Boss encounters cannot be instant field-cleared.");
        }

        if (avgLevel < pack.PackLevel + InstantFieldClearLevelDelta)
        {
            return new InstantFieldClearResult(
                false,
                pack.Id,
                avgLevel,
                pack.PackLevel,
                0,
                0,
                [],
                null,
                null,
                $"Party average level ({avgLevel:0.##}) must be at least {pack.PackLevel + InstantFieldClearLevelDelta} (pack level {pack.PackLevel} + {InstantFieldClearLevelDelta}).");
        }

        SplitMix64Rng? ownedSplitMix = null;
        IDeterministicRng effectiveRng;
        if (rng is not null)
        {
            effectiveRng = rng;
        }
        else if (game.UseNeutralRng)
        {
            effectiveRng = new NeutralDeterministicRng(0.5);
        }
        else
        {
            ownedSplitMix = new SplitMix64Rng(game.RngState);
            effectiveRng = ownedSplitMix;
        }

        int baseExp = pack.BaseExp ?? 0;
        int goldTotal = 0;
        var droppedItems = new List<string>();

        for (int i = 0; i < pack.EnemyIds.Count; i++)
        {
            string enemyId = pack.EnemyIds[i];
            if (!db.Enemies.TryGetValue(enemyId, out EnemyDefinition? enemy))
            {
                continue;
            }

            if (pack.BaseExp is null)
            {
                baseExp += enemy.ExpReward;
            }

            goldTotal += enemy.GoldReward;
            game.Party.BestiaryKilledEnemyIds.Add(enemy.Id);

            for (int d = 0; d < enemy.DropTable.Count; d++)
            {
                DropTableEntry drop = enemy.DropTable[d];
                if (drop.Chance <= 0.0)
                {
                    continue;
                }

                if (drop.Chance >= 1.0 || effectiveRng.NextDouble() < drop.Chance)
                {
                    int qty = Math.Max(1, drop.Quantity);
                    game.Party.AddItem(drop.ItemId, qty);
                    for (int q = 0; q < qty; q++)
                    {
                        droppedItems.Add(drop.ItemId);
                    }
                }
            }
        }

        if (ownedSplitMix is not null)
        {
            game.RngState = ownedSplitMix.State;
        }

        int halfExp = baseExp > 0 ? (int)Math.Ceiling(baseExp * 0.50) : 0;
        game.Zenny += goldTotal;
        game.WorldSlice.DefeatedPackIds.Add(pack.Id);

        PartyExpAwardResult expResult = MentorEngine.AwardPartyExp(game, db, halfExp, earnedEfficiencyBonus: false);
        HavenTickResult tickResult = HavenEngine.AdvanceBattleTicks(game, db, 1);

        return new InstantFieldClearResult(
            true,
            pack.Id,
            avgLevel,
            pack.PackLevel,
            halfExp,
            goldTotal,
            droppedItems,
            tickResult,
            expResult);
    }

    /// <summary>
    /// Diegetic Campfire Rest &amp; Strain Grounding Ritual (<c>camp_alder_hearth</c>):
    /// restores 100% HP (up to <c>EffectiveMaxHP</c>) and 100% AP, clears <c>status_drained</c>,
    /// purges <see cref="PartyState.DelveLingeringStrain"/> cleanly to <c>0</c>, clears any prior Camp Meal,
    /// respawns forage nodes, and PRESERVES KO <see cref="HeroRuntimeState.ExhaustionStacks"/> until <see cref="RestAtInn"/> (§2.1, §4.2).
    /// </summary>
    public static RestResult RestAtCamp(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int previousStrain = game.Party.DelveLingeringStrain;
        game.Party.DelveLingeringStrain = 0;
        string? clearedMeal = CookingEngine.ClearActiveMeal(game);

        for (int i = 0; i < game.Party.Heroes.Count; i++)
        {
            HeroRuntimeState hero = game.Party.Heroes[i];
            hero.HasDrained = false;

            hero.CurrentHp = MentorEngine.ComputeEffectiveMaxHp(game, db, hero);
            hero.CurrentAp = MentorEngine.ComputeEffectiveMaxAp(game, db, hero);
        }

        int respawned = HuntingForagingEngine.RespawnForageNodes(game, db);

        return new RestResult(false, previousStrain, 0, clearedMeal, respawned);
    }

    /// <summary>
    /// Town Inn / Haven <c>plot_respec_shrine</c> Sanctuary Rest:
    /// performs full Campfire recovery AND cures all KO <see cref="HeroRuntimeState.ExhaustionStacks"/> to <c>0</c> (§2.1, §4.4).
    /// </summary>
    public static RestResult RestAtInn(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int previousStrain = game.Party.DelveLingeringStrain;
        game.Party.DelveLingeringStrain = 0;
        string? clearedMeal = CookingEngine.ClearActiveMeal(game);
        int clearedExhaustion = 0;

        for (int i = 0; i < game.Party.Heroes.Count; i++)
        {
            HeroRuntimeState hero = game.Party.Heroes[i];
            clearedExhaustion += Math.Max(0, hero.ExhaustionStacks);
            hero.ExhaustionStacks = 0;
            hero.HasDrained = false;

            hero.CurrentHp = MentorEngine.ComputeEffectiveMaxHp(game, db, hero);
            hero.CurrentAp = MentorEngine.ComputeEffectiveMaxAp(game, db, hero);
        }

        int respawned = HuntingForagingEngine.RespawnForageNodes(game, db);

        return new RestResult(true, previousStrain, clearedExhaustion, clearedMeal, respawned);
    }

    /// <summary>
    /// Resolves a clearly telegraphed Moral Choice (e.g., <c>choice_reliquary_seal</c>), setting its
    /// ending flag, granting its relic reward once, awarding affirming companion Bond XP, and returning
    /// the updated <see cref="EndingSummary"/> (§4.3 of Cast Spec, §10.8).
    /// </summary>
    public static MoralChoiceResult SelectMoralChoice(
        GameState game,
        BalanceDatabase db,
        string choiceId,
        string optionId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        EndingSummary currentSummary = EvaluateEndingSummary(game, db);

        if (string.IsNullOrWhiteSpace(choiceId) || !db.MoralChoices.TryGetValue(choiceId, out MoralChoiceDefinition? choice))
        {
            return new MoralChoiceResult(false, false, choiceId, optionId, string.Empty, null, [], [], [], currentSummary, $"Moral choice '{choiceId}' does not exist.");
        }

        MoralChoiceOptionDefinition? selectedOption = null;
        for (int i = 0; i < choice.Options.Count; i++)
        {
            if (string.Equals(choice.Options[i].Id, optionId, StringComparison.Ordinal))
            {
                selectedOption = choice.Options[i];
                break;
            }
        }

        if (selectedOption is null)
        {
            return new MoralChoiceResult(false, false, choice.Id, optionId, string.Empty, null, [], [], [], currentSummary, $"Option '{optionId}' does not exist on moral choice '{choice.Id}'.");
        }

        List<string> recruitedAffirmingHeroIds = selectedOption.AffirmingHeroIds
            .Where(game.Party.HasHero)
            .ToList();

        List<DialogueLine> filteredReactionLines = selectedOption.ReactionLines
            .Where(line => string.IsNullOrWhiteSpace(line.Speaker) ||
                           !db.Heroes.ContainsKey(line.Speaker) ||
                           game.Party.HasHero(line.Speaker))
            .ToList();

        game.WorldSlice.EnsureCollectionsNormalized();

        if (game.WorldSlice.MoralChoicesByNode.TryGetValue(choice.Id, out string? previousOptionId))
        {
            if (string.Equals(previousOptionId, selectedOption.Id, StringComparison.Ordinal))
            {
                return new MoralChoiceResult(
                    true,
                    true,
                    choice.Id,
                    selectedOption.Id,
                    selectedOption.EndingFlag,
                    null,
                    recruitedAffirmingHeroIds,
                    filteredReactionLines,
                    [],
                    currentSummary);
            }

            // Cleanly swap out the previous option's ending flag if re-selecting.
            for (int i = 0; i < choice.Options.Count; i++)
            {
                if (string.Equals(choice.Options[i].Id, previousOptionId, StringComparison.Ordinal))
                {
                    game.WorldSlice.EndingFlags.Remove(choice.Options[i].EndingFlag);
                    break;
                }
            }
        }

        game.WorldSlice.SelectedMoralChoiceId = selectedOption.Id;
        game.WorldSlice.MoralChoicesByNode[choice.Id] = selectedOption.Id;
        if (!string.IsNullOrWhiteSpace(selectedOption.EndingFlag))
        {
            game.WorldSlice.EndingFlags.Add(selectedOption.EndingFlag);
        }

        // Relic reward is strictly once per moral choice node per playthrough and never duplicated
        // if already owned in Inventory OR equipped on any hero (prevents equip+toggle & dual-relic exploits).
        string? grantedRewardItemId = null;
        if (!game.WorldSlice.ClaimedMoralChoiceRewardsByNode.ContainsKey(choice.Id) &&
            !string.IsNullOrWhiteSpace(selectedOption.RewardItemId))
        {
            game.WorldSlice.ClaimedMoralChoiceRewardsByNode[choice.Id] = selectedOption.RewardItemId;
            if (!HasItemInInventoryOrEquipped(game.Party, selectedOption.RewardItemId))
            {
                game.Party.AddItem(selectedOption.RewardItemId, 1);
                grantedRewardItemId = selectedOption.RewardItemId;
            }
        }

        // Affirming companion Bond XP is strictly once per moral choice node per playthrough.
        var bondAwards = new List<BondAwardResult>();
        if (game.WorldSlice.ClaimedMoralChoiceBondNodeIds.Add(choice.Id))
        {
            for (int i = 0; i < recruitedAffirmingHeroIds.Count; i++)
            {
                string heroId = recruitedAffirmingHeroIds[i];
                if (db.Heroes.TryGetValue(heroId, out HeroDefinition? heroDef) &&
                    (heroDef.Romanceable || heroDef.BroBond))
                {
                    bondAwards.Add(BondEngine.AddAffinity(game, db, heroId, MoralAffirmationBondXp));
                }
            }
        }

        EndingSummary updatedSummary = EvaluateEndingSummary(game, db);

        return new MoralChoiceResult(
            true,
            false,
            choice.Id,
            selectedOption.Id,
            selectedOption.EndingFlag,
            grantedRewardItemId,
            recruitedAffirmingHeroIds,
            filteredReactionLines,
            bondAwards,
            updatedSummary);
    }

    private static bool HasItemInInventoryOrEquipped(PartyState party, string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return false;
        }

        if (party.GetItemCount(itemId) > 0)
        {
            return true;
        }

        foreach (string? equipped in party.EquippedAccessories.Values)
        {
            if (string.Equals(equipped, itemId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        foreach (string? equipped in party.EquippedWeapons.Values)
        {
            if (string.Equals(equipped, itemId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        foreach (string? equipped in party.EquippedArmor.Values)
        {
            if (string.Equals(equipped, itemId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Computes the current telegraphed Multiple Ending projection incorporating Moral Choice flags,
    /// harmonious companion romance bonds, Torin's Sworn Brotherhood, Haven growth, and NG+/Ironbound status.
    /// </summary>
    public static EndingSummary EvaluateEndingSummary(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        string primaryId;
        string primaryTitle;

        if (game.WorldSlice.EndingFlags.Contains("ending_flag_defiance"))
        {
            primaryId = "ending_unbound_dawn";
            primaryTitle = "Unbound Dawn — Mortal Freedom";
        }
        else if (game.WorldSlice.EndingFlags.Contains("ending_flag_stewardship"))
        {
            primaryId = "ending_living_archive";
            primaryTitle = "Living Archive — Measured Stewardship";
        }
        else
        {
            primaryId = "ending_undecided";
            primaryTitle = "Sunspire Reach — Path Unchosen";
        }

        List<string> romanceRank2Ids = db.Heroes.Values
            .Where(h => h.Romanceable && game.Party.HasHero(h.Id) && game.Bonds.GetBondRank(h.Id) >= 2)
            .OrderBy(h => h.Id, StringComparer.Ordinal)
            .Select(h => h.Id)
            .ToList();

        bool isMultiRomance = romanceRank2Ids.Count >= 2;
        bool isTorinBro = game.Party.HasHero("hero_torin") && game.Bonds.GetBondRank("hero_torin") >= 2;
        int tier2Plots = HavenEngine.CountPlotsAtTierOrHigher(game, db, 2);

        List<string> sortedFlags = game.WorldSlice.EndingFlags
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

        return new EndingSummary(
            primaryId,
            primaryTitle,
            sortedFlags,
            romanceRank2Ids,
            isMultiRomance,
            isTorinBro,
            tier2Plots,
            game.IsNgPlus,
            game.DifficultyPreset == DifficultyPreset.Ironbound);
    }

    /// <summary>
    /// Inspects or opens a Replay-Rewarded NG+ Antagonist Perspective Vault (<c>vault_solvayne_echo_01</c>).
    /// Locked on Playthrough 1 with a transparent hint; when unlocked via NG+ or F1 Playtest Flag,
    /// reveals Archon Solvayne's log and awards <c>acc_solvayne_prism</c> + cosmetic banner once (§4.3 of Cast Spec).
    /// </summary>
    public static NgPlusVaultResult TryAccessNgPlusVault(
        GameState game,
        BalanceDatabase db,
        string vaultId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (string.IsNullOrWhiteSpace(vaultId) || !db.NgPlusVaults.TryGetValue(vaultId, out NgPlusVaultDefinition? vault))
        {
            return new NgPlusVaultResult(false, true, false, vaultId, string.Empty, null, null, [], null, null, $"NG+ vault '{vaultId}' does not exist.");
        }

        bool isUnlocked = game.IsNgPlus ||
                          game.WorldSlice.NgPlusVaultUnlocked ||
                          (!string.IsNullOrWhiteSpace(vault.RequiresFlag) && game.WorldSlice.EndingFlags.Contains(vault.RequiresFlag));

        if (!isUnlocked)
        {
            return new NgPlusVaultResult(
                false,
                true,
                false,
                vault.Id,
                vault.Title,
                vault.LockedHint,
                null,
                [],
                null,
                null,
                vault.LockedHint ?? "Vault is sealed until New Game+ is unlocked.");
        }

        bool isFirstView = !game.WorldSlice.NgPlusVaultViewed;
        game.WorldSlice.NgPlusVaultViewed = true;

        if (isFirstView)
        {
            if (!string.IsNullOrWhiteSpace(vault.RewardItemId))
            {
                game.Party.AddItem(vault.RewardItemId, 1);
            }

            if (!string.IsNullOrWhiteSpace(vault.RewardBannerId))
            {
                game.WorldSlice.EndingFlags.Add(vault.RewardBannerId);
            }
        }

        return new NgPlusVaultResult(
            true,
            false,
            isFirstView,
            vault.Id,
            vault.Title,
            null,
            vault.LogText,
            vault.Lines,
            isFirstView ? vault.RewardItemId : null,
            isFirstView ? vault.RewardBannerId : null);
    }

    /// <summary>
    /// Transitions <paramref name="game"/> into New Game+ (returning <paramref name="game"/>),
    /// carrying over Aspects, Party Skill Codex, Mentor progression, Hero levels/gear/inventory,
    /// Fishing mastery, and harmonious Companion Bonds while resetting world exploration obstacles,
    /// packs, moral choices, and unlocking NG+ Antagonist Perspective Vaults.
    /// </summary>
    public static GameState StartNewGamePlus(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        game.IsNgPlus = true;
        game.ActiveZoneId = ValleyZoneId;
        game.ActiveFieldLeaderIndex = 0;
        game.PlayerPosition = Vec3.Zero;

        game.WorldSlice.ClearedObstacleIds.Clear();
        game.WorldSlice.DefeatedPackIds.Clear();
        game.WorldSlice.RespawnPackIds.Clear();
        game.WorldSlice.LootedShrineIds.Clear();
        game.WorldSlice.LootedForageNodeIds.Clear();
        game.WorldSlice.EnsureCollectionsNormalized();
        game.WorldSlice.SelectedMoralChoiceId = null;
        game.WorldSlice.MoralChoicesByNode.Clear();
        game.WorldSlice.ClaimedMoralChoiceBondNodeIds.Clear();
        game.WorldSlice.ClaimedMoralChoiceRewardsByNode.Clear();
        game.WorldSlice.EndingFlags.Clear();
        game.WorldSlice.TriggeredBanterIds.Clear();
        game.WorldSlice.VisitedZoneIds.Clear();
        game.WorldSlice.VisitedZoneIds.Add(ValleyZoneId);
        game.WorldSlice.NgPlusVaultUnlocked = true;
        game.WorldSlice.NgPlusVaultViewed = false;

        // Re-sync persistent bond rank ending flags on the clean NG+ WorldSlice state.
        foreach (HeroDefinition hero in db.Heroes.Values)
        {
            if (game.Party.HasHero(hero.Id) &&
                (hero.Romanceable || hero.BroBond) &&
                game.Bonds.GetBondRank(hero.Id) >= 2)
            {
                game.WorldSlice.EndingFlags.Add($"ending_bond_{hero.Id}_rank2");
            }
        }

        if (BondEngine.IsHarmoniousMultiRomanceActive(game, db))
        {
            game.WorldSlice.EndingFlags.Add("ending_flag_harmonious_hearth");
        }

        // Full Sanctuary recovery at the start of NG+.
        RestAtInn(game, db);

        return game;
    }
}
