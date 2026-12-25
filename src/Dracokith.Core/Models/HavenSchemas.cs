using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Root schema for <c>data/haven.json</c> (§9.3, §10.7).
/// </summary>
public sealed record HavenFile
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("plots")]
    public IReadOnlyList<HavenPlotDefinition> Plots { get; init; } = [];

    [JsonPropertyName("residents")]
    public IReadOnlyList<HavenResidentDefinition> Residents { get; init; } = [];

    [JsonPropertyName("arena_challenges")]
    public IReadOnlyList<ArenaChallengeDefinition> ArenaChallenges { get; init; } = [];

    [JsonPropertyName("forge_recipes")]
    public IReadOnlyList<ForgeRecipeDefinition> ForgeRecipes { get; init; } = [];

    [JsonPropertyName("practice_golem_config")]
    public PracticeGolemConfigDefinition? PracticeGolemConfig { get; init; }
}

/// <summary>
/// Battle-ticked buildable plot in Hearthward Haven (§10.7).
/// </summary>
public sealed record HavenPlotDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("starting_tier")]
    public int StartingTier { get; init; } = 1;

    [JsonPropertyName("max_tier")]
    public int MaxTier { get; init; } = 2;

    [JsonPropertyName("base_upgrade_ticks")]
    public int BaseUpgradeTicks { get; init; } = 3;

    [JsonPropertyName("upgrade_gold_cost")]
    public int UpgradeGoldCost { get; init; }

    [JsonPropertyName("specialty_resident_id")]
    public string SpecialtyResidentId { get; init; } = string.Empty;

    [JsonPropertyName("tier1_stock_ids")]
    public IReadOnlyList<string> Tier1StockIds { get; init; } = [];

    [JsonPropertyName("tier2_stock_ids")]
    public IReadOnlyList<string> Tier2StockIds { get; init; } = [];
}

/// <summary>
/// Freely reassignable multi-clan Haven resident (§10.7).
/// </summary>
public sealed record HavenResidentDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("clan")]
    public string Clan { get; init; } = string.Empty;

    [JsonPropertyName("specialty_plot_id")]
    public string SpecialtyPlotId { get; init; } = string.Empty;

    [JsonPropertyName("default_plot_id")]
    public string? DefaultPlotId { get; init; }

    [JsonPropertyName("perk_description")]
    public string PerkDescription { get; init; } = string.Empty;

    [JsonPropertyName("discount_pct")]
    public double DiscountPct { get; init; }
}

/// <summary>
/// Combat Arena / Boss Rush gauntlet definition (§10.7).
/// </summary>
public sealed record ArenaChallengeDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("requires_plot_tier")]
    public int RequiresPlotTier { get; init; } = 2;

    [JsonPropertyName("encounter_pack_ids")]
    public IReadOnlyList<string> EncounterPackIds { get; init; } = [];

    [JsonPropertyName("reward_item_ids")]
    public IReadOnlyList<string> RewardItemIds { get; init; } = [];
}

/// <summary>
/// Optional Artisan Forge crafting recipe definition.
/// </summary>
public sealed record ForgeRecipeDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("output_item_id")]
    public string OutputItemId { get; init; } = string.Empty;

    [JsonPropertyName("requires_plot_tier")]
    public int RequiresPlotTier { get; init; } = 1;

    [JsonPropertyName("gold_cost")]
    public int GoldCost { get; init; }

    [JsonPropertyName("ingredient_ids")]
    public IReadOnlyList<string> IngredientIds { get; init; } = [];
}

/// <summary>
/// Optional configurable preset list for Hearthward Tactics Practice Golem (§8).
/// </summary>
public sealed record PracticeGolemConfigDefinition
{
    [JsonPropertyName("enemy_id")]
    public string EnemyId { get; init; } = "enemy_practice_golem";

    [JsonPropertyName("encounter_pack_id")]
    public string EncounterPackId { get; init; } = "pack_haven_golem";

    [JsonPropertyName("modes")]
    public IReadOnlyList<string> Modes { get; init; } = [];
}
