namespace Dracokith.Core.Models;

/// <summary>
/// Canonical string constants and bidirectional enum mappings for all 19 statuses in §3.4.
/// </summary>
public static class CanonicalStatusIds
{
    public const string BuffMight = "buff_might";
    public const string BuffAegis = "buff_aegis";
    public const string BuffHaste = "buff_haste";
    public const string BuffFocus = "buff_focus";
    public const string BuffWard100 = "buff_ward_100";
    public const string BuffBarrier50 = "buff_barrier_50";
    public const string BuffBarrier35 = "buff_barrier_35";
    public const string BuffTaunt = "buff_taunt";
    public const string BuffBastionCounter = "buff_bastion_counter";
    public const string StatusTethered = "status_tethered";
    public const string StatusRattled = "status_rattled";
    public const string StatusDrained = "status_drained";
    public const string StatusDisrupted = "status_disrupted";
    public const string DebuffWeaken = "debuff_weaken";
    public const string DebuffSunder = "debuff_sunder";
    public const string DebuffSlow = "debuff_slow";
    public const string DebuffBlind = "debuff_blind";
    public const string DotBurn = "dot_burn";
    public const string DotPoison = "dot_poison";

    private static readonly Dictionary<string, StatusId> ById = new(StringComparer.Ordinal)
    {
        [BuffMight] = StatusId.BuffMight,
        [BuffAegis] = StatusId.BuffAegis,
        [BuffHaste] = StatusId.BuffHaste,
        [BuffFocus] = StatusId.BuffFocus,
        [BuffWard100] = StatusId.BuffWard100,
        [BuffBarrier50] = StatusId.BuffBarrier50,
        [BuffBarrier35] = StatusId.BuffBarrier35,
        [BuffTaunt] = StatusId.BuffTaunt,
        [BuffBastionCounter] = StatusId.BuffBastionCounter,
        [StatusTethered] = StatusId.StatusTethered,
        [StatusRattled] = StatusId.StatusRattled,
        [StatusDrained] = StatusId.StatusDrained,
        [StatusDisrupted] = StatusId.StatusDisrupted,
        [DebuffWeaken] = StatusId.DebuffWeaken,
        [DebuffSunder] = StatusId.DebuffSunder,
        [DebuffSlow] = StatusId.DebuffSlow,
        [DebuffBlind] = StatusId.DebuffBlind,
        [DotBurn] = StatusId.DotBurn,
        [DotPoison] = StatusId.DotPoison
    };

    private static readonly Dictionary<StatusId, string> ToIdMap = ById.ToDictionary(kvp => kvp.Value, kvp => kvp.Key);

    public static IReadOnlySet<string> All { get; } = new HashSet<string>(ById.Keys, StringComparer.Ordinal);

    public static bool TryParse(string? id, out StatusId status)
    {
        if (id is not null && ById.TryGetValue(id, out status))
        {
            return true;
        }

        status = default;
        return false;
    }

    public static string ToId(StatusId status) => ToIdMap[status];

    public static StatusCategory GetCategory(StatusId status) => status switch
    {
        StatusId.BuffMight or StatusId.BuffAegis or StatusId.BuffHaste or StatusId.BuffFocus or StatusId.BuffTaunt => StatusCategory.Buff,
        StatusId.BuffWard100 or StatusId.BuffBarrier50 or StatusId.BuffBarrier35 => StatusCategory.Barrier,
        StatusId.BuffBastionCounter => StatusCategory.Stance,
        StatusId.StatusTethered or StatusId.StatusDisrupted => StatusCategory.Status,
        StatusId.StatusRattled or StatusId.StatusDrained => StatusCategory.Penalty,
        StatusId.DebuffWeaken or StatusId.DebuffSunder or StatusId.DebuffSlow or StatusId.DebuffBlind => StatusCategory.Debuff,
        StatusId.DotBurn or StatusId.DotPoison => StatusCategory.DoT,
        _ => StatusCategory.Status
    };

    public static double GetBarrierPct(StatusId status) => status switch
    {
        StatusId.BuffWard100 => 1.00,
        StatusId.BuffBarrier50 => 0.50,
        StatusId.BuffBarrier35 => 0.35,
        _ => 0.00
    };

    public static bool IsCleansableDebuffOrDot(StatusId status) => status is
        StatusId.DebuffWeaken or
        StatusId.DebuffSunder or
        StatusId.DebuffSlow or
        StatusId.DebuffBlind or
        StatusId.DotBurn or
        StatusId.DotPoison;

    public static bool IsBroadcastable(StatusId status) => status is
        StatusId.BuffMight or
        StatusId.BuffAegis or
        StatusId.BuffHaste or
        StatusId.BuffFocus or
        StatusId.BuffWard100;
}

/// <summary>
/// Canonical string constants and mappings for the 5 free-swap formations (§2.3).
/// </summary>
public static class CanonicalFormationIds
{
    public const string Standard = "formation_standard";
    public const string Vanguard = "formation_vanguard";
    public const string Bulwark = "formation_bulwark";
    public const string Relay = "formation_relay";
    public const string Sanctum = "formation_sanctum";

    public static string ToId(FormationType formation) => formation switch
    {
        FormationType.Standard => Standard,
        FormationType.Vanguard => Vanguard,
        FormationType.Bulwark => Bulwark,
        FormationType.Relay => Relay,
        FormationType.Sanctum => Sanctum,
        _ => throw new ArgumentOutOfRangeException(nameof(formation), formation, null)
    };

    public static bool TryParse(string? id, out FormationType formation)
    {
        switch (id)
        {
            case Standard or "standard":
                formation = FormationType.Standard;
                return true;
            case Vanguard or "vanguard":
                formation = FormationType.Vanguard;
                return true;
            case Bulwark or "bulwark":
                formation = FormationType.Bulwark;
                return true;
            case Relay or "relay":
                formation = FormationType.Relay;
                return true;
            case Sanctum or "sanctum":
                formation = FormationType.Sanctum;
                return true;
            default:
                formation = default;
                return false;
        }
    }
}

/// <summary>
/// Canonical string constants and mappings for the 4 difficulty presets (§1.4).
/// </summary>
public static class CanonicalDifficultyIds
{
    public const string Story = "difficulty_story";
    public const string Normal = "difficulty_normal";
    public const string Hard = "difficulty_hard";
    public const string Ironbound = "difficulty_ironbound";

    public static IReadOnlyList<string> All { get; } = [Story, Normal, Hard, Ironbound];

    public static string ToId(DifficultyPreset preset) => preset switch
    {
        DifficultyPreset.Story => Story,
        DifficultyPreset.Normal => Normal,
        DifficultyPreset.Hard => Hard,
        DifficultyPreset.Ironbound => Ironbound,
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, null)
    };

    public static bool TryParse(string? id, out DifficultyPreset preset)
    {
        switch (id)
        {
            case Story or "story":
                preset = DifficultyPreset.Story;
                return true;
            case Normal or "normal":
                preset = DifficultyPreset.Normal;
                return true;
            case Hard or "hard":
                preset = DifficultyPreset.Hard;
                return true;
            case Ironbound or "ironbound":
                preset = DifficultyPreset.Ironbound;
                return true;
            default:
                preset = default;
                return false;
        }
    }
}

/// <summary>
/// Canonical string constants and mappings for the 6 hero field verbs.
/// </summary>
public static class CanonicalFieldVerbIds
{
    public const string BladeSlash = "verb_blade_slash";
    public const string UpdraftGlide = "verb_updraft_glide";
    public const string PickLock = "verb_pick_lock";
    public const string HeavyPush = "verb_heavy_push";
    public const string TrickShot = "verb_trick_shot";
    public const string AquaticDive = "verb_aquatic_dive";

    public static IReadOnlySet<string> All { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        BladeSlash, UpdraftGlide, PickLock, HeavyPush, TrickShot, AquaticDive
    };

    public static string ToId(FieldVerbType verb) => verb switch
    {
        FieldVerbType.BladeSlash => BladeSlash,
        FieldVerbType.UpdraftGlide => UpdraftGlide,
        FieldVerbType.PickLock => PickLock,
        FieldVerbType.HeavyPush => HeavyPush,
        FieldVerbType.TrickShot => TrickShot,
        FieldVerbType.AquaticDive => AquaticDive,
        _ => throw new ArgumentOutOfRangeException(nameof(verb), verb, null)
    };

    public static bool TryParse(string? id, out FieldVerbType verb)
    {
        switch (id)
        {
            case BladeSlash or "blade_slash":
                verb = FieldVerbType.BladeSlash;
                return true;
            case UpdraftGlide or "updraft_glide":
                verb = FieldVerbType.UpdraftGlide;
                return true;
            case PickLock or "pick_lock":
                verb = FieldVerbType.PickLock;
                return true;
            case HeavyPush or "heavy_push":
                verb = FieldVerbType.HeavyPush;
                return true;
            case TrickShot or "trick_shot":
                verb = FieldVerbType.TrickShot;
                return true;
            case AquaticDive or "aquatic_dive":
                verb = FieldVerbType.AquaticDive;
                return true;
            default:
                verb = default;
                return false;
        }
    }
}

/// <summary>
/// Canonical passive Creed IDs for the 3 vertical-slice mentors (§10.5).
/// </summary>
public static class CanonicalCreedIds
{
    public const string ChainConductor = "creed_chain_conductor";
    public const string FieldScholar = "creed_field_scholar";
    public const string SureEyeForge = "creed_sure_eye_forge";

    public static IReadOnlySet<string> All { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        ChainConductor, FieldScholar, SureEyeForge
    };
}

/// <summary>
/// All 9 canonical tracked party feat metric keys in <c>mentors.json</c> (§10.5).
/// </summary>
public static class CanonicalFeatMetrics
{
    public const string ElementalCombosLanded = "elemental_combos_landed";
    public const string UniqueFusionsTriggered = "unique_fusions_triggered";
    public const string MaxSingleComboDamage = "max_single_combo_damage";
    public const string BestiaryEntriesScanned = "bestiary_entries_scanned";
    public const string UniqueFishCaught = "unique_fish_caught";
    public const string EnemyCodexSkillsLearned = "enemy_codex_skills_learned";
    public const string HavenTicksEarned = "haven_ticks_earned";
    public const string HavenPlotsTier2 = "haven_plots_tier2";
    public const string UniqueMealsCooked = "unique_meals_cooked";

    public static IReadOnlyList<string> AllList { get; } =
    [
        ElementalCombosLanded,
        UniqueFusionsTriggered,
        MaxSingleComboDamage,
        BestiaryEntriesScanned,
        UniqueFishCaught,
        EnemyCodexSkillsLearned,
        HavenTicksEarned,
        HavenPlotsTier2,
        UniqueMealsCooked
    ];

    public static IReadOnlySet<string> All { get; } = new HashSet<string>(AllList, StringComparer.Ordinal);
}

/// <summary>
/// All 13 canonical progression feature flags gating organic mechanic onboarding from Stage 0 to Stage 5.
/// </summary>
public static class CanonicalFeatureFlags
{
    public const string BasicCombat = "feature_basic_combat";
    public const string HeroSkills = "feature_hero_skills";
    public const string ScanCodex = "feature_scan_codex";
    public const string ElementalCombos = "feature_elemental_combos";
    public const string DragonLoom = "feature_dragon_loom";
    public const string Formations = "feature_formations";
    public const string KithResonance = "feature_kith_resonance";
    public const string ReserveLanes = "feature_reserve_lanes";
    public const string CampfireLoops = "feature_campfire_loops";
    public const string MentorsCodex = "feature_mentors_codex";
    public const string HavenHub = "feature_haven_hub";
    public const string FastTravel = "feature_fast_travel";
    public const string CozyLoops = "feature_cozy_loops";

    public static IReadOnlyList<string> AllList { get; } =
    [
        BasicCombat,
        HeroSkills,
        ScanCodex,
        ElementalCombos,
        DragonLoom,
        Formations,
        KithResonance,
        ReserveLanes,
        CampfireLoops,
        MentorsCodex,
        HavenHub,
        FastTravel,
        CozyLoops
    ];

    public static IReadOnlySet<string> All { get; } = new HashSet<string>(AllList, StringComparer.Ordinal);
}

/// <summary>
/// Helper utilities for Strain Bands (§5.1) and Elemental Affinity multipliers (§3.1).
/// </summary>
public static class CombatDomainHelpers
{
    public static StrainBand GetStrainBand(int strain) => strain switch
    {
        >= 100 => StrainBand.OverburnBacklash,
        >= 80 => StrainBand.FeralBrink,
        >= 50 => StrainBand.ResonantOverdrive,
        _ => StrainBand.Harmonic
    };

    public static double GetElementAffinityMultiplier(ElementAffinity affinity) => affinity switch
    {
        ElementAffinity.Weak => 1.50,
        ElementAffinity.Neutral => 1.00,
        ElementAffinity.Resist => 0.50,
        ElementAffinity.Immune => 0.00,
        ElementAffinity.Absorb => -0.50,
        _ => 1.00
    };
}
