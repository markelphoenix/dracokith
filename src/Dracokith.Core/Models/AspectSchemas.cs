using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Root schema for <c>data/aspects.json</c> (§5, §10.3).
/// </summary>
public sealed record AspectsFile
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("ap_cost_by_slots")]
    public IReadOnlyDictionary<string, AspectApCostRule> ApCostBySlots { get; init; } =
        new Dictionary<string, AspectApCostRule>();

    [JsonPropertyName("strain_rules")]
    public StrainRulesDefinition StrainRules { get; init; } = new();

    [JsonPropertyName("chassis")]
    public IReadOnlyList<ChassisDefinition> Chassis { get; init; } = [];

    [JsonPropertyName("ally_hybrids")]
    public IReadOnlyList<AllyHybridDefinition> AllyHybrids { get; init; } = [];

    [JsonPropertyName("affinities")]
    public IReadOnlyList<AffinityDefinition> Affinities { get; init; } = [];

    [JsonPropertyName("catalysts")]
    public IReadOnlyList<CatalystDefinition> Catalysts { get; init; } = [];
}

/// <summary>
/// Bounded AP entry and turn-upkeep percentages by spliced Aspect Loom slot count (1..3).
/// </summary>
public sealed record AspectApCostRule
{
    [JsonPropertyName("entry_pct")]
    public double EntryPct { get; init; }

    [JsonPropertyName("upkeep_pct")]
    public double UpkeepPct { get; init; }
}

/// <summary>
/// Global Per-Delve Recoverable Strain thresholds and multipliers (§5.1, §10.3).
/// </summary>
public sealed record StrainRulesDefinition
{
    [JsonPropertyName("entry_gain")]
    public int EntryGain { get; init; } = 10;

    [JsonPropertyName("turn_gain")]
    public int TurnGain { get; init; } = 8;

    [JsonPropertyName("starved_upkeep_gain")]
    public int StarvedUpkeepGain { get; init; } = 10;

    [JsonPropertyName("overburn_lingering")]
    public int OverburnLingering { get; init; } = 30;

    [JsonPropertyName("max_carryover")]
    public int MaxCarryover { get; init; } = 95;

    [JsonPropertyName("dragon_heal_efficacy")]
    public double DragonHealEfficacy { get; init; } = 0.65;

    [JsonPropertyName("overdrive_min")]
    public int OverdriveMin { get; init; } = 50;

    [JsonPropertyName("overdrive_dmg_mult")]
    public double OverdriveDmgMult { get; init; } = 1.20;

    [JsonPropertyName("overdrive_incoming_mult")]
    public double OverdriveIncomingMult { get; init; } = 1.15;

    [JsonPropertyName("feral_min")]
    public int FeralMin { get; init; } = 80;

    [JsonPropertyName("feral_dmg_mult")]
    public double FeralDmgMult { get; init; } = 1.35;

    [JsonPropertyName("feral_base_chance")]
    public double FeralBaseChance { get; init; } = 0.35;

    [JsonPropertyName("feral_per_point_chance")]
    public double FeralPerPointChance { get; init; } = 0.02;

    [JsonPropertyName("overburn_breath_coeff")]
    public double OverburnBreathCoeff { get; init; } = 0.55;
}

/// <summary>
/// Base multiplicative stat scalars for Dragon Chassis &amp; Ally-Resonance Hybrids (default 1.0).
/// </summary>
public sealed record DragonStatMultipliers
{
    [JsonPropertyName("hp")]
    public double Hp { get; init; } = 1.0;

    [JsonPropertyName("pwr")]
    public double Pwr { get; init; } = 1.0;

    [JsonPropertyName("def")]
    public double Def { get; init; } = 1.0;

    [JsonPropertyName("int")]
    public double Int { get; init; } = 1.0;

    [JsonPropertyName("mdef")]
    public double Mdef { get; init; } = 1.0;

    [JsonPropertyName("agl")]
    public double Agl { get; init; } = 1.0;

    public static DragonStatMultipliers Identity { get; } = new();

    public DragonStatMultipliers AddUniform(double delta) => new()
    {
        Hp = Hp + delta,
        Pwr = Pwr + delta,
        Def = Def + delta,
        Int = Int + delta,
        Mdef = Mdef + delta,
        Agl = Agl + delta
    };

    public DragonStatMultipliers Add(DragonStatDeltas deltas) => new()
    {
        Hp = Hp + deltas.Hp,
        Pwr = Pwr + deltas.Pwr,
        Def = Def + deltas.Def,
        Int = Int + deltas.Int,
        Mdef = Mdef + deltas.Mdef,
        Agl = Agl + deltas.Agl
    };

    public DragonStatMultipliers ClampMin(double min = 0.70) => new()
    {
        Hp = Math.Max(min, Hp),
        Pwr = Math.Max(min, Pwr),
        Def = Math.Max(min, Def),
        Int = Math.Max(min, Int),
        Mdef = Math.Max(min, Mdef),
        Agl = Math.Max(min, Agl)
    };
}

/// <summary>
/// Additive stat multiplier deltas for Affinities &amp; Catalysts (omitted fields default to 0.0).
/// </summary>
public sealed record DragonStatDeltas
{
    [JsonPropertyName("hp")]
    public double Hp { get; init; }

    [JsonPropertyName("pwr")]
    public double Pwr { get; init; }

    [JsonPropertyName("def")]
    public double Def { get; init; }

    [JsonPropertyName("int")]
    public double Int { get; init; }

    [JsonPropertyName("mdef")]
    public double Mdef { get; init; }

    [JsonPropertyName("agl")]
    public double Agl { get; init; }

    public static DragonStatDeltas Zero { get; } = new();
}

/// <summary>
/// Slot 1 — Dragon Aspect Chassis definition (§5.2, §10.3).
/// </summary>
public sealed record ChassisDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("unlocked_by_default")]
    public bool UnlockedByDefault { get; init; }

    [JsonPropertyName("is_bond_hybrid")]
    public bool IsBondHybrid { get; init; }

    [JsonPropertyName("stat_mults")]
    public DragonStatMultipliers? StatMults { get; init; } = DragonStatMultipliers.Identity;

    [JsonPropertyName("skill_ids")]
    public IReadOnlyList<string> SkillIds { get; init; } = [];

    [JsonPropertyName("palette")]
    public HeroPalette? Palette { get; init; }

    [JsonPropertyName("aura_hex")]
    public string? AuraHex { get; init; }
}

/// <summary>
/// Ally-Resonance Hybrid form activated by <c>chassis_bond</c> + living Front-Row partner (§5.2, §10.3).
/// </summary>
public sealed record AllyHybridDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("partner_hero_id")]
    public string PartnerHeroId { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("stat_mults")]
    public DragonStatMultipliers StatMults { get; init; } = DragonStatMultipliers.Identity;

    [JsonPropertyName("bond_rank2_bonus")]
    public double BondRank2Bonus { get; init; } = 0.05;

    [JsonPropertyName("counter_rate_mult")]
    public double CounterRateMult { get; init; } = 1.0;

    [JsonPropertyName("bonus_elements")]
    public IReadOnlyList<ElementType> BonusElements { get; init; } = [];

    [JsonPropertyName("skill_ids")]
    public IReadOnlyList<string> SkillIds { get; init; } = [];

    [JsonPropertyName("palette")]
    public HeroPalette? Palette { get; init; }

    [JsonPropertyName("aura_hex")]
    public string? AuraHex { get; init; }
}

/// <summary>
/// Slot 2 — Elemental Affinity definition (§5.2, §10.3).
/// </summary>
public sealed record AffinityDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("element")]
    public ElementType Element { get; init; }

    [JsonPropertyName("unlocked_by_default")]
    public bool UnlockedByDefault { get; init; }

    [JsonPropertyName("stat_bonus")]
    public DragonStatDeltas StatBonus { get; init; } = DragonStatDeltas.Zero;

    [JsonPropertyName("resist_element")]
    public ElementType ResistElement { get; init; }

    [JsonPropertyName("weak_element")]
    public ElementType WeakElement { get; init; }

    [JsonPropertyName("skill_id")]
    public string SkillId { get; init; } = string.Empty;

    [JsonPropertyName("palette")]
    public HeroPalette? Palette { get; init; }

    [JsonPropertyName("aura_hex")]
    public string? AuraHex { get; init; }
}

/// <summary>
/// Slot 3 — Catalyst transformation modifier definition (§5.2, §10.3).
/// </summary>
public sealed record CatalystDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("unlocked_by_default")]
    public bool UnlockedByDefault { get; init; }

    [JsonPropertyName("inverts_element_and_stats")]
    public bool InvertsElementAndStats { get; init; }

    [JsonPropertyName("auto_pass_feral")]
    public bool AutoPassFeral { get; init; }

    [JsonPropertyName("enables_two_step_catastrophe")]
    public bool EnablesTwoStepCatastrophe { get; init; }

    [JsonPropertyName("breath_coeff_bonus")]
    public double BreathCoeffBonus { get; init; }

    [JsonPropertyName("entry_strain_mult")]
    public double EntryStrainMult { get; init; } = 1.0;

    [JsonPropertyName("turn_strain_mult")]
    public double TurnStrainMult { get; init; } = 1.0;

    [JsonPropertyName("skill_strain_mult")]
    public double SkillStrainMult { get; init; } = 1.0;

    [JsonPropertyName("turn_strain_delta")]
    public int TurnStrainDelta { get; init; }

    [JsonPropertyName("bonus_crit")]
    public double BonusCrit { get; init; }

    [JsonPropertyName("stat_bonus")]
    public DragonStatDeltas StatBonus { get; init; } = DragonStatDeltas.Zero;

    [JsonPropertyName("palette")]
    public HeroPalette? Palette { get; init; }

    [JsonPropertyName("aura_hex")]
    public string? AuraHex { get; init; }
}
