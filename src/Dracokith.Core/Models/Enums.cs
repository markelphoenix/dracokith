using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Elemental types across hero fixed elements, skills, combos, affinities, and resistances.
/// </summary>
public enum ElementType
{
    Physical,
    Fire,
    Wind,
    Water,
    Earth,
    Radiant,
    Umbral,
    NonElemental
}

/// <summary>
/// Elemental affinity relationship on enemies or actors (§3.1).
/// </summary>
public enum ElementAffinity
{
    Weak,
    Neutral,
    Resist,
    Immune,
    Absorb
}

/// <summary>
/// Core damage or action resolution category matching <c>skills.json</c> <c>damage_type</c>.
/// </summary>
public enum DamageCategory
{
    Physical,
    Magic,
    Breath,
    Heal,
    Support
}

/// <summary>
/// Skill origin/usage classification matching <c>skills.json</c> <c>category</c>.
/// </summary>
public enum SkillCategory
{
    Base,
    KithArt,
    ReserveVent,
    ReserveAssist,
    Dragon,
    Hybrid,
    CodexEnemy,
    CodexMentor,
    ComboFusion,
    Finisher,
    Catastrophe,
    EnemyOnly
}

/// <summary>
/// Target selection scope matching <c>skills.json</c> <c>target_scope</c>.
/// </summary>
public enum TargetScope
{
    SingleEnemy,
    AllEnemies,
    SingleAlly,
    FrontAllies,
    AllAllies,
    Self
}

/// <summary>
/// Pure 3 Front / 3 Back combat row (§2.2).
/// </summary>
public enum CombatRow
{
    Front,
    Back
}

/// <summary>
/// Five free-swap tactical party formations (§2.3).
/// </summary>
public enum FormationType
{
    Standard,
    Vanguard,
    Bulwark,
    Relay,
    Sanctum
}

/// <summary>
/// Four difficulty presets defined in <c>world_slice.json</c> (§1.4).
/// </summary>
public enum DifficultyPreset
{
    Story,
    Normal,
    Hard,
    Ironbound
}

/// <summary>
/// Per-delve Dragon Strain bands (§5.1).
/// </summary>
public enum StrainBand
{
    Harmonic,
    ResonantOverdrive,
    FeralBrink,
    OverburnBacklash
}

/// <summary>
/// Vertical-slice boss and practice dummy archetypes matching <c>enemies.json</c> (§8, §10.4).
/// </summary>
public enum BossArchetype
{
    ElementalReactiveSwarm,
    FlatBarrierGuardian,
    StatusVulnerableDuelist,
    PracticeGolem
}

/// <summary>
/// All 19 canonical buffs, barriers, stances, statuses, penalties, debuffs, and DoTs (§3.4).
/// </summary>
[JsonConverter(typeof(StatusIdJsonConverter))]
public enum StatusId
{
    BuffMight,
    BuffAegis,
    BuffHaste,
    BuffFocus,
    BuffWard100,
    BuffBarrier50,
    BuffBarrier35,
    BuffTaunt,
    BuffBastionCounter,
    StatusTethered,
    StatusRattled,
    StatusDrained,
    StatusDisrupted,
    DebuffWeaken,
    DebuffSunder,
    DebuffSlow,
    DebuffBlind,
    DotBurn,
    DotPoison
}

/// <summary>
/// Functional grouping of canonical statuses (§3.4).
/// </summary>
public enum StatusCategory
{
    Buff,
    Barrier,
    Stance,
    Status,
    Penalty,
    Debuff,
    DoT
}

/// <summary>
/// Zero-backtrack 6-hero field traversal verbs (§2.1 of Cast &amp; Slice Spec).
/// </summary>
public enum FieldVerbType
{
    BladeSlash,
    UpdraftGlide,
    PickLock,
    HeavyPush,
    TrickShot,
    AquaticDive
}

/// <summary>
/// Strict 4-phase deterministic combat round lifecycle (§4.1).
/// </summary>
public enum CombatPhase
{
    CommandInput = 0,
    ReserveVent = 1,
    MainInitiative = 2,
    EndOfRound = 3,
    BattleEnded = 4
}

/// <summary>
/// Executable player or enemy combat command types.
/// </summary>
public enum CombatActionType
{
    Attack,
    Skill,
    KithArt,
    ReserveVent,
    Guard,
    Scan,
    Item,
    Transform,
    Revert,
    Flee
}

/// <summary>
/// Resolution state of a combat encounter.
/// </summary>
public enum CombatOutcome
{
    Ongoing,
    Victory,
    Defeat,
    IronboundCollapse,
    Fled
}

/// <summary>
/// Underwater fishing depth strata (§9.1).
/// </summary>
public enum FishingStratum
{
    Shallow,
    Mid,
    Deep
}

/// <summary>
/// Equipment slot types matching <c>items_and_crafting.json</c>.
/// </summary>
public enum EquipmentSlot
{
    Weapon,
    Armor,
    Accessory
}

/// <summary>
/// Event kinds recorded in the F1 Playtest Overlay &amp; Tactics Golem telemetry ring buffer.
/// </summary>
public enum TelemetryEventType
{
    Damage,
    Heal,
    Combo,
    StrainChange,
    Transform,
    Revert,
    Overburn,
    FeralCheck,
    ExTurn,
    Counter,
    StatusApplied,
    DisruptBreak,
    InsightGain,
    SkillLearned,
    ReserveVent,
    ReserveAssist,
    CombatSummary
}

/// <summary>
/// Selects between the organic 6-stage <see cref="StoryCampaign"/> loop (Stage 0 Solo Kael -> 6 heroes)
/// and the immediate 6-hero <see cref="VerticalSliceSandbox"/> preset.
/// </summary>
public enum GameStartMode
{
    StoryCampaign,
    VerticalSliceSandbox
}

/// <summary>
/// Authoritative trigger types that evaluate pending <see cref="StoryBeatDefinition"/> beats in <c>world_slice.json</c>.
/// </summary>
public enum StoryBeatTriggerType
{
    Manual,
    OnZoneEnter,
    OnPackDefeated,
    OnObstacleCleared,
    OnInteractLandmark,
    OnCampRest,
    OnShrineLooted
}

/// <summary>
/// Exact canonical <c>snake_case</c> JSON converter for <see cref="StatusId"/> (preserving
/// numeric suffixes such as <c>buff_ward_100</c>, <c>buff_barrier_50</c>, and <c>buff_barrier_35</c>).
/// </summary>
public sealed class StatusIdJsonConverter : JsonConverter<StatusId>
{
    public override StatusId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string? raw = reader.GetString();
        if (raw is not null && CanonicalStatusIds.TryParse(raw, out StatusId parsed))
        {
            return parsed;
        }

        throw new JsonException($"Unknown canonical StatusId '{raw}'.");
    }

    public override void Write(Utf8JsonWriter writer, StatusId value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(CanonicalStatusIds.ToId(value));
    }

    public override StatusId ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string? raw = reader.GetString();
        if (raw is not null && CanonicalStatusIds.TryParse(raw, out StatusId parsed))
        {
            return parsed;
        }

        throw new JsonException($"Unknown canonical StatusId property key '{raw}'.");
    }

    public override void WriteAsPropertyName(Utf8JsonWriter writer, StatusId value, JsonSerializerOptions options)
    {
        writer.WritePropertyName(CanonicalStatusIds.ToId(value));
    }
}
