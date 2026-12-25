using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Root schema for <c>data/items_and_crafting.json</c> (§9, §10.6).
/// </summary>
public sealed record ItemsAndCraftingFile
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("equipment")]
    public IReadOnlyList<EquipmentDefinition> Equipment { get; init; } = [];

    [JsonPropertyName("consumables")]
    public IReadOnlyList<ConsumableDefinition> Consumables { get; init; } = [];

    [JsonPropertyName("reagents")]
    public IReadOnlyList<ReagentDefinition> Reagents { get; init; } = [];

    [JsonPropertyName("meals")]
    public IReadOnlyList<MealDefinition> Meals { get; init; } = [];

    [JsonPropertyName("fishing_rods")]
    public IReadOnlyList<FishingRodDefinition> FishingRods { get; init; } = [];

    [JsonPropertyName("fishing_lures")]
    public IReadOnlyList<FishingLureDefinition> FishingLures { get; init; } = [];

    [JsonPropertyName("fish_species")]
    public IReadOnlyList<FishSpeciesDefinition> FishSpecies { get; init; } = [];

    [JsonPropertyName("barter_offers")]
    public IReadOnlyList<BarterOfferDefinition> BarterOffers { get; init; } = [];

    [JsonPropertyName("stamp_card_rewards")]
    public IReadOnlyList<StampCardRewardDefinition> StampCardRewards { get; init; } = [];
}

/// <summary>
/// Weapon, armor, or tactical accessory definition (§2.1, §10.6).
/// </summary>
public sealed record EquipmentDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("slot")]
    public EquipmentSlot Slot { get; init; }

    [JsonPropertyName("weight")]
    public int Weight { get; init; }

    [JsonPropertyName("stat_bonuses")]
    public StatBlock StatBonuses { get; init; } = StatBlock.Zero;

    [JsonPropertyName("price_gold")]
    public int PriceGold { get; init; }

    [JsonPropertyName("special_tag")]
    public string? SpecialTag { get; init; }

    [JsonPropertyName("equip_by_hero_ids")]
    public IReadOnlyList<string> EquipByHeroIds { get; init; } = [];

    [JsonPropertyName("bonus_crit")]
    public double BonusCrit { get; init; }

    [JsonPropertyName("back_row_cp_bonus")]
    public double BackRowCpBonus { get; init; }

    [JsonPropertyName("combo_dmg_bonus")]
    public double ComboDmgBonus { get; init; }

    [JsonPropertyName("strain_gain_mult")]
    public double StrainGainMult { get; init; } = 1.0;

    [JsonPropertyName("fishing_window_bonus")]
    public double FishingWindowBonus { get; init; }
}

/// <summary>
/// Combat / camp consumable definition (§10.6).
/// </summary>
public sealed record ConsumableDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("effect")]
    public string Effect { get; init; } = string.Empty;

    [JsonPropertyName("amount")]
    public int Amount { get; init; }

    [JsonPropertyName("price_gold")]
    public int PriceGold { get; init; }
}

/// <summary>
/// Foraged or hunted cooking/crafting reagent definition (§10.6).
/// </summary>
public sealed record ReagentDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    [JsonPropertyName("price_gold")]
    public int PriceGold { get; init; }
}

/// <summary>
/// All 7 canonical <c>meals[].buffs</c> keys (§9.2, §10.6).
/// </summary>
public sealed record MealBuffSpec
{
    [JsonPropertyName("all_stats_mult")]
    public double AllStatsMult { get; init; } = 1.0;

    [JsonPropertyName("back_row_cp_bonus")]
    public double BackRowCpBonus { get; init; }

    [JsonPropertyName("resist_element")]
    public ElementType? ResistElement { get; init; }

    [JsonPropertyName("guard_insight_bonus")]
    public int GuardInsightBonus { get; init; }

    [JsonPropertyName("combo_dmg_bonus")]
    public double ComboDmgBonus { get; init; }

    [JsonPropertyName("strain_gain_mult")]
    public double StrainGainMult { get; init; } = 1.0;

    [JsonPropertyName("max_hp_mult")]
    public double MaxHpMult { get; init; } = 1.0;

    public static MealBuffSpec Neutral { get; } = new();
}

/// <summary>
/// Campfire meal recipe and per-delve buff definition (§9.2, §10.6).
/// </summary>
public sealed record MealDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("ingredient_ids")]
    public IReadOnlyList<string> IngredientIds { get; init; } = [];

    [JsonPropertyName("buffs")]
    public MealBuffSpec Buffs { get; init; } = MealBuffSpec.Neutral;

    [JsonPropertyName("favorite_hero_ids")]
    public IReadOnlyList<string> FavoriteHeroIds { get; init; } = [];
}

/// <summary>
/// Fishing rod definition (§9.1, §10.6).
/// </summary>
public sealed record FishingRodDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("max_tension")]
    public double MaxTension { get; init; } = 100.0;

    [JsonPropertyName("reel_power")]
    public double ReelPower { get; init; } = 1.0;

    [JsonPropertyName("unlocked_by_default")]
    public bool UnlockedByDefault { get; init; }

    [JsonPropertyName("price_gold")]
    public int PriceGold { get; init; }
}

/// <summary>
/// Fishing lure definition targeting a specific depth stratum (§9.1, §10.6).
/// </summary>
public sealed record FishingLureDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("stratum")]
    public FishingStratum Stratum { get; init; }

    [JsonPropertyName("barter_summon")]
    public bool BarterSummon { get; init; }

    [JsonPropertyName("unlocked_by_default")]
    public bool UnlockedByDefault { get; init; }

    [JsonPropertyName("price_gold")]
    public int PriceGold { get; init; }

    [JsonPropertyName("bonus_target_species_id")]
    public string? BonusTargetSpeciesId { get; init; }

    [JsonPropertyName("bonus_weight_mult")]
    public double BonusWeightMult { get; init; } = 1.0;
}

/// <summary>
/// Direct combat consumable effect of a caught fish species (§9.1, §10.6).
/// </summary>
public sealed record FishCombatEffect
{
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    [JsonPropertyName("amount")]
    public int Amount { get; init; }
}

/// <summary>
/// Caught fish species definition matching <c>data/items_and_crafting.json</c> (§9.1, §10.6).
/// </summary>
public sealed record FishSpeciesDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("stratum")]
    public FishingStratum Stratum { get; init; }

    [JsonPropertyName("is_rare_in_stratum")]
    public bool IsRareInStratum { get; init; }

    [JsonPropertyName("pull_strength")]
    public double PullStrength { get; init; }

    [JsonPropertyName("escape_speed")]
    public double EscapeSpeed { get; init; }

    [JsonPropertyName("barter_points")]
    public int BarterPoints { get; init; }

    [JsonPropertyName("combat_effect")]
    public FishCombatEffect CombatEffect { get; init; } = new();
}

/// <summary>
/// Amphibious barter stock item sold by <c>npc_kipp_barter</c> (§9.1, §10.6).
/// </summary>
public sealed record BarterOfferDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("item_id")]
    public string ItemId { get; init; } = string.Empty;

    [JsonPropertyName("barter_points_cost")]
    public int BarterPointsCost { get; init; }

    [JsonPropertyName("requires_secret_stock")]
    public bool RequiresSecretStock { get; init; }
}

/// <summary>
/// 6-box Angler Stamp Card milestone reward (§9.1, §10.6).
/// </summary>
public sealed record StampCardRewardDefinition
{
    [JsonPropertyName("stamps_required")]
    public int StampsRequired { get; init; }

    [JsonPropertyName("reward_item_ids")]
    public IReadOnlyList<string> RewardItemIds { get; init; } = [];
}
