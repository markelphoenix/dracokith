using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Root schema for <c>data/heroes.json</c> (§10.1).
/// </summary>
public sealed record HeroesFile
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("heroes")]
    public IReadOnlyList<HeroDefinition> Heroes { get; init; } = [];
}

/// <summary>
/// Starting equipped item IDs for a hero.
/// </summary>
public sealed record DefaultEquipmentSet
{
    [JsonPropertyName("weapon_id")]
    public string? WeaponId { get; init; }

    [JsonPropertyName("armor_id")]
    public string? ArmorId { get; init; }

    [JsonPropertyName("accessory_id")]
    public string? AccessoryId { get; init; }
}

/// <summary>
/// Immutable hero definition matching <c>data/heroes.json</c> (§6.1, §10.1).
/// </summary>
public sealed record HeroDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("gender")]
    public string Gender { get; init; } = string.Empty;

    [JsonPropertyName("archetype")]
    public string Archetype { get; init; } = string.Empty;

    [JsonPropertyName("lineage")]
    public string? Lineage { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("romanceable")]
    public bool Romanceable { get; init; }

    [JsonPropertyName("bro_bond")]
    public bool BroBond { get; init; }

    [JsonPropertyName("fixed_elements")]
    public IReadOnlyList<ElementType> FixedElements { get; init; } = [];

    [JsonPropertyName("field_verb_id")]
    public string FieldVerbId { get; init; } = string.Empty;

    [JsonPropertyName("field_verb_name")]
    public string FieldVerbName { get; init; } = string.Empty;

    [JsonPropertyName("starting_row")]
    public CombatRow StartingRow { get; init; }

    [JsonPropertyName("starting_slot")]
    public int StartingSlot { get; init; }

    [JsonPropertyName("palette")]
    public HeroPalette Palette { get; init; } = new();

    [JsonPropertyName("base_stats_lv1")]
    public StatBlock BaseStatsLv1 { get; init; } = StatBlock.Zero;

    [JsonPropertyName("growth_per_level")]
    public StatBlock GrowthPerLevel { get; init; } = StatBlock.Zero;

    [JsonPropertyName("slice_lv10_stats")]
    public StatBlock SliceLv10Stats { get; init; } = StatBlock.Zero;

    [JsonPropertyName("back_row_cp_rate")]
    public double BackRowCpRate { get; init; }

    [JsonPropertyName("base_counter_rate")]
    public double BaseCounterRate { get; init; }

    [JsonPropertyName("default_equipment")]
    public DefaultEquipmentSet DefaultEquipment { get; init; } = new();

    [JsonPropertyName("base_skill_ids")]
    public IReadOnlyList<string> BaseSkillIds { get; init; } = [];

    [JsonPropertyName("kith_art_id")]
    public string? KithArtId { get; init; }

    [JsonPropertyName("reserve_vent_id")]
    public string? ReserveVentId { get; init; }

    [JsonPropertyName("reserve_assist_id")]
    public string? ReserveAssistId { get; init; }

    [JsonPropertyName("bond_vignette_id")]
    public string? BondVignetteId { get; init; }

    [JsonPropertyName("favorite_meal_ids")]
    public IReadOnlyList<string> FavoriteMealIds { get; init; } = [];
}
