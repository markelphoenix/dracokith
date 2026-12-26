using System.Text.Json.Serialization;

namespace Dracokith.Core.Models;

/// <summary>
/// Live status instance attached to a combatant (§3.4).
/// </summary>
public sealed class ActiveStatusInstance
{
    [JsonPropertyName("status_id")]
    public StatusId StatusId { get; set; }

    [JsonPropertyName("remaining_turns")]
    public int RemainingTurns { get; set; }

    [JsonPropertyName("source_actor_id")]
    public string? SourceActorId { get; set; }

    /// <summary>
    /// Barrier reduction percentage in [0.0, 1.0] (1.0 for <c>buff_ward_100</c>, 0.50 for <c>buff_barrier_50</c>, 0.35 for <c>buff_barrier_35</c>).
    /// </summary>
    [JsonPropertyName("barrier_pct")]
    public double BarrierPct { get; set; }
}

/// <summary>
/// Queued combat order submitted during Phase 0 for either a Front-Row hero or the 1 Back-Row Reserve Vent.
/// </summary>
public sealed class CombatOrder
{
    [JsonPropertyName("actor_id")]
    public string ActorId { get; set; } = string.Empty;

    [JsonPropertyName("actor_slot_index")]
    public int ActorSlotIndex { get; set; }

    [JsonPropertyName("is_player")]
    public bool IsPlayer { get; set; } = true;

    [JsonPropertyName("action_type")]
    public CombatActionType ActionType { get; set; }

    [JsonPropertyName("skill_id")]
    public string? SkillId { get; set; }

    [JsonPropertyName("item_id")]
    public string? ItemId { get; set; }

    [JsonPropertyName("target_id")]
    public string? TargetId { get; set; }

    [JsonPropertyName("target_index")]
    public int TargetIndex { get; set; } = -1;

    [JsonPropertyName("chassis_id")]
    public string? ChassisId { get; set; }

    [JsonPropertyName("affinity_id")]
    public string? AffinityId { get; set; }

    [JsonPropertyName("catalyst_id")]
    public string? CatalystId { get; set; }

    [JsonPropertyName("bond_partner_hero_id")]
    public string? BondPartnerHeroId { get; set; }

    [JsonPropertyName("reserved_strain_cost")]
    public int ReservedStrainCost { get; set; }
}

/// <summary>
/// Active 3-Slot Aspect Loom transformation state on Kael during combat (§5.1–§5.2).
/// </summary>
public sealed class DragonTransformState
{
    [JsonPropertyName("is_active")]
    public bool IsActive { get; set; }

    [JsonPropertyName("chassis_id")]
    public string? ChassisId { get; set; }

    [JsonPropertyName("affinity_id")]
    public string? AffinityId { get; set; }

    [JsonPropertyName("catalyst_id")]
    public string? CatalystId { get; set; }

    [JsonPropertyName("bond_partner_id")]
    public string? BondPartnerId { get; set; }

    [JsonPropertyName("bond_partner_saved_hp_pct")]
    public double BondPartnerSavedHpPct { get; set; } = 1.0;

    [JsonPropertyName("bond_partner_front_slot")]
    public int BondPartnerFrontSlot { get; set; } = -1;

    [JsonPropertyName("turns_active")]
    public int TurnsActive { get; set; }

    [JsonPropertyName("is_drained")]
    public bool IsDrained { get; set; }

    [JsonPropertyName("slot_count")]
    public int SlotCount { get; set; }

    [JsonPropertyName("resolved_element")]
    public ElementType ResolvedElement { get; set; } = ElementType.NonElemental;

    [JsonPropertyName("resolved_resist_element")]
    public ElementType? ResolvedResistElement { get; set; }

    [JsonPropertyName("resolved_weak_element")]
    public ElementType? ResolvedWeakElement { get; set; }

    [JsonPropertyName("resolved_multipliers")]
    public DragonStatMultipliers ResolvedMultipliers { get; set; } = DragonStatMultipliers.Identity;

    [JsonPropertyName("dragon_max_hp")]
    public int DragonMaxHp { get; set; }

    [JsonPropertyName("dragon_current_hp")]
    public int DragonCurrentHp { get; set; }

    [JsonPropertyName("human_saved_max_hp")]
    public int HumanSavedMaxHp { get; set; }

    [JsonPropertyName("active_dragon_skill_ids")]
    public List<string> ActiveDragonSkillIds { get; set; } = [];
}

/// <summary>
/// In-battle state for a single hero or enemy combatant.
/// </summary>
public sealed class CombatantState
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("definition_id")]
    public string DefinitionId { get; set; } = string.Empty;

    [JsonPropertyName("display_name")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("is_player")]
    public bool IsPlayer { get; set; }

    [JsonPropertyName("is_boss")]
    public bool IsBoss { get; set; }

    [JsonPropertyName("boss_archetype")]
    public BossArchetype? BossArchetype { get; set; }

    /// <summary>
    /// Hero lane slot [0..2 = Front, 3..5 = Back] or enemy formation index [0..N].
    /// </summary>
    [JsonPropertyName("slot_index")]
    public int SlotIndex { get; set; }

    [JsonPropertyName("level")]
    public int Level { get; set; } = 1;

    [JsonPropertyName("max_hp")]
    public int MaxHp { get; set; }

    [JsonPropertyName("effective_max_hp")]
    public int EffectiveMaxHp { get; set; }

    [JsonPropertyName("current_hp")]
    public int CurrentHp { get; set; }

    [JsonPropertyName("max_ap")]
    public int MaxAp { get; set; }

    [JsonPropertyName("current_ap")]
    public int CurrentAp { get; set; }

    [JsonPropertyName("pwr")]
    public int Pwr { get; set; }

    [JsonPropertyName("def")]
    public int Def { get; set; }

    [JsonPropertyName("int")]
    public int Int { get; set; }

    [JsonPropertyName("mdef")]
    public int Mdef { get; set; }

    [JsonPropertyName("agl")]
    public int Agl { get; set; }

    [JsonPropertyName("lck")]
    public int Lck { get; set; }

    [JsonPropertyName("equipment_weight")]
    public int EquipmentWeight { get; set; }

    [JsonPropertyName("base_counter_rate")]
    public double BaseCounterRate { get; set; }

    [JsonPropertyName("back_row_cp_rate")]
    public double BackRowCpRate { get; set; }

    [JsonPropertyName("is_merged")]
    public bool IsMerged { get; set; }

    [JsonPropertyName("is_dragon")]
    public bool IsDragon { get; set; }

    [JsonPropertyName("is_guarding")]
    public bool IsGuarding { get; set; }

    /// <summary>
    /// Grants +25% DEF/MDEF for the current round upon voluntary Dragon Revert (§5.1).
    /// </summary>
    [JsonPropertyName("has_revert_def_bonus")]
    public bool HasRevertDefBonus { get; set; }

    [JsonPropertyName("ex_cooldown_rounds")]
    public int ExCooldownRounds { get; set; }

    [JsonPropertyName("round_priority_bonus")]
    public int RoundPriorityBonus { get; set; }

    [JsonPropertyName("skill_cooldowns")]
    public Dictionary<string, int> SkillCooldowns { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("reserve_assist_used_this_round")]
    public bool ReserveAssistUsedThisRound { get; set; }

    [JsonPropertyName("reserve_assist_cooldown_rounds")]
    public int ReserveAssistCooldownRounds { get; set; }

    [JsonPropertyName("statuses")]
    public List<ActiveStatusInstance> Statuses { get; set; } = [];

    [JsonPropertyName("status_buildups")]
    public Dictionary<string, int> StatusBuildups { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("current_phase_index")]
    public int CurrentPhaseIndex { get; set; }

    [JsonPropertyName("flat_barrier_value")]
    public int FlatBarrierValue { get; set; }

    [JsonPropertyName("disrupt_meter")]
    public int DisruptMeter { get; set; }

    [JsonPropertyName("disrupt_threshold")]
    public int DisruptThreshold { get; set; } = 100;

    [JsonPropertyName("is_charging_ultimate")]
    public bool IsChargingUltimate { get; set; }

    [JsonPropertyName("telegraphed_skill_id")]
    public string? TelegraphedSkillId { get; set; }

    [JsonPropertyName("boss_turn_counter")]
    public int BossTurnCounter { get; set; }

    [JsonPropertyName("is_scanned")]
    public bool IsScanned { get; set; }

    [JsonPropertyName("element_affinities")]
    public Dictionary<ElementType, ElementAffinity> ElementAffinities { get; set; } = [];

    [JsonIgnore]
    public bool IsAlive => CurrentHp > 0;

    [JsonIgnore]
    public bool IsFrontRow => IsPlayer && SlotIndex is >= 0 and <= 2;

    [JsonIgnore]
    public bool IsBackRow => IsPlayer && SlotIndex is >= 3 and <= 5;

    public bool HasStatus(StatusId statusId)
    {
        for (int i = 0; i < Statuses.Count; i++)
        {
            if (Statuses[i].StatusId == statusId && Statuses[i].RemainingTurns != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Non-additive active barrier percentage resolved as <c>Max(b.BarrierPct)</c> clamped [0.0, 1.0] (§3.4).
    /// </summary>
    [JsonIgnore]
    public double ActiveBarrierPct
    {
        get
        {
            double max = 0.0;
            for (int i = 0; i < Statuses.Count; i++)
            {
                ActiveStatusInstance s = Statuses[i];
                if (s.RemainingTurns == 0)
                {
                    continue;
                }

                double pct = s.BarrierPct > 0.0 ? s.BarrierPct : CanonicalStatusIds.GetBarrierPct(s.StatusId);
                if (pct > max)
                {
                    max = pct;
                }
            }

            return Math.Clamp(max, 0.0, 1.0);
        }
    }
}

/// <summary>
/// Structured per-action entry appended to <see cref="CombatState.RoundLog"/> during battle execution.
/// </summary>
public sealed record CombatLogEntry
{
    [JsonPropertyName("round_number")]
    public int RoundNumber { get; init; }

    [JsonPropertyName("phase")]
    public CombatPhase Phase { get; init; }

    [JsonPropertyName("actor_id")]
    public string? ActorId { get; init; }

    [JsonPropertyName("target_id")]
    public string? TargetId { get; init; }

    [JsonPropertyName("action_name")]
    public string ActionName { get; init; } = string.Empty;

    [JsonPropertyName("damage_or_heal")]
    public int DamageOrHeal { get; init; }

    [JsonPropertyName("is_crit")]
    public bool IsCrit { get; init; }

    [JsonPropertyName("is_weak")]
    public bool IsWeak { get; init; }

    [JsonPropertyName("is_barrier_blocked")]
    public bool IsBarrierBlocked { get; init; }

    [JsonPropertyName("is_ward_blocked")]
    public bool IsWardBlocked { get; init; }

    [JsonPropertyName("combo_name")]
    public string? ComboName { get; init; }

    [JsonPropertyName("strain_delta")]
    public int StrainDelta { get; init; }

    [JsonPropertyName("message")]
    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// Complete serializable in-battle state covering 1–6 active heroes, enemies, Aspect Loom transform,
/// Strain reservation, 4-phase lifecycle, queued orders, and combat log.
/// </summary>
public sealed class CombatState
{
    [JsonPropertyName("encounter_pack_id")]
    public string EncounterPackId { get; set; } = string.Empty;

    [JsonPropertyName("zone_id")]
    public string ZoneId { get; set; } = string.Empty;

    [JsonPropertyName("difficulty_preset")]
    public DifficultyPreset DifficultyPreset { get; set; } = DifficultyPreset.Normal;

    [JsonPropertyName("active_formation")]
    public FormationType ActiveFormation { get; set; } = FormationType.Standard;

    [JsonPropertyName("active_meal_id")]
    public string? ActiveMealId { get; set; }

    [JsonPropertyName("heroes")]
    public List<CombatantState> Heroes { get; set; } = [];

    [JsonPropertyName("front_indices")]
    public int[] FrontIndices { get; set; } = [PartyState.EmptySlot, PartyState.EmptySlot, PartyState.EmptySlot];

    [JsonPropertyName("back_indices")]
    public int[] BackIndices { get; set; } = [PartyState.EmptySlot, PartyState.EmptySlot, PartyState.EmptySlot];

    [JsonPropertyName("enemies")]
    public List<CombatantState> Enemies { get; set; } = [];

    /// <summary>
    /// Current live Battle Strain [0..100], initialized from <c>PartyState.DelveLingeringStrain</c> (§5.1).
    /// </summary>
    [JsonPropertyName("active_strain")]
    public int ActiveStrain { get; set; }

    [JsonPropertyName("dragon")]
    public DragonTransformState Dragon { get; set; } = new();

    [JsonPropertyName("phase")]
    public CombatPhase Phase { get; set; } = CombatPhase.CommandInput;

    [JsonPropertyName("round_number")]
    public int RoundNumber { get; set; } = 1;

    [JsonPropertyName("is_ambush_ex")]
    public bool IsAmbushEx { get; set; }

    [JsonPropertyName("is_front_collapsed")]
    public bool IsFrontCollapsed { get; set; }

    /// <summary>
    /// Strain reserved by queued Phase 0 Kith Arts / Reserve Vent to prevent double-spend (§5.1).
    /// </summary>
    [JsonPropertyName("reserved_strain")]
    public int ReservedStrain { get; set; }

    [JsonPropertyName("queued_front_orders")]
    public CombatOrder?[] QueuedFrontOrders { get; set; } = new CombatOrder?[3];

    [JsonPropertyName("queued_reserve_vent")]
    public CombatOrder? QueuedReserveVent { get; set; }

    [JsonPropertyName("round_combo_hit_counter")]
    public int RoundComboHitCounter { get; set; }

    [JsonPropertyName("round_combo_step_count")]
    public int RoundComboStepCount { get; set; }

    [JsonPropertyName("round_combo_damage_total")]
    public int RoundComboDamageTotal { get; set; }

    [JsonPropertyName("par_rounds")]
    public int ParRounds { get; set; } = 2;

    [JsonPropertyName("had_any_combo_chain")]
    public bool HadAnyComboChain { get; set; }

    [JsonPropertyName("round_log")]
    public List<CombatLogEntry> RoundLog { get; set; } = [];

    [JsonPropertyName("outcome")]
    public CombatOutcome Outcome { get; set; } = CombatOutcome.Ongoing;

    [JsonPropertyName("allow_reserve_lanes")]
    public bool AllowReserveLanes { get; set; } = true;

    [JsonPropertyName("allow_elemental_combos")]
    public bool AllowElementalCombos { get; set; } = true;

    [JsonPropertyName("allow_kith_resonance")]
    public bool AllowKithResonance { get; set; } = true;

    [JsonIgnore]
    internal ProgressionState? BoundProgression { get; set; }

    [JsonIgnore]
    public bool IsReserveLanesAllowed =>
        BoundProgression?.HasFeature(CanonicalFeatureFlags.ReserveLanes) ?? AllowReserveLanes;

    [JsonIgnore]
    public bool IsElementalCombosAllowed =>
        BoundProgression?.HasFeature(CanonicalFeatureFlags.ElementalCombos) ?? AllowElementalCombos;

    [JsonIgnore]
    public bool IsKithResonanceAllowed =>
        BoundProgression?.HasFeature(CanonicalFeatureFlags.KithResonance) ?? AllowKithResonance;

    [JsonIgnore]
    public StrainBand CurrentStrainBand => CombatDomainHelpers.GetStrainBand(ActiveStrain);

    [JsonIgnore]
    public int AvailableStrain => Math.Max(0, ActiveStrain - ReservedStrain);
}
