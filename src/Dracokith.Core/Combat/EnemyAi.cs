using System.Text.Json;
using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Dracokith.Core.Rng;

namespace Dracokith.Core.Combat;

/// <summary>
/// Configurable tactics modes for <c>enemy_practice_golem</c> supporting both canonical <c>haven.json</c> IDs
/// and descriptive arena mode aliases.
/// </summary>
public enum PracticeGolemMode
{
    Neutral,
    PassiveDummy,
    CounterTester,
    FlatBarrier100,
    DisruptTest
}

/// <summary>
/// Decision selected by <see cref="EnemyAi"/> for a living enemy combatant in Phase 2.
/// </summary>
public sealed record EnemyAiDecision
{
    public string EnemyId { get; init; } = string.Empty;
    public string? SkillId { get; init; }
    public bool IsPassTurn { get; init; }
    public bool StartsTelegraphCharge { get; init; }
    public string? TelegraphedReleaseSkillId { get; init; }
    public bool ReleasesTelegraphCharge { get; init; }
    public bool SummonsAdds { get; init; }
    public string? SummonEnemyId { get; init; }
    public int SummonCount { get; init; }
    public CombatantState? TargetHero { get; init; }
    public string Reason { get; init; } = string.Empty;
}

/// <summary>
/// Result of evaluating Honest Phase Pips for a boss combatant (§8).
/// </summary>
public sealed record BossPhaseTransition
{
    public bool Transitioned { get; init; }
    public int PreviousPhaseIndex { get; init; }
    public int NewPhaseIndex { get; init; }
    public int NewFlatBarrierValue { get; init; }
    public bool ShouldTriggerPhaseSummon { get; init; }
    public string? SummonEnemyId { get; init; }
    public int SummonCount { get; init; }
}

/// <summary>
/// Result of checking <c>boss_mire_broodmother</c> elemental-reactive triggers (Water mite heal / Spore Cloud detonation).
/// </summary>
public sealed record SwarmReactionResult
{
    public bool WaterHealedAdds { get; init; }
    public int AddHealAmountPerMite { get; init; }
    public IReadOnlyList<string> HealedAddIds { get; init; } = [];
    public bool DetonatedSporeCloud { get; init; }
    public int DetonationBonusDamage { get; init; }
    public bool StrippedSwarmShield { get; init; }
}

/// <summary>
/// Data-driven AI evaluator for all Valley/Ruins enemies, <c>enemy_practice_golem</c> (all training modes),
/// and all 3 contrasting Boss archetypes (<c>boss_mire_broodmother</c>, <c>boss_aegis_warden</c>,
/// <c>boss_hollow_arbiter</c>) with Honest Phase Pips (§8, §10.4).
/// </summary>
public static class EnemyAi
{
    private const int MaxActiveSporeMites = 2;

    /// <summary>
    /// Parses a practice golem mode string (from <c>HavenState.PracticeGolemMode</c> or test input).
    /// Supports both <c>haven.json</c> canonical strings (<c>neutral</c>, <c>flat_barrier_100</c>, <c>disrupt_test</c>)
    /// and descriptive aliases (<c>passive_dummy</c>, <c>counter_tester</c>, <c>barrier_tester</c>).
    /// </summary>
    public static PracticeGolemMode ParsePracticeGolemMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            return PracticeGolemMode.Neutral;
        }

        return mode.Trim().ToLowerInvariant() switch
        {
            "passive_dummy" or "passive" => PracticeGolemMode.PassiveDummy,
            "counter_tester" or "counter" => PracticeGolemMode.CounterTester,
            "flat_barrier_100" or "barrier_tester" or "barrier" => PracticeGolemMode.FlatBarrier100,
            "disrupt_test" or "disrupt" => PracticeGolemMode.DisruptTest,
            _ => PracticeGolemMode.Neutral
        };
    }

    /// <summary>
    /// Configures <c>enemy_practice_golem</c> initial combat properties for the active mode (§8).
    /// </summary>
    public static void ConfigurePracticeGolem(CombatantState golem, string? modeString)
    {
        ArgumentNullException.ThrowIfNull(golem);

        PracticeGolemMode mode = ParsePracticeGolemMode(modeString);
        golem.FlatBarrierValue = mode == PracticeGolemMode.FlatBarrier100 ? 100 : 0;
        golem.DisruptThreshold = 100;
        golem.DisruptMeter = 0;
        golem.IsChargingUltimate = false;
        golem.TelegraphedSkillId = null;
    }

    /// <summary>
    /// Initializes an enemy combatant's starting Flat Barrier, Phase index, and Disrupt threshold from its definition.
    /// </summary>
    public static void InitializeEnemyCombatant(
        CombatantState enemy,
        EnemyDefinition def,
        string? practiceGolemMode = null)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        ArgumentNullException.ThrowIfNull(def);

        enemy.CurrentPhaseIndex = 0;
        enemy.DisruptMeter = 0;
        enemy.DisruptThreshold = Math.Max(1, def.DisruptThreshold);
        enemy.IsChargingUltimate = false;
        enemy.TelegraphedSkillId = null;
        enemy.BossTurnCounter = 0;

        if (def.BossArchetype == BossArchetype.PracticeGolem)
        {
            ConfigurePracticeGolem(enemy, practiceGolemMode);
        }
        else if (def.FlatBarrierByPhase.Count > 0)
        {
            enemy.FlatBarrierValue = Math.Max(0, def.FlatBarrierByPhase[0]);
        }
        else
        {
            enemy.FlatBarrierValue = 0;
        }
    }

    /// <summary>
    /// Evaluates Honest Phase Pips after damage is dealt to a boss (§8).
    /// Never hides HP or creates fake invulnerability gates; updates <c>CurrentPhaseIndex</c> and
    /// phase-indexed <c>FlatBarrierValue</c> (e.g., <c>boss_aegis_warden</c>: 95 -&gt; 130 at 50% HP).
    /// </summary>
    public static BossPhaseTransition EvaluateBossPhaseTransition(
        CombatantState enemy,
        EnemyDefinition def)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        ArgumentNullException.ThrowIfNull(def);

        int prevPhase = enemy.CurrentPhaseIndex;
        if (!enemy.IsAlive || def.PhasePips.Count == 0)
        {
            return new BossPhaseTransition
            {
                Transitioned = false,
                PreviousPhaseIndex = prevPhase,
                NewPhaseIndex = prevPhase,
                NewFlatBarrierValue = enemy.FlatBarrierValue
            };
        }

        int maxHp = Math.Max(1, enemy.EffectiveMaxHp > 0 ? enemy.EffectiveMaxHp : enemy.MaxHp);
        double hpRatio = (double)enemy.CurrentHp / maxHp;

        int targetPhase = 0;
        for (int i = 0; i < def.PhasePips.Count; i++)
        {
            if (hpRatio <= def.PhasePips[i])
            {
                targetPhase++;
            }
        }

        if (targetPhase <= prevPhase)
        {
            return new BossPhaseTransition
            {
                Transitioned = false,
                PreviousPhaseIndex = prevPhase,
                NewPhaseIndex = prevPhase,
                NewFlatBarrierValue = enemy.FlatBarrierValue
            };
        }

        enemy.CurrentPhaseIndex = targetPhase;

        if (def.FlatBarrierByPhase.Count > 0)
        {
            int barrierIdx = Math.Clamp(targetPhase, 0, def.FlatBarrierByPhase.Count - 1);
            enemy.FlatBarrierValue = Math.Max(0, def.FlatBarrierByPhase[barrierIdx]);
        }

        bool triggerPhaseSummon = def.BossArchetype == BossArchetype.ElementalReactiveSwarm &&
                                  !string.IsNullOrWhiteSpace(def.SummonEnemyId) &&
                                  def.SummonCount > 0;

        return new BossPhaseTransition
        {
            Transitioned = true,
            PreviousPhaseIndex = prevPhase,
            NewPhaseIndex = targetPhase,
            NewFlatBarrierValue = enemy.FlatBarrierValue,
            ShouldTriggerPhaseSummon = triggerPhaseSummon,
            SummonEnemyId = triggerPhaseSummon ? def.SummonEnemyId : null,
            SummonCount = triggerPhaseSummon ? def.SummonCount : 0
        };
    }

    /// <summary>
    /// Previews which skill an enemy intends to use this round without mutating enemy turn counters
    /// (used for Phase-0 Initiative Ribbon &amp; telegraph previews).
    /// </summary>
    public static string? PreviewNextSkillId(
        CombatantState enemy,
        CombatState state,
        BalanceDatabase db,
        string? practiceGolemMode = null)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(db);

        if (!enemy.IsAlive || !db.Enemies.TryGetValue(enemy.DefinitionId, out EnemyDefinition? def))
        {
            return null;
        }

        int nextTurn = enemy.BossTurnCounter + 1;
        return SelectSkillIdInternal(enemy, def, state, nextTurn, practiceGolemMode, out _, out _, out _, out _);
    }

    /// <summary>
    /// Evaluates and selects an enemy combatant's deterministic Phase-2 action and target (§8, §10.4).
    /// Advances <see cref="CombatantState.BossTurnCounter"/> by 1.
    /// </summary>
    public static EnemyAiDecision DecideAction(
        CombatantState enemy,
        CombatState state,
        BalanceDatabase db,
        IDeterministicRng rng,
        string? practiceGolemMode = null)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(rng);

        if (!enemy.IsAlive)
        {
            return new EnemyAiDecision { EnemyId = enemy.Id, IsPassTurn = true, Reason = "Defeated" };
        }

        if (!db.Enemies.TryGetValue(enemy.DefinitionId, out EnemyDefinition? def))
        {
            return new EnemyAiDecision { EnemyId = enemy.Id, IsPassTurn = true, Reason = "Missing definition" };
        }

        enemy.BossTurnCounter++;
        int turnNumber = enemy.BossTurnCounter;

        string? skillId = SelectSkillIdInternal(
            enemy,
            def,
            state,
            turnNumber,
            practiceGolemMode,
            out bool isPass,
            out bool startsCharge,
            out bool releasesCharge,
            out string? releaseSkillId);

        if (isPass || string.IsNullOrWhiteSpace(skillId))
        {
            return new EnemyAiDecision
            {
                EnemyId = enemy.Id,
                IsPassTurn = true,
                Reason = "Passive Dummy"
            };
        }

        bool summonsAdds = false;
        string? summonId = null;
        int summonCount = 0;

        if (db.Skills.TryGetValue(skillId, out SkillDefinition? chosenSkill) &&
            string.Equals(chosenSkill.TriggerCondition, "summon_spore_mites", StringComparison.Ordinal))
        {
            summonsAdds = true;
            summonId = def.SummonEnemyId ?? "enemy_spore_mite";
            summonCount = Math.Max(1, def.SummonCount);
        }

        // Select Front-Row target via FormationRules proportional aggro + safe 75%/25% taunt math.
        CombatantState? targetHero = null;
        if (chosenSkill is not null && chosenSkill.TargetScope == TargetScope.SingleEnemy)
        {
            if (def.BossArchetype == BossArchetype.PracticeGolem &&
                ParsePracticeGolemMode(practiceGolemMode) == PracticeGolemMode.CounterTester)
            {
                // Counter Tester still respects Taunt / Formation aggro, preferring Front Slot 0 when neutral.
                CombatantState? slot0 = FormationRules.GetHeroAtSlot(state, 0);
                bool anyTaunt = state.Heroes.Any(h => h.IsFrontRow && h.IsAlive && !h.IsMerged && h.HasStatus(StatusId.BuffTaunt));
                targetHero = (!anyTaunt && slot0 is not null && slot0.IsAlive && !slot0.IsMerged)
                    ? slot0
                    : FormationRules.SelectFrontTarget(state.ActiveFormation, state.Heroes, rng);
            }
            else
            {
                targetHero = FormationRules.SelectFrontTarget(state.ActiveFormation, state.Heroes, rng);
            }
        }

        return new EnemyAiDecision
        {
            EnemyId = enemy.Id,
            SkillId = skillId,
            IsPassTurn = false,
            StartsTelegraphCharge = startsCharge,
            TelegraphedReleaseSkillId = releaseSkillId,
            ReleasesTelegraphCharge = releasesCharge,
            SummonsAdds = summonsAdds,
            SummonEnemyId = summonId,
            SummonCount = summonCount,
            TargetHero = targetHero,
            Reason = startsCharge
                ? "Telegraph Charge"
                : releasesCharge
                    ? "Release Charge"
                    : summonsAdds
                        ? "Summon Swarm Adds"
                        : "Cycle Action"
        };
    }

    /// <summary>
    /// Evaluates <c>boss_mire_broodmother</c> elemental-reactive swarm triggers (§8, <c>data/enemies.json</c>):
    /// 1) Water hits heal living <c>enemy_spore_mite</c> adds for 120 HP;
    /// 2) <c>combo_fire_wind</c> / <c>combo_earth_fire</c> (T2 or T3) detonates Spore Cloud for +250 bonus AoE damage
    ///    and strips swarm defensive barriers/buffs.
    /// </summary>
    public static SwarmReactionResult EvaluateSwarmReactions(
        CombatState state,
        BalanceDatabase db,
        IReadOnlyList<ElementType> attackElements,
        string? triggeredComboId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(attackElements);

        CombatantState? broodmother = null;
        for (int i = 0; i < state.Enemies.Count; i++)
        {
            if (state.Enemies[i].IsAlive &&
                state.Enemies[i].BossArchetype == BossArchetype.ElementalReactiveSwarm)
            {
                broodmother = state.Enemies[i];
                break;
            }
        }

        if (broodmother is null || !db.Enemies.TryGetValue(broodmother.DefinitionId, out EnemyDefinition? def))
        {
            return new SwarmReactionResult();
        }

        int waterHealAmount = ReadIntProperty(def.AiPattern, "water_heals_adds_amount", 120);
        int detonateBonusDamage = ReadIntProperty(def.AiPattern, "detonate_bonus_damage", 250);
        HashSet<string> detonateComboIds = ReadStringSetProperty(
            def.AiPattern,
            "detonate_combo_ids",
            ["combo_fire_wind", "combo_fire_wind_t3", "combo_earth_fire", "combo_earth_fire_t3"]);

        bool waterHealed = false;
        var healedAddIds = new List<string>();
        bool hasWater = false;
        for (int i = 0; i < attackElements.Count; i++)
        {
            if (attackElements[i] == ElementType.Water)
            {
                hasWater = true;
                break;
            }
        }

        if (hasWater && waterHealAmount > 0)
        {
            for (int i = 0; i < state.Enemies.Count; i++)
            {
                CombatantState foe = state.Enemies[i];
                if (!foe.IsAlive || !string.Equals(foe.DefinitionId, "enemy_spore_mite", StringComparison.Ordinal))
                {
                    continue;
                }

                int maxHp = foe.EffectiveMaxHp > 0 ? foe.EffectiveMaxHp : foe.MaxHp;
                foe.CurrentHp = Math.Min(maxHp, foe.CurrentHp + waterHealAmount);
                healedAddIds.Add(foe.Id);
                waterHealed = true;
            }
        }

        bool detonated = !string.IsNullOrWhiteSpace(triggeredComboId) && detonateComboIds.Contains(triggeredComboId);
        bool strippedShield = false;
        if (detonated)
        {
            for (int i = 0; i < state.Enemies.Count; i++)
            {
                CombatantState foe = state.Enemies[i];
                if (!foe.IsAlive)
                {
                    continue;
                }

                foe.CurrentHp = Math.Max(0, foe.CurrentHp - detonateBonusDamage);
                if (foe.FlatBarrierValue > 0)
                {
                    foe.FlatBarrierValue = 0;
                    strippedShield = true;
                }

                if (StatusEngine.RemoveStatus(foe, StatusId.BuffAegis) ||
                    StatusEngine.RemoveStatus(foe, StatusId.BuffBarrier35) ||
                    StatusEngine.RemoveStatus(foe, StatusId.BuffBarrier50))
                {
                    strippedShield = true;
                }
            }
        }

        return new SwarmReactionResult
        {
            WaterHealedAdds = waterHealed,
            AddHealAmountPerMite = waterHealed ? waterHealAmount : 0,
            HealedAddIds = healedAddIds,
            DetonatedSporeCloud = detonated,
            DetonationBonusDamage = detonated ? detonateBonusDamage : 0,
            StrippedSwarmShield = strippedShield
        };
    }

    private static string? SelectSkillIdInternal(
        CombatantState enemy,
        EnemyDefinition def,
        CombatState state,
        int turnNumber,
        string? practiceGolemMode,
        out bool isPass,
        out bool startsCharge,
        out bool releasesCharge,
        out string? releaseSkillId)
    {
        isPass = false;
        startsCharge = false;
        releasesCharge = false;
        releaseSkillId = null;

        // 1) Practice Golem modes
        if (def.BossArchetype == BossArchetype.PracticeGolem)
        {
            PracticeGolemMode mode = ParsePracticeGolemMode(practiceGolemMode);
            if (mode == PracticeGolemMode.PassiveDummy)
            {
                isPass = true;
                return null;
            }

            if (mode == PracticeGolemMode.DisruptTest)
            {
                if (enemy.IsChargingUltimate)
                {
                    releasesCharge = true;
                    return enemy.TelegraphedSkillId ?? "skill_enemy_golem_tap";
                }

                if (turnNumber % 2 == 0)
                {
                    startsCharge = true;
                    releaseSkillId = "skill_enemy_golem_tap";
                    return "skill_enemy_golem_tap";
                }
            }

            return def.SkillIds.Count > 0 ? def.SkillIds[0] : "skill_enemy_golem_tap";
        }

        // 2) Boss 3: Status-Vulnerable Multi-Phase Duelist (boss_hollow_arbiter)
        if (def.BossArchetype == BossArchetype.StatusVulnerableDuelist)
        {
            string telegraphId = ReadStringProperty(def.AiPattern, "charge_telegraph_skill_id", "skill_enemy_arbiter_charge");
            string releaseId = ReadStringProperty(
                def.AiPattern,
                "charge_release_skill_id",
                def.ChargeSkillId ?? "skill_enemy_arbiter_judgment");
            string bindId = ReadStringProperty(def.AiPattern, "phase2_bind_skill_id", "skill_enemy_arbiter_bind");

            if (enemy.IsChargingUltimate)
            {
                releasesCharge = true;
                return enemy.TelegraphedSkillId ?? releaseId;
            }

            if (enemy.HasStatus(StatusId.StatusDisrupted))
            {
                return "skill_enemy_arbiter_slash";
            }

            int interval = def.ChargeIntervalTurns > 0 ? def.ChargeIntervalTurns : 3;
            if (turnNumber % interval == 0)
            {
                startsCharge = true;
                releaseSkillId = releaseId;
                return telegraphId;
            }

            int slotInCycle = (turnNumber - 1) % interval;
            if (slotInCycle == 0)
            {
                return enemy.CurrentPhaseIndex >= 1 ? bindId : "skill_enemy_arbiter_slash";
            }

            return "skill_codex_severing_gale";
        }

        // 3) Boss 1: Elemental-Reactive Swarm (boss_mire_broodmother)
        if (def.BossArchetype == BossArchetype.ElementalReactiveSwarm)
        {
            List<string> cycle = ReadCycleSkills(def);
            string chosen = PickCycleSkill(cycle, turnNumber);
            if (string.Equals(chosen, "skill_enemy_brood_spawn", StringComparison.Ordinal))
            {
                int aliveMites = CountLivingEnemiesByDef(state, def.SummonEnemyId ?? "enemy_spore_mite");
                bool onCooldown = enemy.SkillCooldowns.TryGetValue(chosen, out int cd) && cd > 0;
                if (onCooldown || aliveMites >= MaxActiveSporeMites)
                {
                    return (turnNumber % 2 == 0) ? "skill_codex_venom_mist" : "skill_enemy_brood_lash";
                }
            }

            return chosen;
        }

        // 4) Boss 2: Flat-Barrier Guardian (boss_aegis_warden)
        if (def.BossArchetype == BossArchetype.FlatBarrierGuardian)
        {
            List<string> cycle = ReadCycleSkills(def);
            string chosen = PickCycleSkill(cycle, turnNumber);
            if (enemy.SkillCooldowns.TryGetValue(chosen, out int cd) && cd > 0)
            {
                return "skill_enemy_warden_slam";
            }

            return chosen;
        }

        // 5) Standard data-driven Valley / Ruins enemy cycle
        List<string> standardCycle = ReadCycleSkills(def);
        if (standardCycle.Count == 0)
        {
            return null;
        }

        string selected = PickCycleSkill(standardCycle, turnNumber);
        if (enemy.SkillCooldowns.TryGetValue(selected, out int selectedCd) && selectedCd > 0)
        {
            for (int i = 0; i < standardCycle.Count; i++)
            {
                string fallback = standardCycle[i];
                if (!enemy.SkillCooldowns.TryGetValue(fallback, out int fcd) || fcd <= 0)
                {
                    return fallback;
                }
            }
        }

        return selected;
    }

    private static List<string> ReadCycleSkills(EnemyDefinition def)
    {
        var list = new List<string>();
        if (def.AiPattern is { ValueKind: JsonValueKind.Object } obj &&
            obj.TryGetProperty("cycle_skill_ids", out JsonElement arr) &&
            arr.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in arr.EnumerateArray())
            {
                string? sid = item.GetString();
                if (!string.IsNullOrWhiteSpace(sid))
                {
                    list.Add(sid);
                }
            }
        }

        if (list.Count == 0 && def.SkillIds.Count > 0)
        {
            list.AddRange(def.SkillIds);
        }

        return list;
    }

    private static string PickCycleSkill(IReadOnlyList<string> cycle, int turnNumber)
    {
        int index = Math.Max(0, turnNumber - 1) % cycle.Count;
        return cycle[index];
    }

    private static int CountLivingEnemiesByDef(CombatState state, string definitionId)
    {
        int count = 0;
        for (int i = 0; i < state.Enemies.Count; i++)
        {
            if (state.Enemies[i].IsAlive &&
                string.Equals(state.Enemies[i].DefinitionId, definitionId, StringComparison.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    private static int ReadIntProperty(JsonElement? json, string propertyName, int fallback)
    {
        if (json is { ValueKind: JsonValueKind.Object } obj &&
            obj.TryGetProperty(propertyName, out JsonElement prop) &&
            prop.TryGetInt32(out int val))
        {
            return val;
        }

        return fallback;
    }

    private static string ReadStringProperty(JsonElement? json, string propertyName, string fallback)
    {
        if (json is { ValueKind: JsonValueKind.Object } obj &&
            obj.TryGetProperty(propertyName, out JsonElement prop) &&
            prop.ValueKind == JsonValueKind.String)
        {
            string? s = prop.GetString();
            if (!string.IsNullOrWhiteSpace(s))
            {
                return s;
            }
        }

        return fallback;
    }

    private static HashSet<string> ReadStringSetProperty(
        JsonElement? json,
        string propertyName,
        IReadOnlyList<string> fallback)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (json is { ValueKind: JsonValueKind.Object } obj &&
            obj.TryGetProperty(propertyName, out JsonElement arr) &&
            arr.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in arr.EnumerateArray())
            {
                string? s = item.GetString();
                if (!string.IsNullOrWhiteSpace(s))
                {
                    set.Add(s);
                }
            }
        }

        if (set.Count == 0)
        {
            for (int i = 0; i < fallback.Count; i++)
            {
                set.Add(fallback[i]);
            }
        }

        return set;
    }
}
