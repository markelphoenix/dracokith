using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Root schema for <c>data/skills.json</c> (§10.2).
/// </summary>
public sealed record SkillsFile
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("skills")]
    public IReadOnlyList<SkillDefinition> Skills { get; init; } = [];

    [JsonPropertyName("combo_recipes")]
    public IReadOnlyList<ComboRecipeDefinition> ComboRecipes { get; init; } = [];

    [JsonPropertyName("finisher_recipes")]
    public IReadOnlyList<FinisherRecipeDefinition> FinisherRecipes { get; init; } = [];

    [JsonPropertyName("buff_broadcast_rules")]
    public IReadOnlyList<BuffBroadcastRuleDefinition> BuffBroadcastRules { get; init; } = [];
}

/// <summary>
/// Status application specification attached to a skill (§3.4, §10.2).
/// </summary>
public sealed record StatusEffectSpec
{
    [JsonPropertyName("status_id")]
    public string StatusId { get; init; } = string.Empty;

    [JsonPropertyName("duration")]
    public int Duration { get; init; } = 1;

    [JsonPropertyName("buildup")]
    public int Buildup { get; init; } = 100;

    /// <summary>
    /// Optional explicit target scope override (e.g. <c>"self"</c>, <c>"kael"</c>, <c>"front_allies"</c>).
    /// When null, applies to the skill's primary target(s).
    /// </summary>
    [JsonPropertyName("target")]
    public string? Target { get; init; }

    [JsonIgnore]
    public StatusId? ParsedStatusId => CanonicalStatusIds.TryParse(StatusId, out StatusId parsed) ? parsed : null;
}

/// <summary>
/// Immutable skill definition matching <c>data/skills.json</c> (§3.2, §4.2, §6.2, §10.2).
/// </summary>
public sealed record SkillDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("category")]
    public SkillCategory Category { get; init; }

    [JsonPropertyName("target_scope")]
    public TargetScope TargetScope { get; init; }

    [JsonPropertyName("damage_type")]
    public DamageCategory DamageType { get; init; }

    [JsonPropertyName("elements")]
    public IReadOnlyList<ElementType> Elements { get; init; } = [];

    [JsonPropertyName("combo_tier")]
    public int ComboTier { get; init; }

    [JsonPropertyName("ap_cost")]
    public int ApCost { get; init; }

    [JsonPropertyName("strain_cost")]
    public int StrainCost { get; init; }

    [JsonPropertyName("strain_gain")]
    public int StrainGain { get; init; }

    [JsonPropertyName("power_mult")]
    public double PowerMult { get; init; }

    [JsonPropertyName("breath_coeff")]
    public double BreathCoeff { get; init; }

    [JsonPropertyName("hit_count")]
    public int HitCount { get; init; } = 1;

    [JsonPropertyName("base_accuracy")]
    public double BaseAccuracy { get; init; } = 1.0;

    [JsonPropertyName("bonus_crit")]
    public double BonusCrit { get; init; }

    [JsonPropertyName("can_crit")]
    public bool CanCrit { get; init; }

    [JsonPropertyName("guaranteed_crit")]
    public bool GuaranteedCrit { get; init; }

    [JsonPropertyName("armor_pierce_pct")]
    public double ArmorPiercePct { get; init; }

    [JsonPropertyName("pierces_flat_barrier")]
    public bool PiercesFlatBarrier { get; init; }

    [JsonPropertyName("priority_offset")]
    public int PriorityOffset { get; init; }

    [JsonPropertyName("round_priority_bonus")]
    public int RoundPriorityBonus { get; init; }

    [JsonPropertyName("cooldown_turns")]
    public int CooldownTurns { get; init; }

    [JsonPropertyName("is_buff_broadcaster")]
    public bool IsBuffBroadcaster { get; init; }

    [JsonPropertyName("broadcastable")]
    public bool Broadcastable { get; init; }

    [JsonPropertyName("broadcast_override_status_id")]
    public string? BroadcastOverrideStatusId { get; init; }

    [JsonPropertyName("heal_pct_max_hp")]
    public double HealPctMaxHp { get; init; }

    [JsonPropertyName("heal_int_scale")]
    public double HealIntScale { get; init; }

    [JsonPropertyName("flat_heal")]
    public int FlatHeal { get; init; }

    [JsonPropertyName("lifesteal_pct")]
    public double LifestealPct { get; init; }

    [JsonPropertyName("ap_restore_pct")]
    public double ApRestorePct { get; init; }

    [JsonPropertyName("cleanse_count")]
    public int CleanseCount { get; init; }

    [JsonPropertyName("status_effects")]
    public IReadOnlyList<StatusEffectSpec> StatusEffects { get; init; } = [];

    [JsonPropertyName("self_status_effects")]
    public IReadOnlyList<StatusEffectSpec> SelfStatusEffects { get; init; } = [];

    [JsonPropertyName("disrupt_buildup")]
    public int DisruptBuildup { get; init; }

    [JsonPropertyName("azure_rune")]
    public bool AzureRune { get; init; }

    [JsonPropertyName("insight_pips_required")]
    public int InsightPipsRequired { get; init; }

    [JsonPropertyName("is_overburn_shockwave")]
    public bool IsOverburnShockwave { get; init; }

    [JsonPropertyName("combo_dmg_bonus")]
    public double ComboDmgBonus { get; init; }

    [JsonPropertyName("kith_dmg_bonus")]
    public double KithDmgBonus { get; init; }

    [JsonPropertyName("trigger_condition")]
    public string? TriggerCondition { get; init; }
}

/// <summary>
/// Clockwise 4-element directional combo &amp; Tier-4 Catastrophe recipe (§4.2, §10.2).
/// </summary>
public sealed record ComboRecipeDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("step1_element")]
    public ElementType Step1Element { get; init; }

    [JsonPropertyName("step2_element")]
    public ElementType Step2Element { get; init; }

    [JsonPropertyName("tier2_skill_id")]
    public string Tier2SkillId { get; init; } = string.Empty;

    [JsonPropertyName("tier3_skill_id")]
    public string Tier3SkillId { get; init; } = string.Empty;

    [JsonPropertyName("catastrophe_affinity")]
    public string CatastropheAffinity { get; init; } = string.Empty;

    [JsonPropertyName("catastrophe_skill_id")]
    public string CatastropheSkillId { get; init; } = string.Empty;
}

/// <summary>
/// Optional explicit companion signature martial finisher recipe (§4.2).
/// </summary>
public sealed record FinisherRecipeDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("step1_element")]
    public ElementType Step1Element { get; init; }

    [JsonPropertyName("closing_skill_id")]
    public string ClosingSkillId { get; init; } = string.Empty;

    [JsonPropertyName("finisher_skill_id")]
    public string FinisherSkillId { get; init; } = string.Empty;
}

/// <summary>
/// Optional explicit buff-broadcast cap/mapping rule (§4.2).
/// </summary>
public sealed record BuffBroadcastRuleDefinition
{
    [JsonPropertyName("source_status_id")]
    public string SourceStatusId { get; init; } = string.Empty;

    [JsonPropertyName("broadcast_status_id")]
    public string BroadcastStatusId { get; init; } = string.Empty;

    [JsonPropertyName("duration")]
    public int Duration { get; init; } = 3;

    [JsonPropertyName("target_scope")]
    public TargetScope TargetScope { get; init; } = TargetScope.FrontAllies;
}
