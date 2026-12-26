using System.Text.Json;
using System.Text.Json.Serialization;
using Dracokith.Core.Data;
using Dracokith.Core.Progression;
using Dracokith.Core.Rng;

namespace Dracokith.Core.Models;

/// <summary>
/// Root persistent game state model — 100% round-trip serializable to/from JSON
/// for instant F1 Playtest Snapshots and Anywhere Quick-Save / Auto-Save.
/// </summary>
public sealed class GameState
{
    private static readonly JsonSerializerOptions IndentedJsonOptions = BalanceDataLoader.CreateJsonOptions(writeIndented: true);
    private static readonly JsonSerializerOptions CompactJsonOptions = BalanceDataLoader.CreateJsonOptions(writeIndented: false);

    [JsonPropertyName("save_schema_version")]
    public int SaveSchemaVersion { get; set; } = 1;

    [JsonPropertyName("difficulty_preset")]
    public DifficultyPreset DifficultyPreset { get; set; } = DifficultyPreset.Normal;

    [JsonPropertyName("is_ng_plus")]
    public bool IsNgPlus { get; set; }

    /// <summary>
    /// Serialized 64-bit internal state of <see cref="SplitMix64Rng"/> for deterministic save/resume.
    /// </summary>
    [JsonPropertyName("rng_state")]
    public ulong RngState { get; set; } = SplitMix64Rng.DefaultSeed;

    /// <summary>
    /// F1 Playtest Overlay flag locking RNG to <see cref="NeutralDeterministicRng"/> (0.5).
    /// </summary>
    [JsonPropertyName("use_neutral_rng")]
    public bool UseNeutralRng { get; set; }

    /// <summary>
    /// F1 Playtest Overlay flag enabling detailed formula breakdown logs.
    /// </summary>
    [JsonPropertyName("show_exact_math_log")]
    public bool ShowExactMathLog { get; set; }

    [JsonPropertyName("zenny")]
    public int Zenny { get; set; } = 250;

    [JsonPropertyName("party_xp_bank")]
    public int PartyXpBank { get; set; }

    [JsonPropertyName("active_zone_id")]
    public string ActiveZoneId { get; set; } = "zone_pastoral_valley";

    [JsonPropertyName("active_field_leader_index")]
    public int ActiveFieldLeaderIndex { get; set; }

    [JsonPropertyName("player_position")]
    public Vec3 PlayerPosition { get; set; } = Vec3.Zero;

    [JsonPropertyName("party")]
    public PartyState Party { get; set; } = new();

    [JsonPropertyName("mentors")]
    public MentorProgressState Mentors { get; set; } = new();

    [JsonPropertyName("bonds")]
    public BondState Bonds { get; set; } = new();

    [JsonPropertyName("fishing")]
    public FishingState Fishing { get; set; } = new();

    [JsonPropertyName("haven")]
    public HavenState Haven { get; set; } = new();

    [JsonPropertyName("world_slice")]
    public WorldSliceState WorldSlice { get; set; } = new();

    [JsonPropertyName("progression")]
    public ProgressionState Progression { get; set; } = new();

    [JsonPropertyName("telemetry")]
    public TelemetryLog Telemetry { get; set; } = new();

    [JsonPropertyName("ironbound_grade")]
    public string? IronboundGrade { get; set; }

    [JsonPropertyName("ironbound_collapses")]
    public int IronboundCollapses { get; set; }

    [JsonPropertyName("play_time_seconds")]
    public double PlayTimeSeconds { get; set; }

    /// <summary>
    /// Creates a deterministic, fully populated Level-10 Vertical Slice starting <see cref="GameState"/>
    /// initialized directly from the loaded <see cref="BalanceDatabase"/>.
    /// </summary>
    public static GameState CreateVerticalSliceDefault(
        BalanceDatabase db,
        DifficultyPreset difficulty = DifficultyPreset.Normal,
        ulong rngSeed = SplitMix64Rng.DefaultSeed,
        bool isNgPlus = false)
    {
        ArgumentNullException.ThrowIfNull(db);

        var state = new GameState
        {
            DifficultyPreset = difficulty,
            IsNgPlus = isNgPlus,
            RngState = rngSeed,
            Zenny = 250,
            PartyXpBank = 0,
            ActiveZoneId = "zone_pastoral_valley",
            ActiveFieldLeaderIndex = 0,
            PlayerPosition = Vec3.Zero
        };

        state.WorldSlice.NgPlusVaultUnlocked = isNgPlus;

        // Order heroes by starting_slot (0..5) so FrontIndices=[0,1,2] and BackIndices=[3,4,5] match spec.
        List<HeroDefinition> orderedHeroes = db.Heroes.Values
            .OrderBy(h => h.StartingSlot)
            .ThenBy(h => h.Id, StringComparer.Ordinal)
            .ToList();

        for (int i = 0; i < orderedHeroes.Count; i++)
        {
            HeroDefinition def = orderedHeroes[i];
            int equipHpBonus = 0;
            if (!string.IsNullOrWhiteSpace(def.DefaultEquipment.WeaponId) &&
                db.Equipment.TryGetValue(def.DefaultEquipment.WeaponId, out EquipmentDefinition? wpn))
            {
                equipHpBonus += wpn.StatBonuses.Hp;
            }

            if (!string.IsNullOrWhiteSpace(def.DefaultEquipment.ArmorId) &&
                db.Equipment.TryGetValue(def.DefaultEquipment.ArmorId, out EquipmentDefinition? arm))
            {
                equipHpBonus += arm.StatBonuses.Hp;
            }

            if (!string.IsNullOrWhiteSpace(def.DefaultEquipment.AccessoryId) &&
                db.Equipment.TryGetValue(def.DefaultEquipment.AccessoryId, out EquipmentDefinition? acc))
            {
                equipHpBonus += acc.StatBonuses.Hp;
            }

            var heroState = new HeroRuntimeState
            {
                HeroId = def.Id,
                Level = 10,
                Exp = 0,
                CurrentHp = Math.Max(1, def.SliceLv10Stats.Hp + equipHpBonus),
                CurrentAp = def.SliceLv10Stats.Ap,
                ExhaustionStacks = 0,
                HasDrained = false,
                ActiveMentorId = null,
                MentorHistory = [new MentorLevelSegment { MentorId = null, Levels = 9 }]
            };

            state.Party.Heroes.Add(heroState);
            state.Party.EquippedWeapons[def.Id] = def.DefaultEquipment.WeaponId;
            state.Party.EquippedArmor[def.Id] = def.DefaultEquipment.ArmorId;
            state.Party.EquippedAccessories[def.Id] = def.DefaultEquipment.AccessoryId;
            state.Mentors.CumulativeMentorGrowthDeltas[def.Id] = StatBlock.Zero;

            if (def.Romanceable || def.BroBond)
            {
                state.Bonds.AffinityScores[def.Id] = 0;
                state.Bonds.BondRanks[def.Id] = 1;
            }
        }

        state.Party.EnsureSlotArraysNormalized();

        // Default unlocked Aspect Loom entries
        foreach (ChassisDefinition chassis in db.Chassis.Values)
        {
            if (chassis.UnlockedByDefault)
            {
                state.Party.UnlockedAspectIds.Add(chassis.Id);
            }
        }

        foreach (AffinityDefinition affinity in db.Affinities.Values)
        {
            if (affinity.UnlockedByDefault)
            {
                state.Party.UnlockedAspectIds.Add(affinity.Id);
            }
        }

        foreach (CatalystDefinition catalyst in db.Catalysts.Values)
        {
            if (catalyst.UnlockedByDefault)
            {
                state.Party.UnlockedAspectIds.Add(catalyst.Id);
            }
        }

        // Default unlocked Mentors (if any are marked unlocked_by_default)
        state.Mentors.EnsureCanonicalMetrics();
        foreach (MentorDefinition mentor in db.Mentors.Values)
        {
            if (mentor.UnlockedByDefault)
            {
                state.Mentors.UnlockedMentorIds.Add(mentor.Id);
            }
        }

        InitializeSharedWorldDefaults(state, db);

        state.Progression.StartMode = GameStartMode.VerticalSliceSandbox;
        state.Progression.CurrentStoryStage = db.OrderedStoryBeats.Count > 0
            ? db.OrderedStoryBeats[^1].StageIndex
            : 5;
        for (int i = 0; i < CanonicalFeatureFlags.AllList.Count; i++)
        {
            state.Progression.UnlockedFeatureFlags.Add(CanonicalFeatureFlags.AllList[i]);
        }

        foreach (string zoneId in db.Zones.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            state.Progression.UnlockedZoneIds.Add(zoneId);
        }

        state.Progression.ActiveObjectiveBeatId = null;
        state.Progression.CurrentObjectiveText = "All 6 heroes and Sunspire Reach zones are unlocked. Explore Alderbrook Vale, Hearthward Haven, and the Sunken Reliquary of Veyl freely.";

        return state;
    }

    /// <summary>
    /// Creates a deterministic Stage-0 organic <see cref="GameStartMode.StoryCampaign"/> starting
    /// <see cref="GameState"/> with Solo Lv-10 Kael in Front Slot 0, Beat-0 combat flags pre-seeded,
    /// zero Aspects/Mentors/Bonds unlocked, and <c>beat_00_valley_arrival</c> queued as the initial beat.
    /// </summary>
    public static GameState CreateStoryCampaignStart(
        BalanceDatabase db,
        DifficultyPreset difficulty = DifficultyPreset.Normal,
        ulong rngSeed = SplitMix64Rng.DefaultSeed,
        bool isNgPlus = false)
    {
        ArgumentNullException.ThrowIfNull(db);

        var state = new GameState
        {
            DifficultyPreset = difficulty,
            IsNgPlus = isNgPlus,
            RngState = rngSeed,
            Zenny = 250,
            PartyXpBank = 0,
            ActiveZoneId = "zone_pastoral_valley",
            ActiveFieldLeaderIndex = 0,
            PlayerPosition = Vec3.Zero
        };

        state.WorldSlice.NgPlusVaultUnlocked = isNgPlus;
        state.Mentors.EnsureCanonicalMetrics();

        state.Progression = new ProgressionState
        {
            StartMode = GameStartMode.StoryCampaign,
            CurrentStoryStage = 0,
            ActiveObjectiveBeatId = db.StoryBeats.ContainsKey("beat_00_valley_arrival")
                ? "beat_00_valley_arrival"
                : (db.OrderedStoryBeats.Count > 0 ? db.OrderedStoryBeats[0].Id : null),
            CurrentObjectiveText = db.StoryBeats.TryGetValue("beat_00_valley_arrival", out StoryBeatDefinition? beat0)
                ? beat0.NextObjectiveText
                : "Follow Alderbrook Ridge east past the thorn-choked trail and help Torin fend off the valley scout."
        };
        state.Progression.UnlockedFeatureFlags.Add(CanonicalFeatureFlags.BasicCombat);
        state.Progression.UnlockedFeatureFlags.Add(CanonicalFeatureFlags.HeroSkills);
        state.Progression.UnlockedZoneIds.Add("zone_pastoral_valley");

        string starterHeroId = db.Heroes.ContainsKey("hero_kael")
            ? "hero_kael"
            : db.Heroes.Values
                .OrderBy(h => h.StartingSlot)
                .ThenBy(h => h.Id, StringComparer.Ordinal)
                .First().Id;

        StoryProgressionEngine.RecruitHero(state, db, starterHeroId, levelOverride: 10);
        state.Party.EnsureSlotArraysNormalized();

        InitializeSharedWorldDefaults(state, db);

        return state;
    }

    private static void InitializeSharedWorldDefaults(GameState state, BalanceDatabase db)
    {
        // Default Fishing Rods & starter Lures
        state.Fishing.UnlockedRodIds.Clear();
        foreach (FishingRodDefinition rod in db.FishingRods.Values)
        {
            if (rod.UnlockedByDefault)
            {
                state.Fishing.UnlockedRodIds.Add(rod.Id);
            }
        }

        if (db.FishingRods.ContainsKey("rod_willow_caster"))
        {
            state.Fishing.EquippedRodId = "rod_willow_caster";
            state.Fishing.UnlockedRodIds.Add("rod_willow_caster");
        }

        foreach (FishingLureDefinition lure in db.FishingLures.Values)
        {
            if (lure.UnlockedByDefault)
            {
                state.Party.AddItem(lure.Id, 1);
            }
        }

        if (db.FishingLures.ContainsKey("lure_topwater_popper"))
        {
            state.Fishing.EquippedLureId = "lure_topwater_popper";
            if (state.Party.GetItemCount("lure_topwater_popper") == 0)
            {
                state.Party.AddItem("lure_topwater_popper", 1);
            }
        }
        else if (db.FishingLures.Values.FirstOrDefault(l => l.UnlockedByDefault) is { } firstLure)
        {
            state.Fishing.EquippedLureId = firstLure.Id;
        }

        // Starter consumables
        if (db.Consumables.ContainsKey("consumable_herb_salve"))
        {
            state.Party.AddItem("consumable_herb_salve", 3);
        }

        if (db.Consumables.ContainsKey("consumable_ether_tonic"))
        {
            state.Party.AddItem("consumable_ether_tonic", 2);
        }

        // Default Haven plots and resident assignments
        foreach (HavenPlotDefinition plot in db.HavenPlots.Values)
        {
            state.Haven.PlotLevels[plot.Id] = plot.StartingTier;
            state.Haven.PlotUpgradeTicksRemaining[plot.Id] = 0;
            state.Haven.PlotUpgradeInProgress[plot.Id] = false;
        }

        foreach (HavenResidentDefinition resident in db.HavenResidents.Values)
        {
            if (!string.IsNullOrWhiteSpace(resident.DefaultPlotId))
            {
                state.Haven.ResidentAssignments[resident.Id] = resident.DefaultPlotId;
            }
        }
    }

    /// <summary>
    /// Serializes this <see cref="GameState"/> to deterministic JSON for Quick-Save or F1 Snapshots.
    /// </summary>
    public string ToJson(bool indented = true) =>
        JsonSerializer.Serialize(this, indented ? IndentedJsonOptions : CompactJsonOptions);

    /// <summary>
    /// Deserializes a <see cref="GameState"/> snapshot from JSON and ensures canonical metric keys,
    /// progression state, and normalized 3+3 slot arrays exist.
    /// </summary>
    public static GameState FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new ArgumentException("Save snapshot JSON cannot be empty.", nameof(json));
        }

        GameState? state = JsonSerializer.Deserialize<GameState>(json, CompactJsonOptions)
            ?? throw new JsonException("Deserialized GameState was null.");

        state.ActiveZoneId = string.IsNullOrWhiteSpace(state.ActiveZoneId)
            ? "zone_pastoral_valley"
            : state.ActiveZoneId;
        state.Party ??= new PartyState();
        state.Mentors ??= new MentorProgressState();
        state.Bonds ??= new BondState();
        state.Fishing ??= new FishingState();
        state.Haven ??= new HavenState();
        state.WorldSlice ??= new WorldSliceState();
        state.Telemetry ??= new TelemetryLog();
        state.Progression ??= new ProgressionState();

        state.Party.EnsureCollectionsNormalized();
        state.Mentors.EnsureCollectionsNormalized();
        state.Bonds.EnsureCollectionsNormalized();
        state.Fishing.EnsureCollectionsNormalized();
        state.Haven.EnsureCollectionsNormalized();
        state.WorldSlice.EnsureCollectionsNormalized();
        state.Progression.EnsureCollectionsNormalized();
        state.Telemetry.EnsureCollectionsNormalized();

        state.Party.EnsureSlotArraysNormalized();
        state.Mentors.EnsureCanonicalMetrics();
        state.ActiveFieldLeaderIndex = state.Party.Heroes.Count > 0
            ? Math.Clamp(state.ActiveFieldLeaderIndex, 0, state.Party.Heroes.Count - 1)
            : 0;
        return state;
    }

    /// <summary>
    /// Produces a complete deep copy via JSON round-trip (useful for F1 Playtest Snapshot restore points).
    /// </summary>
    public GameState DeepClone() => FromJson(ToJson(indented: false));
}
