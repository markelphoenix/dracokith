using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Persistent progression state for the 3 task-based mentors, all 9 canonical feat metrics,
/// unlocked mentor codex skills, and cumulative per-hero growth deltas for exact Growth Respec.
/// </summary>
public sealed class MentorProgressState
{
    [JsonPropertyName("unlocked_mentor_ids")]
    public HashSet<string> UnlockedMentorIds { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Tracked party feat counters keyed by the 9 canonical metrics in <see cref="CanonicalFeatMetrics"/>.
    /// </summary>
    [JsonPropertyName("feat_counters")]
    public Dictionary<string, int> FeatCounters { get; set; } = CreateDefaultFeatCounters();

    [JsonPropertyName("completed_feat_ids")]
    public HashSet<string> CompletedFeatIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("unlocked_mentor_skill_ids")]
    public HashSet<string> UnlockedMentorSkillIds { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Distinct Directional Fusion skill IDs triggered (backs <c>unique_fusions_triggered</c>).
    /// </summary>
    [JsonPropertyName("unique_fusions_triggered")]
    public HashSet<string> UniqueFusionsTriggered { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Distinct Campfire Meal IDs cooked (backs <c>unique_meals_cooked</c>).
    /// </summary>
    [JsonPropertyName("unique_meals_cooked")]
    public HashSet<string> UniqueMealsCooked { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Cumulative mentor stat growth deltas per hero ID for exact Lv1-&gt;LvN stat math and Growth Respec.
    /// </summary>
    [JsonPropertyName("cumulative_mentor_growth_deltas")]
    public Dictionary<string, StatBlock> CumulativeMentorGrowthDeltas { get; set; } = new(StringComparer.Ordinal);

    public static Dictionary<string, int> CreateDefaultFeatCounters()
    {
        var counters = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string metric in CanonicalFeatMetrics.AllList)
        {
            counters[metric] = 0;
        }
        return counters;
    }

    public void EnsureCollectionsNormalized()
    {
        UnlockedMentorIds = NormalizeStringSet(UnlockedMentorIds);
        FeatCounters = NormalizeStringDictionary(FeatCounters);
        CompletedFeatIds = NormalizeStringSet(CompletedFeatIds);
        UnlockedMentorSkillIds = NormalizeStringSet(UnlockedMentorSkillIds);
        UniqueFusionsTriggered = NormalizeStringSet(UniqueFusionsTriggered);
        UniqueMealsCooked = NormalizeStringSet(UniqueMealsCooked);

        var normalizedDeltas = new Dictionary<string, StatBlock>(StringComparer.Ordinal);
        if (CumulativeMentorGrowthDeltas is not null)
        {
            foreach (KeyValuePair<string, StatBlock> kvp in CumulativeMentorGrowthDeltas)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Key))
                {
                    normalizedDeltas[kvp.Key] = kvp.Value ?? StatBlock.Zero;
                }
            }
        }

        CumulativeMentorGrowthDeltas = normalizedDeltas;
    }

    public void EnsureCanonicalMetrics()
    {
        EnsureCollectionsNormalized();

        foreach (string metric in CanonicalFeatMetrics.AllList)
        {
            FeatCounters.TryAdd(metric, 0);
        }
    }

    public int GetMetric(string metric) =>
        FeatCounters.TryGetValue(metric, out int val) ? val : 0;

    public int IncrementMetric(string metric, int delta = 1)
    {
        int next = GetMetric(metric) + delta;
        FeatCounters[metric] = next;
        return next;
    }

    public int SetMaxMetric(string metric, int candidateValue)
    {
        int current = GetMetric(metric);
        int next = Math.Max(current, candidateValue);
        FeatCounters[metric] = next;
        return next;
    }

    public StatBlock GetCumulativeDelta(string heroId) =>
        CumulativeMentorGrowthDeltas.TryGetValue(heroId, out StatBlock? delta) && delta is not null
            ? delta
            : StatBlock.Zero;

    internal static HashSet<string> NormalizeStringSet(HashSet<string>? source)
    {
        var normalized = new HashSet<string>(StringComparer.Ordinal);
        if (source is not null)
        {
            foreach (string item in source)
            {
                if (!string.IsNullOrWhiteSpace(item))
                {
                    normalized.Add(item);
                }
            }
        }

        return normalized;
    }

    internal static Dictionary<string, T> NormalizeStringDictionary<T>(Dictionary<string, T>? source)
    {
        var normalized = new Dictionary<string, T>(StringComparer.Ordinal);
        if (source is not null)
        {
            foreach (KeyValuePair<string, T> kvp in source)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Key))
                {
                    normalized[kvp.Key] = kvp.Value;
                }
            }
        }

        return normalized;
    }

    internal static Dictionary<string, string> NormalizeNonNullStringDictionary(Dictionary<string, string>? source)
    {
        var normalized = new Dictionary<string, string>(StringComparer.Ordinal);
        if (source is not null)
        {
            foreach (KeyValuePair<string, string> kvp in source)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Key) && kvp.Value is not null)
                {
                    normalized[kvp.Key] = kvp.Value;
                }
            }
        }

        return normalized;
    }
}

/// <summary>
/// Harmonious pro-harem romance (Lyra/Brenna/Juno/Nyssa) and loyal bro-bond (Torin) state.
/// </summary>
public sealed class BondState
{
    public const int BondRank2XpThreshold = 25;
    public const int MaxBattleBondXpPerFight = 15;

    [JsonPropertyName("affinity_scores")]
    public Dictionary<string, int> AffinityScores { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("bond_ranks")]
    public Dictionary<string, int> BondRanks { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("seen_vignette_ids")]
    public HashSet<string> SeenVignetteIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("romance_milestone_flags")]
    public HashSet<string> RomanceMilestoneFlags { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("bro_bond_milestone_flags")]
    public HashSet<string> BroBondMilestoneFlags { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("battle_bond_xp_earned_this_fight")]
    public Dictionary<string, int> BattleBondXpEarnedThisFight { get; set; } = new(StringComparer.Ordinal);

    public void EnsureCollectionsNormalized()
    {
        AffinityScores = MentorProgressState.NormalizeStringDictionary(AffinityScores);
        BondRanks = MentorProgressState.NormalizeStringDictionary(BondRanks);
        SeenVignetteIds = MentorProgressState.NormalizeStringSet(SeenVignetteIds);
        RomanceMilestoneFlags = MentorProgressState.NormalizeStringSet(RomanceMilestoneFlags);
        BroBondMilestoneFlags = MentorProgressState.NormalizeStringSet(BroBondMilestoneFlags);
        BattleBondXpEarnedThisFight = MentorProgressState.NormalizeStringDictionary(BattleBondXpEarnedThisFight);
    }

    public int GetAffinityScore(string heroId) =>
        AffinityScores.TryGetValue(heroId, out int score) ? score : 0;

    public int GetBondRank(string heroId) =>
        BondRanks.TryGetValue(heroId, out int rank) ? Math.Max(1, rank) : 1;
}

/// <summary>
/// Rhythm-tactile fishing gear, caught species log, 6-box Angler Stamp Card, and barter state (§9.1).
/// </summary>
public sealed class FishingState
{
    public const int MaxStampCardBoxes = 6;

    [JsonPropertyName("equipped_rod_id")]
    public string EquippedRodId { get; set; } = "rod_willow_caster";

    [JsonPropertyName("equipped_lure_id")]
    public string EquippedLureId { get; set; } = "lure_topwater_popper";

    [JsonPropertyName("unlocked_rod_ids")]
    public HashSet<string> UnlockedRodIds { get; set; } = new(StringComparer.Ordinal) { "rod_willow_caster" };

    [JsonPropertyName("caught_species_ids")]
    public HashSet<string> CaughtSpeciesIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("species_catch_counts")]
    public Dictionary<string, int> SpeciesCatchCounts { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Completed boxes on Kipp's 6-box Angler Stamp Card [0..6].
    /// </summary>
    [JsonPropertyName("stamp_card_boxes")]
    public int StampCardBoxes { get; set; }

    [JsonPropertyName("claimed_stamp_milestones")]
    public HashSet<int> ClaimedStampMilestones { get; set; } = [];

    [JsonPropertyName("barter_points_balance")]
    public int BarterPointsBalance { get; set; }

    [JsonPropertyName("total_barter_points_spent")]
    public int TotalBarterPointsSpent { get; set; }

    [JsonPropertyName("total_catches")]
    public int TotalCatches { get; set; }

    public void EnsureCollectionsNormalized()
    {
        EquippedRodId ??= "rod_willow_caster";
        EquippedLureId ??= "lure_topwater_popper";
        UnlockedRodIds = UnlockedRodIds is null
            ? new HashSet<string>(StringComparer.Ordinal) { "rod_willow_caster" }
            : MentorProgressState.NormalizeStringSet(UnlockedRodIds);
        CaughtSpeciesIds = MentorProgressState.NormalizeStringSet(CaughtSpeciesIds);
        SpeciesCatchCounts = MentorProgressState.NormalizeStringDictionary(SpeciesCatchCounts);
        ClaimedStampMilestones = ClaimedStampMilestones is null
            ? []
            : new HashSet<int>(ClaimedStampMilestones);
    }
}

/// <summary>
/// Hearthward Haven battle-tick progression, 4 plot levels &amp; build queues, 4 resident assignments, and Arena state (§9.3).
/// </summary>
public sealed class HavenState
{
    [JsonPropertyName("total_battle_ticks")]
    public int TotalBattleTicks { get; set; }

    [JsonPropertyName("plot_levels")]
    public Dictionary<string, int> PlotLevels { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("plot_upgrade_ticks_remaining")]
    public Dictionary<string, int> PlotUpgradeTicksRemaining { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("plot_upgrade_in_progress")]
    public Dictionary<string, bool> PlotUpgradeInProgress { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Map of <c>resident_id -&gt; plot_id</c> for the 4 freely reassignable residents.
    /// </summary>
    [JsonPropertyName("resident_assignments")]
    public Dictionary<string, string> ResidentAssignments { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("cleared_arena_challenge_ids")]
    public HashSet<string> ClearedArenaChallengeIds { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Active Practice Golem configuration (<c>"neutral"</c>, <c>"flat_barrier_100"</c>, <c>"disrupt_test"</c>).
    /// </summary>
    [JsonPropertyName("practice_golem_mode")]
    public string PracticeGolemMode { get; set; } = "neutral";

    public void EnsureCollectionsNormalized()
    {
        PlotLevels = MentorProgressState.NormalizeStringDictionary(PlotLevels);
        PlotUpgradeTicksRemaining = MentorProgressState.NormalizeStringDictionary(PlotUpgradeTicksRemaining);
        PlotUpgradeInProgress = MentorProgressState.NormalizeStringDictionary(PlotUpgradeInProgress);
        ResidentAssignments = MentorProgressState.NormalizeNonNullStringDictionary(ResidentAssignments);
        ClearedArenaChallengeIds = MentorProgressState.NormalizeStringSet(ClearedArenaChallengeIds);
        PracticeGolemMode ??= "neutral";
    }

    public int GetPlotLevel(string plotId) =>
        PlotLevels.TryGetValue(plotId, out int level) ? level : 1;
}

/// <summary>
/// Persistent vertical-slice exploration, obstacle/pack/forage/shrine flags, moral choice, NG+ vault, and UX state.
/// </summary>
public sealed class WorldSliceState
{
    [JsonPropertyName("cleared_obstacle_ids")]
    public HashSet<string> ClearedObstacleIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("defeated_pack_ids")]
    public HashSet<string> DefeatedPackIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("respawn_pack_ids")]
    public HashSet<string> RespawnPackIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("looted_shrine_ids")]
    public HashSet<string> LootedShrineIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("looted_forage_node_ids")]
    public HashSet<string> LootedForageNodeIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("selected_moral_choice_id")]
    public string? SelectedMoralChoiceId { get; set; }

    [JsonPropertyName("moral_choices_by_node")]
    public Dictionary<string, string> MoralChoicesByNode { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("claimed_moral_choice_bond_node_ids")]
    public HashSet<string> ClaimedMoralChoiceBondNodeIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("claimed_moral_choice_rewards_by_node")]
    public Dictionary<string, string> ClaimedMoralChoiceRewardsByNode { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("ending_flags")]
    public HashSet<string> EndingFlags { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("ng_plus_vault_unlocked")]
    public bool NgPlusVaultUnlocked { get; set; }

    [JsonPropertyName("ng_plus_vault_viewed")]
    public bool NgPlusVaultViewed { get; set; }

    /// <summary>
    /// Combat playback speed multiplier (<c>1</c>, <c>2</c>, or <c>4</c>).
    /// </summary>
    [JsonPropertyName("combat_speed_multiplier")]
    public int CombatSpeedMultiplier { get; set; } = 1;

    [JsonPropertyName("visited_zone_ids")]
    public HashSet<string> VisitedZoneIds { get; set; } = new(StringComparer.Ordinal) { "zone_pastoral_valley" };

    [JsonPropertyName("triggered_banter_ids")]
    public HashSet<string> TriggeredBanterIds { get; set; } = new(StringComparer.Ordinal);

    public void EnsureCollectionsNormalized()
    {
        ClearedObstacleIds = MentorProgressState.NormalizeStringSet(ClearedObstacleIds);
        DefeatedPackIds = MentorProgressState.NormalizeStringSet(DefeatedPackIds);
        RespawnPackIds = MentorProgressState.NormalizeStringSet(RespawnPackIds);
        LootedShrineIds = MentorProgressState.NormalizeStringSet(LootedShrineIds);
        LootedForageNodeIds = MentorProgressState.NormalizeStringSet(LootedForageNodeIds);
        MoralChoicesByNode = MentorProgressState.NormalizeNonNullStringDictionary(MoralChoicesByNode);
        ClaimedMoralChoiceBondNodeIds = MentorProgressState.NormalizeStringSet(ClaimedMoralChoiceBondNodeIds);
        ClaimedMoralChoiceRewardsByNode = MentorProgressState.NormalizeNonNullStringDictionary(ClaimedMoralChoiceRewardsByNode);
        EndingFlags = MentorProgressState.NormalizeStringSet(EndingFlags);
        VisitedZoneIds = VisitedZoneIds is null
            ? new HashSet<string>(StringComparer.Ordinal) { "zone_pastoral_valley" }
            : MentorProgressState.NormalizeStringSet(VisitedZoneIds);
        TriggeredBanterIds = MentorProgressState.NormalizeStringSet(TriggeredBanterIds);
    }
}

/// <summary>
/// Persistent story-campaign onboarding state tracking active start mode, story stage,
/// completed story beats, unlocked mechanic flags, unlocked zones, and active objective.
/// Defaults to <see cref="GameStartMode.VerticalSliceSandbox"/> for legacy v1 save compatibility.
/// </summary>
public sealed class ProgressionState
{
    [JsonPropertyName("start_mode")]
    public GameStartMode StartMode { get; set; } = GameStartMode.VerticalSliceSandbox;

    [JsonPropertyName("current_story_stage")]
    public int CurrentStoryStage { get; set; } = 5;

    [JsonPropertyName("completed_story_beat_ids")]
    public HashSet<string> CompletedStoryBeatIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("unlocked_feature_flags")]
    public HashSet<string> UnlockedFeatureFlags { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("unlocked_zone_ids")]
    public HashSet<string> UnlockedZoneIds { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("active_objective_beat_id")]
    public string? ActiveObjectiveBeatId { get; set; }

    [JsonPropertyName("current_objective_text")]
    public string? CurrentObjectiveText { get; set; }

    public void EnsureCollectionsNormalized()
    {
        CompletedStoryBeatIds = CompletedStoryBeatIds is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(CompletedStoryBeatIds.Where(s => !string.IsNullOrWhiteSpace(s)), StringComparer.Ordinal);

        UnlockedFeatureFlags = UnlockedFeatureFlags is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(UnlockedFeatureFlags.Where(s => !string.IsNullOrWhiteSpace(s)), StringComparer.Ordinal);

        UnlockedZoneIds = UnlockedZoneIds is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(UnlockedZoneIds.Where(s => !string.IsNullOrWhiteSpace(s)), StringComparer.Ordinal);
    }

    public bool HasFeature(string featureFlag)
    {
        if (string.IsNullOrWhiteSpace(featureFlag))
        {
            return false;
        }

        return StartMode == GameStartMode.VerticalSliceSandbox ||
               (UnlockedFeatureFlags is not null && UnlockedFeatureFlags.Contains(featureFlag));
    }

    public bool IsZoneUnlocked(string zoneId)
    {
        if (string.IsNullOrWhiteSpace(zoneId))
        {
            return false;
        }

        return StartMode == GameStartMode.VerticalSliceSandbox ||
               (UnlockedZoneIds is not null && UnlockedZoneIds.Contains(zoneId));
    }

    public bool IsBeatCompleted(string beatId)
    {
        return !string.IsNullOrWhiteSpace(beatId) &&
               CompletedStoryBeatIds is not null &&
               CompletedStoryBeatIds.Contains(beatId);
    }
}
