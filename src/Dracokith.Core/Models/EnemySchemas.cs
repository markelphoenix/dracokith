using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Root schema for <c>data/enemies.json</c> (§8, §10.4).
/// </summary>
public sealed record EnemiesFile
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("enemies")]
    public IReadOnlyList<EnemyDefinition> Enemies { get; init; } = [];

    [JsonPropertyName("encounter_packs")]
    public IReadOnlyList<EncounterPackDefinition> EncounterPacks { get; init; } = [];
}

/// <summary>
/// Single drop table roll entry for an enemy.
/// </summary>
public sealed record DropTableEntry
{
    [JsonPropertyName("item_id")]
    public string ItemId { get; init; } = string.Empty;

    [JsonPropertyName("chance")]
    public double Chance { get; init; } = 1.0;

    [JsonPropertyName("quantity")]
    public int Quantity { get; init; } = 1;
}

/// <summary>
/// Immutable enemy / boss / practice dummy definition matching <c>data/enemies.json</c> (§8, §10.4).
/// </summary>
public sealed record EnemyDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("level")]
    public int Level { get; init; } = 1;

    [JsonPropertyName("is_boss")]
    public bool IsBoss { get; init; }

    [JsonPropertyName("boss_archetype")]
    public BossArchetype? BossArchetype { get; init; }

    [JsonPropertyName("stats")]
    public StatBlock Stats { get; init; } = StatBlock.Zero;

    [JsonPropertyName("phase_pips")]
    public IReadOnlyList<double> PhasePips { get; init; } = [];

    [JsonPropertyName("flat_barrier_by_phase")]
    public IReadOnlyList<int> FlatBarrierByPhase { get; init; } = [];

    [JsonPropertyName("disrupt_threshold")]
    public int DisruptThreshold { get; init; } = 100;

    [JsonPropertyName("element_affinities")]
    public IReadOnlyDictionary<ElementType, ElementAffinity> ElementAffinities { get; init; } =
        new Dictionary<ElementType, ElementAffinity>();

    [JsonPropertyName("skill_ids")]
    public IReadOnlyList<string> SkillIds { get; init; } = [];

    [JsonPropertyName("azure_rune_skill_ids")]
    public IReadOnlyList<string> AzureRuneSkillIds { get; init; } = [];

    [JsonPropertyName("exp_reward")]
    public int ExpReward { get; init; }

    [JsonPropertyName("gold_reward")]
    public int GoldReward { get; init; }

    [JsonPropertyName("drop_table")]
    public IReadOnlyList<DropTableEntry> DropTable { get; init; } = [];

    [JsonPropertyName("summon_enemy_id")]
    public string? SummonEnemyId { get; init; }

    [JsonPropertyName("summon_count")]
    public int SummonCount { get; init; }

    [JsonPropertyName("charge_interval_turns")]
    public int ChargeIntervalTurns { get; init; }

    [JsonPropertyName("charge_skill_id")]
    public string? ChargeSkillId { get; init; }

    [JsonPropertyName("auto_heal_end_of_round")]
    public bool AutoHealEndOfRound { get; init; }

    [JsonPropertyName("max_damage_dealt")]
    public int? MaxDamageDealt { get; init; }

    /// <summary>
    /// Optional structured AI pattern metadata preserved faithfully for CombatEngine / Boss AI.
    /// </summary>
    [JsonPropertyName("ai_pattern")]
    public JsonElement? AiPattern { get; init; }
}

/// <summary>
/// Roaming, boss, or arena encounter pack definition (§10.4).
/// </summary>
public sealed record EncounterPackDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("zone_id")]
    public string ZoneId { get; init; } = string.Empty;

    [JsonPropertyName("pack_level")]
    public int PackLevel { get; init; } = 1;

    [JsonPropertyName("par_rounds")]
    public int ParRounds { get; init; } = 2;

    [JsonPropertyName("is_boss_encounter")]
    public bool IsBossEncounter { get; init; }

    [JsonPropertyName("is_roaming")]
    public bool IsRoaming { get; init; }

    [JsonPropertyName("base_exp")]
    public int? BaseExp { get; init; }

    [JsonPropertyName("enemy_ids")]
    public IReadOnlyList<string> EnemyIds { get; init; } = [];
}
