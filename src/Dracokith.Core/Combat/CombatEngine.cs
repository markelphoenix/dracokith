using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.Rng;

namespace Dracokith.Core.Combat;

/// <summary>
/// Validation and queueing outcome for Phase-0 Front-Row orders and the Dedicated Back-Row Reserve Vent.
/// </summary>
public sealed record OrderQueueResult(
    bool Success,
    IReadOnlyList<string> Errors,
    int ReservedStrainAfter)
{
    public static OrderQueueResult Ok(int reservedStrainAfter) => new(true, [], reservedStrainAfter);
    public static OrderQueueResult Fail(string error, int reservedStrainAfter) => new(false, [error], reservedStrainAfter);
    public static OrderQueueResult Fail(IReadOnlyList<string> errors, int reservedStrainAfter) => new(false, errors, reservedStrainAfter);
}

/// <summary>
/// Full transparent inspection payload returned by Free <c>Scan</c> (0 AP, 0 turn cost, §7.1).
/// </summary>
public sealed record ScanActionResult
{
    public bool Success { get; init; }
    public string EnemyInstanceId { get; init; } = string.Empty;
    public string EnemyDefinitionId { get; init; } = string.Empty;
    public string EnemyName { get; init; } = string.Empty;
    public int CurrentHp { get; init; }
    public int MaxHp { get; init; }
    public int FlatBarrierValue { get; init; }
    public int DisruptMeter { get; init; }
    public int DisruptThreshold { get; init; }
    public int CurrentPhaseIndex { get; init; }
    public IReadOnlyList<double> PhasePips { get; init; } = [];
    public IReadOnlyDictionary<ElementType, ElementAffinity> ElementAffinities { get; init; } =
        new Dictionary<ElementType, ElementAffinity>();
    public IReadOnlyList<SkillInsightStatus> AzureRuneSkills { get; init; } = [];
    public bool WasNewlyScanned { get; init; }
    public IReadOnlyList<MentorFeatUnlock> UnlockedMentorFeats { get; init; } = [];
    public string? Error { get; init; }
}

/// <summary>
/// Summary of all post-battle rewards, KO Exhaustion updates, Delve Strain carryover,
/// Haven battle tick advancement, drops, Bestiary kills, and bond synergy (§2.1, §5.1, §9.3).
/// </summary>
public sealed record BattleEndSummary
{
    public CombatOutcome Outcome { get; init; }
    public int RoundsElapsed { get; init; }
    public int ParRounds { get; init; }
    public bool EarnedEfficiencyBonus { get; init; }
    public int BaseExpPerHero { get; init; }
    public int PartyXpBankAdded { get; init; }
    public int ZennyAwarded { get; init; }
    public IReadOnlyList<(string ItemId, int Quantity)> DroppedItems { get; init; } = [];
    public IReadOnlyList<string> ExhaustedHeroIds { get; init; } = [];
    public int CommittedDelveStrain { get; init; }
    public PartyExpAwardResult? ExpResult { get; init; }
    public HavenTickResult? HavenTickResult { get; init; }
    public IReadOnlyList<BondAwardResult> BondAwards { get; init; } = [];
}

/// <summary>
/// Full structured outcome returned by <see cref="CombatEngine.ExecuteRound"/> across Phases 1, 2, and 3.
/// </summary>
public sealed record RoundExecutionResult
{
    public int CompletedRoundNumber { get; init; }
    public CombatOutcome Outcome { get; init; }
    public bool ReserveVentExecuted { get; init; }
    public string? ReserveVentSkillId { get; init; }
    public IReadOnlyList<InitiativeRibbonEntry> ExecutedRibbon { get; init; } = [];
    public IReadOnlyList<ComboStepResolution> CombosTriggered { get; init; } = [];
    public IReadOnlyList<string> ExTurnActors { get; init; } = [];
    public IReadOnlyList<DotTickResult> DotTicks { get; init; } = [];
    public bool EmergencyVaultTriggered { get; init; }
    public BattleEndSummary? BattleEnd { get; init; }
}

/// <summary>
/// Pure deterministic 4-Phase Core Combat Engine for <c>dracokith</c> (zero Godot dependencies;
/// deterministic via <see cref="IDeterministicRng"/>). Integrates <see cref="FormationRules"/>,
/// <see cref="StatusEngine"/>, <see cref="ComboResolver"/>, <see cref="ExTurnCalculator"/>,
/// <see cref="EnemyAi"/>, <see cref="HeroStatCalculator"/>, <see cref="AspectLoomEngine"/>,
/// <see cref="StrainEngine"/>, <see cref="KithResonanceEngine"/>, <see cref="SkillCodexEngine"/>,
/// <see cref="MentorEngine"/>, <see cref="BondEngine"/>, and <see cref="HavenEngine"/> (§2–§8).
/// </summary>
public sealed class CombatEngine
{
    private sealed class RoundExecutionTracker
    {
        public bool SteadyHearthActive { get; set; }
        public HashSet<string> EarnedExTurnActorIds { get; } = new(StringComparer.Ordinal);
        public HashSet<string> AssistCooldownSetActorIds { get; } = new(StringComparer.Ordinal);
        public HashSet<string> VaultedThisRoundActorIds { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, HashSet<string>> SkillsPutOnCooldownByActor { get; } = new(StringComparer.Ordinal);
        public List<ComboStepResolution> CombosTriggered { get; } = [];
        public List<string> ExTurnActors { get; } = [];
        public List<DotTickResult> DotTicks { get; } = [];
        public bool EmergencyVaultTriggered { get; set; }
        public bool ReserveVentExecuted { get; set; }
        public string? ReserveVentSkillId { get; set; }

        public void MarkSkillPutOnCooldown(string actorId, string skillId)
        {
            if (!SkillsPutOnCooldownByActor.TryGetValue(actorId, out HashSet<string>? set))
            {
                set = new HashSet<string>(StringComparer.Ordinal);
                SkillsPutOnCooldownByActor[actorId] = set;
            }

            set.Add(skillId);
        }

        public IReadOnlySet<string>? GetSkillsPutOnCooldown(string actorId) =>
            SkillsPutOnCooldownByActor.TryGetValue(actorId, out HashSet<string>? set) ? set : null;
    }

    public CombatEngine(BalanceDatabase database, IDeterministicRng rng)
    {
        Database = database ?? throw new ArgumentNullException(nameof(database));
        Rng = rng ?? throw new ArgumentNullException(nameof(rng));
    }

    public BalanceDatabase Database { get; }
    public IDeterministicRng Rng { get; }

    /// <summary>
    /// Initializes a deterministic <see cref="CombatState"/> for <paramref name="encounterPackId"/>,
    /// pulling hero stats via <see cref="HeroStatCalculator"/>, initializing lingering Delve Strain,
    /// applying Difficulty multipliers, and configuring Boss/Practice Golem parameters (§1.4, §2, §5.1, §8).
    /// </summary>
    public CombatState StartBattle(
        GameState game,
        string encounterPackId,
        bool isAmbushEx = false,
        string? practiceGolemModeOverride = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (string.IsNullOrWhiteSpace(encounterPackId) ||
            !Database.EncounterPacks.TryGetValue(encounterPackId, out EncounterPackDefinition? pack))
        {
            throw new KeyNotFoundException($"Encounter pack '{encounterPackId}' was not found in BalanceDatabase.");
        }

        DifficultyPresetDefinition preset = Database.GetDifficultyPreset(game.DifficultyPreset);
        BondEngine.ResetBattleBondXpCaps(game);
        game.Party.EnsureSlotArraysNormalized();

        var state = new CombatState
        {
            EncounterPackId = pack.Id,
            ZoneId = pack.ZoneId,
            DifficultyPreset = game.DifficultyPreset,
            ActiveFormation = game.Party.ActiveFormation,
            ActiveMealId = game.Party.ActiveMealId,
            FrontIndices = [.. game.Party.FrontIndices],
            BackIndices = [.. game.Party.BackIndices],
            Phase = CombatPhase.CommandInput,
            RoundNumber = 1,
            IsAmbushEx = isAmbushEx,
            ParRounds = pack.ParRounds,
            Outcome = CombatOutcome.Ongoing
        };

        SyncProgressionFlags(game, state);
        StrainEngine.InitializeBattleStrain(game, state, Database.StrainRules.MaxCarryover);

        // Map party list indices -> combat slot indices (0..2 Front, 3..5 Back)
        var slotByPartyIdx = new Dictionary<int, int>();
        for (int s = 0; s < state.FrontIndices.Length; s++)
        {
            int partyIdx = state.FrontIndices[s];
            if (partyIdx >= 0 && partyIdx < game.Party.Heroes.Count)
            {
                slotByPartyIdx[partyIdx] = s;
            }
        }

        for (int b = 0; b < state.BackIndices.Length; b++)
        {
            int partyIdx = state.BackIndices[b];
            if (partyIdx >= 0 && partyIdx < game.Party.Heroes.Count)
            {
                slotByPartyIdx[partyIdx] = b + 3;
            }
        }

        for (int i = 0; i < game.Party.Heroes.Count; i++)
        {
            HeroRuntimeState heroRuntime = game.Party.Heroes[i];
            HeroDefinition heroDef = Database.Heroes[heroRuntime.HeroId];
            int slotIndex = slotByPartyIdx.TryGetValue(i, out int mappedSlot) ? mappedSlot : i;

            HeroCombatStatSnapshot snap = HeroStatCalculator.ComputeCombatSnapshot(
                Database, game, heroRuntime, state, combatant: null, includeFormation: false, includeRelayInheritance: false);

            var combatant = new CombatantState
            {
                Id = heroDef.Id,
                DefinitionId = heroDef.Id,
                DisplayName = heroDef.Name,
                IsPlayer = true,
                IsBoss = false,
                SlotIndex = slotIndex,
                Level = heroRuntime.Level,
                MaxHp = snap.BaseStats.Hp + snap.EquipmentBonuses.Hp,
                EffectiveMaxHp = snap.HumanEffectiveMaxHp,
                CurrentHp = Math.Clamp(heroRuntime.CurrentHp, 0, snap.HumanEffectiveMaxHp),
                MaxAp = snap.EffectiveMaxAp,
                CurrentAp = Math.Clamp(heroRuntime.CurrentAp, 0, snap.EffectiveMaxAp),
                Pwr = snap.BaseStats.Pwr + snap.EquipmentBonuses.Pwr,
                Def = snap.BaseStats.Def + snap.EquipmentBonuses.Def,
                Int = snap.BaseStats.Int + snap.EquipmentBonuses.Int,
                Mdef = snap.BaseStats.Mdef + snap.EquipmentBonuses.Mdef,
                Agl = snap.BaseStats.Agl + snap.EquipmentBonuses.Agl,
                Lck = snap.BaseStats.Lck + snap.EquipmentBonuses.Lck,
                EquipmentWeight = snap.EffectiveWeight,
                BaseCounterRate = heroDef.BaseCounterRate,
                BackRowCpRate = snap.EffectiveBackRowCpRate,
                ElementAffinities = HeroStatCalculator.BuildHumanElementAffinities(Database, game, state)
            };

            if (heroRuntime.HasDrained)
            {
                StatusEngine.ApplyStatus(combatant, StatusId.StatusDrained, duration: -1, sourceActorId: "delve_carryover");
                if (string.Equals(heroDef.Id, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal))
                {
                    state.Dragon.IsDrained = true;
                }
            }

            state.Heroes.Add(combatant);
        }

        // Count occurrences per enemy definition so single bosses keep clean IDs while duplicate pack foes get unique IDs.
        var defCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < pack.EnemyIds.Count; i++)
        {
            string eid = pack.EnemyIds[i];
            defCounts[eid] = (defCounts.TryGetValue(eid, out int c) ? c : 0) + 1;
        }

        if (!string.IsNullOrWhiteSpace(practiceGolemModeOverride))
        {
            game.Haven.PracticeGolemMode = practiceGolemModeOverride;
        }

        string effectiveGolemMode = game.Haven.PracticeGolemMode;
        for (int i = 0; i < pack.EnemyIds.Count; i++)
        {
            string enemyDefId = pack.EnemyIds[i];
            EnemyDefinition enemyDef = Database.Enemies[enemyDefId];
            string instanceId = defCounts[enemyDefId] == 1 ? enemyDefId : $"{enemyDefId}_{i}";
            CombatantState enemyCombatant = CreateEnemyCombatant(
                enemyDef,
                instanceId,
                slotIndex: i,
                preset,
                game.Party.ScannedEnemyIds.Contains(enemyDefId),
                effectiveGolemMode);
            state.Enemies.Add(enemyCombatant);
        }

        // Safety check: if battle begins with all 3 Front heroes KO'd and living Back-Row heroes, vault immediately.
        if (FormationRules.ShouldTriggerEmergencyVault(state))
        {
            FormationRules.ExecuteEmergencyVault(state);
        }

        return state;
    }

    /// <summary>
    /// Phase-0 Free Action: swaps any two hero slots [0..5] (0 AP, 0 turn cost; cannot swap a Merged Bond partner) (§2.2).
    /// </summary>
    public bool SwapSlots(CombatState state, int slotA, int slotB)
    {
        return FormationRules.TrySwapSlots(state, slotA, slotB);
    }

    /// <summary>
    /// Phase-0 Free Action overload synchronizing live progression feature flags from <paramref name="game"/>
    /// before executing <see cref="FormationRules.TrySwapSlots"/> (§2.2).
    /// </summary>
    public bool SwapSlots(GameState game, CombatState state, int slotA, int slotB)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(state);

        SyncProgressionFlags(game, state);
        return FormationRules.TrySwapSlots(state, slotA, slotB);
    }

    /// <summary>
    /// Phase-0 Free Action: switches the party's active formation (0 AP, 0 turn cost) (§2.3).
    /// </summary>
    public bool SwitchFormation(GameState game, CombatState state, FormationType formation)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(state);

        if (!game.Progression.HasFeature(CanonicalFeatureFlags.Formations))
        {
            return false;
        }

        if ((state.Heroes.Count <= 1 || game.Party.Heroes.Count <= 1) && formation != FormationType.Standard)
        {
            return false;
        }

        if (state.Phase != CombatPhase.CommandInput || state.Outcome != CombatOutcome.Ongoing)
        {
            return false;
        }

        state.ActiveFormation = formation;
        game.Party.ActiveFormation = formation;
        return true;
    }

    /// <summary>
    /// Phase-0 Free Action: <c>Scan</c> (0 AP, 0 turn cost) revealing exact HP, Honest Phase Pips,
    /// Elemental Affinities, Flat Barrier, Disrupt Meter, and Azure Rune Insight Pips (§7.1).
    /// </summary>
    public ScanActionResult ExecuteFreeScan(GameState game, CombatState state, int enemyIndex)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(state);

        if (!game.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex))
        {
            return new ScanActionResult
            {
                Success = false,
                Error = "Scan is not yet unlocked (requires feature_scan_codex)."
            };
        }

        if (enemyIndex < 0 || enemyIndex >= state.Enemies.Count)
        {
            return new ScanActionResult { Success = false, Error = $"Invalid enemy index {enemyIndex}." };
        }

        CombatantState enemy = state.Enemies[enemyIndex];
        if (!Database.Enemies.TryGetValue(enemy.DefinitionId, out EnemyDefinition? def))
        {
            return new ScanActionResult { Success = false, Error = $"Unknown enemy definition '{enemy.DefinitionId}'." };
        }

        enemy.IsScanned = true;
        ScanResult scan = SkillCodexEngine.RegisterScan(game, Database, def.Id);

        state.RoundLog.Add(new CombatLogEntry
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            ActorId = "party",
            TargetId = enemy.Id,
            ActionName = "Scan",
            Message = $"Scanned {enemy.DisplayName}: {enemy.CurrentHp}/{enemy.EffectiveMaxHp} HP, Flat Barrier {enemy.FlatBarrierValue}, Disrupt {enemy.DisruptMeter}/{enemy.DisruptThreshold}."
        });

        return new ScanActionResult
        {
            Success = scan.Success,
            EnemyInstanceId = enemy.Id,
            EnemyDefinitionId = def.Id,
            EnemyName = enemy.DisplayName,
            CurrentHp = enemy.CurrentHp,
            MaxHp = enemy.EffectiveMaxHp,
            FlatBarrierValue = enemy.FlatBarrierValue,
            DisruptMeter = enemy.DisruptMeter,
            DisruptThreshold = enemy.DisruptThreshold,
            CurrentPhaseIndex = enemy.CurrentPhaseIndex,
            PhasePips = def.PhasePips,
            ElementAffinities = new Dictionary<ElementType, ElementAffinity>(enemy.ElementAffinities),
            AzureRuneSkills = scan.AzureRuneSkills,
            WasNewlyScanned = scan.WasNewlyScanned,
            UnlockedMentorFeats = scan.UnlockedMentorFeats,
            Error = scan.Error
        };
    }

    /// <summary>
    /// Phase-0 Command Input: validates and queues an order for a Front-Row hero slot (0..2),
    /// enforcing Strain-Reservation so multiple Kith Arts / Vents cannot double-spend Strain (§4.1, §5.1).
    /// </summary>
    public OrderQueueResult QueueFrontOrder(
        GameState game,
        CombatState state,
        int frontSlotIndex,
        CombatOrder order)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(order);

        SyncProgressionFlags(game, state);

        if (state.Phase != CombatPhase.CommandInput || state.Outcome != CombatOutcome.Ongoing)
        {
            return OrderQueueResult.Fail("Orders can only be queued during Phase 0 (Command Input).", state.ReservedStrain);
        }

        if (frontSlotIndex is < 0 or > 2)
        {
            return OrderQueueResult.Fail($"Invalid Front-Row slot index {frontSlotIndex}.", state.ReservedStrain);
        }

        CombatantState? hero = FormationRules.GetHeroAtSlot(state, frontSlotIndex);
        if (hero is null || !hero.IsAlive || hero.IsMerged)
        {
            return OrderQueueResult.Fail($"Front-Row slot {frontSlotIndex} does not contain an active, unmerged hero.", state.ReservedStrain);
        }

        // Release any prior reservation on this slot before validating the new order.
        CombatOrder? previous = state.QueuedFrontOrders[frontSlotIndex];
        int previousReserved = previous?.ReservedStrainCost ?? 0;
        if (previousReserved > 0)
        {
            KithResonanceEngine.ReleaseReservedStrain(state, previousReserved);
        }

        void RestorePreviousOnFail()
        {
            if (previousReserved > 0)
            {
                KithResonanceEngine.ReserveStrain(state, game, previousReserved);
            }
        }

        int reservedStrain = 0;

        switch (order.ActionType)
        {
            case CombatActionType.Attack:
            case CombatActionType.Guard:
                break;

            case CombatActionType.Scan:
                if (!game.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex))
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail("Scan is not yet unlocked (requires feature_scan_codex).", state.ReservedStrain);
                }

                if (order.TargetIndex >= 0 && order.TargetIndex < state.Enemies.Count)
                {
                    ScanActionResult scanRes = ExecuteFreeScan(game, state, order.TargetIndex);
                    if (!scanRes.Success)
                    {
                        RestorePreviousOnFail();
                        return OrderQueueResult.Fail(scanRes.Error ?? "Scan failed.", state.ReservedStrain);
                    }
                }

                RestorePreviousOnFail();
                return OrderQueueResult.Ok(state.ReservedStrain);

            case CombatActionType.Flee:
                if (Database.EncounterPacks.TryGetValue(state.EncounterPackId, out EncounterPackDefinition? pack) &&
                    pack.IsBossEncounter)
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail("Cannot flee from a Boss encounter.", state.ReservedStrain);
                }

                break;

            case CombatActionType.Transform:
                if (!game.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom))
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail("Dragon Aspect Loom Transform is not yet unlocked (requires feature_dragon_loom).", state.ReservedStrain);
                }

                if (!string.Equals(hero.DefinitionId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal))
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail("Only Kael can invoke the 3-Slot Aspect Loom Transform.", state.ReservedStrain);
                }

                AspectSplicePreview preview = AspectLoomEngine.PreviewSplice(
                    Database,
                    game,
                    state,
                    order.ChassisId ?? string.Empty,
                    order.AffinityId,
                    order.CatalystId,
                    order.BondPartnerHeroId);

                if (!preview.IsValid)
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail(preview.ValidationErrors, state.ReservedStrain);
                }

                break;

            case CombatActionType.Revert:
                if (!hero.IsDragon || !state.Dragon.IsActive)
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail("Revert is only available while Kael is in Dragon Form.", state.ReservedStrain);
                }

                break;

            case CombatActionType.KithArt:
            {
                if (!game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance))
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail("Kith Resonance Arts are not yet unlocked (requires feature_kith_resonance).", state.ReservedStrain);
                }

                if (hero.IsDragon)
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail($"Dragon Form '{hero.DisplayName}' cannot use Kith Arts.", state.ReservedStrain);
                }

                KithArtValidationResult kithVal = KithResonanceEngine.ValidateKithArtOrder(
                    Database, state, hero.DefinitionId, order.SkillId ?? string.Empty, game);
                if (!kithVal.IsValid || kithVal.Skill is null)
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail(kithVal.Errors, state.ReservedStrain);
                }

                if (!IsValidKithArtSkill(kithVal.Skill))
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail($"Skill '{kithVal.Skill.Id}' cannot be cast as a Kith Art.", state.ReservedStrain);
                }

                if (!KithResonanceEngine.ReserveStrain(state, game, kithVal.RequiredStrain))
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail("Insufficient unreserved Strain for Kith Art.", state.ReservedStrain);
                }

                reservedStrain = kithVal.RequiredStrain;
                break;
            }

            case CombatActionType.Skill:
            {
                if (!game.Progression.HasFeature(CanonicalFeatureFlags.HeroSkills))
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail("Hero Skills are not yet unlocked (requires feature_hero_skills).", state.ReservedStrain);
                }

                if (string.IsNullOrWhiteSpace(order.SkillId) ||
                    !Database.Skills.TryGetValue(order.SkillId, out SkillDefinition? skill))
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail($"Unknown skill '{order.SkillId}'.", state.ReservedStrain);
                }

                if (skill.Category == SkillCategory.ReserveVent)
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail("Reserve Vents can only be queued by Back-Row heroes via QueueReserveVent.", state.ReservedStrain);
                }

                if (!IsDirectFrontCastableSkillCategory(skill.Category))
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail($"Skill '{skill.Id}' cannot be cast directly from the Front Row.", state.ReservedStrain);
                }

                if (skill.Category is SkillCategory.Dragon or SkillCategory.Hybrid &&
                    !game.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom))
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail("Dragon Aspect Loom skills are not yet unlocked (requires feature_dragon_loom).", state.ReservedStrain);
                }

                if ((skill.Category == SkillCategory.KithArt || skill.StrainCost > 0) &&
                    !game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance))
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail("Kith Resonance Arts are not yet unlocked (requires feature_kith_resonance).", state.ReservedStrain);
                }

                if (skill.Category is SkillCategory.Dragon or SkillCategory.Hybrid)
                {
                    if (!hero.IsDragon ||
                        state.Dragon?.IsActive != true ||
                        state.Dragon.ActiveDragonSkillIds is null ||
                        !state.Dragon.ActiveDragonSkillIds.Contains(skill.Id, StringComparer.Ordinal))
                    {
                        RestorePreviousOnFail();
                        return OrderQueueResult.Fail($"Dragon Form cannot use skill '{skill.Id}'.", state.ReservedStrain);
                    }
                }
                else if (hero.IsDragon)
                {
                    if (state.Dragon?.IsActive != true ||
                        state.Dragon.ActiveDragonSkillIds is null ||
                        !state.Dragon.ActiveDragonSkillIds.Contains(skill.Id, StringComparer.Ordinal))
                    {
                        RestorePreviousOnFail();
                        return OrderQueueResult.Fail($"Dragon Form cannot use skill '{skill.Id}'.", state.ReservedStrain);
                    }
                }
                else if (skill.Category == SkillCategory.KithArt)
                {
                    KithArtValidationResult kv = KithResonanceEngine.ValidateKithArtOrder(
                        Database, state, hero.DefinitionId, skill.Id, game);
                    if (!kv.IsValid)
                    {
                        RestorePreviousOnFail();
                        return OrderQueueResult.Fail(kv.Errors, state.ReservedStrain);
                    }
                }
                else
                {
                    IReadOnlyList<string> available = SkillCodexEngine.GetHeroAvailableCombatSkills(game, Database, hero.DefinitionId);
                    if (!available.Contains(skill.Id, StringComparer.Ordinal))
                    {
                        RestorePreviousOnFail();
                        return OrderQueueResult.Fail($"Hero '{hero.DisplayName}' does not have skill '{skill.Id}' equipped.", state.ReservedStrain);
                    }
                }

                if (hero.SkillCooldowns.TryGetValue(skill.Id, out int cd) && cd > 0)
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail($"Skill '{skill.Name}' is on cooldown ({cd} turn(s) remaining).", state.ReservedStrain);
                }

                if (hero.CurrentAp < skill.ApCost)
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail($"Insufficient AP for '{skill.Name}' ({hero.CurrentAp}/{skill.ApCost}).", state.ReservedStrain);
                }

                if (skill.StrainCost > 0)
                {
                    if (!KithResonanceEngine.ReserveStrain(state, game, skill.StrainCost))
                    {
                        RestorePreviousOnFail();
                        return OrderQueueResult.Fail($"Insufficient unreserved Strain for '{skill.Name}' ({state.AvailableStrain}/{skill.StrainCost}).", state.ReservedStrain);
                    }

                    reservedStrain = skill.StrainCost;
                }

                break;
            }

            case CombatActionType.Item:
            {
                if (string.IsNullOrWhiteSpace(order.ItemId))
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail("Item order requires a valid item_id.", state.ReservedStrain);
                }

                bool isCombatItem = Database.Consumables.ContainsKey(order.ItemId) || Database.FishSpecies.ContainsKey(order.ItemId);
                if (!isCombatItem)
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail($"Item '{order.ItemId}' cannot be used in combat.", state.ReservedStrain);
                }

                int alreadyQueuedCount = 0;
                for (int s = 0; s < 3; s++)
                {
                    if (s == frontSlotIndex) continue;
                    if (state.QueuedFrontOrders[s] is { ActionType: CombatActionType.Item } other &&
                        string.Equals(other.ItemId, order.ItemId, StringComparison.Ordinal))
                    {
                        alreadyQueuedCount++;
                    }
                }

                if (game.Party.GetItemCount(order.ItemId) <= alreadyQueuedCount)
                {
                    RestorePreviousOnFail();
                    return OrderQueueResult.Fail($"No remaining stock of '{order.ItemId}' in inventory.", state.ReservedStrain);
                }

                break;
            }

            default:
                RestorePreviousOnFail();
                return OrderQueueResult.Fail($"Unsupported Front-Row action type '{order.ActionType}'.", state.ReservedStrain);
        }

        order.ActorId = hero.Id;
        order.ActorSlotIndex = frontSlotIndex;
        order.IsPlayer = true;
        order.ReservedStrainCost = reservedStrain;
        state.QueuedFrontOrders[frontSlotIndex] = order;

        return OrderQueueResult.Ok(state.ReservedStrain);
    }

    /// <summary>
    /// Phase-0 Command Input: validates and queues the 1 optional Dedicated Back-Row Reserve Vent
    /// for Phase-1 execution (strictly before Phase-2 Initiative sorting &amp; Dragon turn start) (§4.1, §5.1, §6.2).
    /// </summary>
    public OrderQueueResult QueueReserveVent(
        GameState game,
        CombatState state,
        string heroId,
        string ventSkillId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(state);

        if (state.Phase != CombatPhase.CommandInput || state.Outcome != CombatOutcome.Ongoing)
        {
            return OrderQueueResult.Fail("Reserve Vent can only be queued during Phase 0 (Command Input).", state.ReservedStrain);
        }

        SyncProgressionFlags(game, state);

        if (!game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes))
        {
            return OrderQueueResult.Fail("Back-Row Reserve Vents are not yet unlocked (requires feature_reserve_lanes).", state.ReservedStrain);
        }

        if (!game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance))
        {
            return OrderQueueResult.Fail("Reserve Vents require Kith Resonance (requires feature_kith_resonance).", state.ReservedStrain);
        }

        CombatOrder? previous = state.QueuedReserveVent;
        int prevReserved = previous?.ReservedStrainCost ?? 0;
        if (prevReserved > 0)
        {
            KithResonanceEngine.ReleaseReservedStrain(state, prevReserved);
        }

        ReserveVentValidationResult validation = KithResonanceEngine.ValidateReserveVentOrder(
            Database, state, heroId, ventSkillId, game, ignoreExistingQueuedVent: true);

        if (!validation.IsValid || validation.Skill is null)
        {
            if (prevReserved > 0)
            {
                KithResonanceEngine.ReserveStrain(state, game, prevReserved);
            }

            return OrderQueueResult.Fail(validation.Errors, state.ReservedStrain);
        }

        if (!KithResonanceEngine.ReserveStrain(state, game, validation.RequiredStrain))
        {
            if (prevReserved > 0)
            {
                KithResonanceEngine.ReserveStrain(state, game, prevReserved);
            }

            return OrderQueueResult.Fail("Insufficient unreserved Strain for Reserve Vent.", state.ReservedStrain);
        }

        CombatantState actor = HeroStatCalculator.FindHeroCombatant(state, heroId)!;
        state.QueuedReserveVent = new CombatOrder
        {
            ActorId = actor.Id,
            ActorSlotIndex = actor.SlotIndex,
            IsPlayer = true,
            ActionType = CombatActionType.ReserveVent,
            SkillId = validation.Skill.Id,
            ReservedStrainCost = validation.RequiredStrain
        };

        return OrderQueueResult.Ok(state.ReservedStrain);
    }

    public void ClearFrontOrder(CombatState state, int frontSlotIndex)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (frontSlotIndex is < 0 or > 2)
        {
            return;
        }

        CombatOrder? existing = state.QueuedFrontOrders[frontSlotIndex];
        if (existing is not null)
        {
            KithResonanceEngine.ReleaseReservedStrain(state, existing.ReservedStrainCost);
            state.QueuedFrontOrders[frontSlotIndex] = null;
        }
    }

    public void ClearReserveVent(CombatState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.QueuedReserveVent is not null)
        {
            KithResonanceEngine.ReleaseReservedStrain(state, state.QueuedReserveVent.ReservedStrainCost);
            state.QueuedReserveVent = null;
        }
    }

    /// <summary>
    /// Phase-0 Live Preview: computes the deterministic Phase-2 Initiative Ribbon and glowing
    /// Chain Bracket Previews (including simulated Phase-1 Reserve Vent Haste / Priority effects) (§4.1–§4.2).
    /// </summary>
    public RoundInitiativePreview PreviewRound(GameState game, CombatState state)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(state);

        SyncProgressionFlags(game, state);

        MealBuffSpec meal = HeroStatCalculator.GetActiveMealBuffs(Database, game, state);
        Dictionary<string, string?> plannedEnemySkills = BuildEnemySkillPreviewMap(game, state);
        return ComboResolver.PreviewInitiativeAndChains(state, Database, plannedEnemySkills, meal.AllStatsMult);
    }

    /// <summary>
    /// Executes the locked 4-Phase Round Lifecycle (§4.1 &amp; #52):
    /// Phase 1 (Dedicated Reserve Vent) -&gt; Phase 2 (Main Initiative Ribbon, Dragon Turn-Start Hook, Combos,
    /// Counters, Guard-Observe, Weakness-Break, Enemy AI, Emergency Vault) -&gt; Phase 3 (Speed EX Turns,
    /// DoT Ticks, Back-Row CP Regen, End-of-Round Passive Assists, Duration/Cooldown Decrements).
    /// Optional <paramref name="exTurnOrderSelector"/> allows UI/tests to choose a custom Speed EX Turn order;
    /// when null, Speed EX Turns execute a free basic <c>Attack</c>.
    /// </summary>
    public RoundExecutionResult ExecuteRound(
        GameState game,
        CombatState state,
        Func<CombatantState, CombatState, CombatOrder?>? exTurnOrderSelector = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(state);

        SyncProgressionFlags(game, state);

        if (state.Outcome != CombatOutcome.Ongoing)
        {
            return new RoundExecutionResult
            {
                CompletedRoundNumber = state.RoundNumber,
                Outcome = state.Outcome
            };
        }

        int currentRound = state.RoundNumber;
        var tracker = new RoundExecutionTracker();
        MealBuffSpec meal = HeroStatCalculator.GetActiveMealBuffs(Database, game, state);
        DifficultyPresetDefinition preset = Database.GetDifficultyPreset(state.DifficultyPreset);

        // =========================================================================
        // PHASE 1: Dedicated Pre-Action Back-Row Reserve Vent (strictly BEFORE Initiative & Dragon turn start!)
        // =========================================================================
        state.Phase = CombatPhase.ReserveVent;
        ExecutePhase1ReserveVent(game, state, meal, preset, tracker);

        if (CheckBattleEnd(game, state, out BattleEndSummary? p1End))
        {
            return BuildRoundResult(currentRound, state.Outcome, [], tracker, p1End);
        }

        // =========================================================================
        // PHASE 2: Main Initiative Ribbon Execution
        // =========================================================================
        state.Phase = CombatPhase.MainInitiative;
        state.RoundComboHitCounter = 0;
        state.RoundComboStepCount = 0;
        state.RoundComboDamageTotal = 0;

        // Pre-activate Guard stance for any Front-Row hero who queued Guard so Guard mitigation
        // and Guard-Observe Azure Rune learning work even against faster enemies (§7.1).
        for (int slot = 0; slot < 3; slot++)
        {
            CombatantState? frontHero = FormationRules.GetHeroAtSlot(state, slot);
            if (frontHero is not null &&
                frontHero.IsAlive &&
                !frontHero.IsMerged &&
                state.QueuedFrontOrders[slot]?.ActionType == CombatActionType.Guard)
            {
                frontHero.IsGuarding = true;
            }
        }

        Dictionary<string, string?> plannedEnemySkills = BuildEnemySkillPreviewMap(game, state);
        List<InitiativeRibbonEntry> ribbon = ComboResolver.BuildInitiativeRibbon(
            state, Database, plannedEnemySkills, meal.AllStatsMult, previewPhase1Vent: false).ToList();

        var chain = new ComboChainContext();

        for (int i = 0; i < ribbon.Count; i++)
        {
            if (state.Outcome != CombatOutcome.Ongoing)
            {
                break;
            }

            InitiativeRibbonEntry entry = ribbon[i];
            if (entry.IsPlayer)
            {
                ExecuteFrontHeroTurn(game, state, entry, chain, meal, preset, tracker);

                if (state.Outcome == CombatOutcome.Ongoing && i + 1 < ribbon.Count)
                {
                    bool priorityChanged = false;
                    for (int j = i + 1; j < ribbon.Count; j++)
                    {
                        InitiativeRibbonEntry nextEntry = ribbon[j];
                        if (!nextEntry.IsPlayer)
                        {
                            continue;
                        }

                        CombatantState? nextHero = FormationRules.GetHeroAtSlot(state, nextEntry.SlotOrEnemyIndex);
                        if (nextHero is not null && nextHero.RoundPriorityBonus != nextEntry.RoundPriorityBonus)
                        {
                            ribbon[j] = nextEntry with { RoundPriorityBonus = nextHero.RoundPriorityBonus };
                            priorityChanged = true;
                        }
                    }

                    if (priorityChanged)
                    {
                        ribbon.Sort(
                            i + 1,
                            ribbon.Count - (i + 1),
                            Comparer<InitiativeRibbonEntry>.Create(ComboResolver.CompareInitiativeEntries));
                    }
                }
            }
            else
            {
                ExecuteEnemyTurn(game, state, entry, chain, meal, preset, tracker);
            }

            if (CheckBattleEnd(game, state, out BattleEndSummary? p2End))
            {
                return BuildRoundResult(currentRound, state.Outcome, ribbon, tracker, p2End);
            }
        }

        // =========================================================================
        // PHASE 3: End of Round (Speed EX -> DoTs -> Back-Row CP -> Passive Assists -> Decrements)
        // =========================================================================
        state.Phase = CombatPhase.EndOfRound;

        // 3.1 Speed EX Turn evaluation & execution (§2.4)
        IReadOnlyList<ExTurnEvaluation> speedExEvals = ExTurnCalculator.EvaluateFrontRowSpeedExTurns(state, meal.AllStatsMult);
        for (int i = 0; i < speedExEvals.Count; i++)
        {
            if (state.Outcome != CombatOutcome.Ongoing)
            {
                break;
            }

            ExTurnEvaluation eval = speedExEvals[i];
            if (!eval.EarnsExTurn)
            {
                continue;
            }

            CombatantState? hero = FormationRules.GetHeroAtSlot(state, eval.HeroSlotIndex);
            if (hero is null || !hero.IsAlive || hero.IsMerged || !AnyEnemyAlive(state))
            {
                continue;
            }

            CombatOrder exOrder = exTurnOrderSelector?.Invoke(hero, state) ?? new CombatOrder
            {
                ActorId = hero.Id,
                ActorSlotIndex = hero.SlotIndex,
                IsPlayer = true,
                ActionType = CombatActionType.Attack,
                TargetIndex = FindFirstAliveEnemyIndex(state)
            };

            ExecuteBonusExTurn(game, state, hero, exOrder, meal, preset, tracker, exSourceLabel: "Speed EX Turn");

            if (CheckBattleEnd(game, state, out BattleEndSummary? exEnd))
            {
                return BuildRoundResult(currentRound, state.Outcome, ribbon, tracker, exEnd);
            }
        }

        // 3.2 DoT Ticks (dot_burn, dot_poison) (§3.3)
        ExecutePhase3DoTs(game, state, tracker);
        if (CheckBattleEnd(game, state, out BattleEndSummary? dotEnd))
        {
            return BuildRoundResult(currentRound, state.Outcome, ribbon, tracker, dotEnd);
        }

        // 3.3 Back-Row Concentration (CP) AP & HP Regen (§2.2)
        ExecutePhase3BackRowCpRegen(game, state);

        // 3.4 End-of-round Passive Reserve Assist (assist_nyssa_spore_mend) (§6.2)
        ExecutePhase3PassiveAssists(game, state, meal);

        // 3.5 Practice Golem auto-heal at end of round (§8)
        for (int i = 0; i < state.Enemies.Count; i++)
        {
            CombatantState enemy = state.Enemies[i];
            if (enemy.IsAlive &&
                Database.Enemies.TryGetValue(enemy.DefinitionId, out EnemyDefinition? enemyDef) &&
                enemyDef.AutoHealEndOfRound)
            {
                enemy.CurrentHp = enemy.EffectiveMaxHp;
            }
        }

        // 3.6 Decrement status durations, clear transient flags, and decrement cooldowns (§3.4, §4.1)
        for (int i = 0; i < state.Heroes.Count; i++)
        {
            CombatantState hero = state.Heroes[i];
            StatusEngine.DecrementRoundEndDurations(
                hero,
                skipExCooldownDecrement: tracker.EarnedExTurnActorIds.Contains(hero.Id),
                skipReserveAssistCooldownDecrement: tracker.AssistCooldownSetActorIds.Contains(hero.Id),
                skillsPutOnCooldownThisRound: tracker.GetSkillsPutOnCooldown(hero.Id),
                skipRattledDecrement: tracker.VaultedThisRoundActorIds.Contains(hero.Id));
        }

        for (int i = 0; i < state.Enemies.Count; i++)
        {
            CombatantState enemy = state.Enemies[i];
            StatusEngine.DecrementRoundEndDurations(
                enemy,
                skipExCooldownDecrement: false,
                skipReserveAssistCooldownDecrement: false,
                skillsPutOnCooldownThisRound: tracker.GetSkillsPutOnCooldown(enemy.Id));
        }

        // Clear orders, reservations, and non-bankable Opening Ambush EX flag; advance to next Phase 0.
        state.QueuedFrontOrders = new CombatOrder?[3];
        state.QueuedReserveVent = null;
        KithResonanceEngine.ClearAllReservedStrain(state);
        state.IsAmbushEx = false;
        state.RoundNumber++;
        state.Phase = CombatPhase.CommandInput;

        return BuildRoundResult(currentRound, state.Outcome, ribbon, tracker, battleEnd: null);
    }

    // =========================================================================
    // PHASE 1 IMPLEMENTATION
    // =========================================================================

    private void ExecutePhase1ReserveVent(
        GameState game,
        CombatState state,
        MealBuffSpec meal,
        DifficultyPresetDefinition preset,
        RoundExecutionTracker tracker)
    {
        CombatOrder? ventOrder = state.QueuedReserveVent;
        if (ventOrder is null || string.IsNullOrWhiteSpace(ventOrder.SkillId))
        {
            return;
        }

        if (!game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes) ||
            !game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance))
        {
            KithResonanceEngine.ReleaseReservedStrain(state, ventOrder.ReservedStrainCost);
            return;
        }

        CombatantState? actor = FormationRules.GetHeroAtSlot(state, ventOrder.ActorSlotIndex);
        if (actor is null || !actor.IsAlive || !actor.IsBackRow || actor.IsMerged || actor.IsDragon)
        {
            KithResonanceEngine.ReleaseReservedStrain(state, ventOrder.ReservedStrainCost);
            return;
        }

        if (!Database.Skills.TryGetValue(ventOrder.SkillId, out SkillDefinition? ventSkill))
        {
            KithResonanceEngine.ReleaseReservedStrain(state, ventOrder.ReservedStrainCost);
            return;
        }

        StrainConsumeResult consume = KithResonanceEngine.ConsumeStrain(
            state,
            game,
            ventSkill.StrainCost,
            releaseReservation: true,
            actorId: actor.Id,
            skillId: ventSkill.Id);

        if (!consume.Success)
        {
            // §5.1 Edge Case 4: Back-Row Vents cancel gracefully if Strain fell below cost beforehand.
            state.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = state.RoundNumber,
                Phase = CombatPhase.ReserveVent,
                ActorId = actor.Id,
                ActionName = ventSkill.Name,
                Message = $"{actor.DisplayName}'s {ventSkill.Name} cancelled due to insufficient Strain ({consume.StrainBefore}/{ventSkill.StrainCost})."
            });
            return;
        }

        tracker.ReserveVentExecuted = true;
        tracker.ReserveVentSkillId = ventSkill.Id;

        if (ventSkill.CooldownTurns > 0)
        {
            actor.SkillCooldowns[ventSkill.Id] = ventSkill.CooldownTurns;
            tracker.MarkSkillPutOnCooldown(actor.Id, ventSkill.Id);
        }

        if (ventSkill.ComboDmgBonus > 0.0 || ventSkill.KithDmgBonus > 0.0)
        {
            tracker.SteadyHearthActive = true;
        }

        bool hasChainConductor = MentorEngine.HeroHasCreed(game, Database, actor.DefinitionId, CanonicalCreedIds.ChainConductor);
        List<CombatantState> livingFront = GetLivingFrontHeroes(state);

        // Apply Round Priority Bonus (e.g. vent_torin_slipstream_vent +10 Phase-2 Priority!)
        if (ventSkill.RoundPriorityBonus != 0)
        {
            for (int i = 0; i < livingFront.Count; i++)
            {
                livingFront[i].RoundPriorityBonus += ventSkill.RoundPriorityBonus;
            }
        }

        // Apply Healing (strictly formHealMult = 1.00 for Back-Row Reserve Vents, §3.2 Step 5!)
        if (ventSkill.HealPctMaxHp > 0.0 || ventSkill.HealIntScale > 0.0 || ventSkill.FlatHeal > 0)
        {
            for (int i = 0; i < livingFront.Count; i++)
            {
                ApplyHealing(game, state, actor, livingFront[i], ventSkill, meal, isReserveVentOrAssist: true);
            }
        }

        // Apply AP Restore (vent_kael_steady_hearth +10%, vent_nyssa_root_grounding +15%)
        if (ventSkill.ApRestorePct > 0.0)
        {
            for (int i = 0; i < livingFront.Count; i++)
            {
                CombatantState ally = livingFront[i];
                int apGain = Math.Max(1, (int)Math.Ceiling(ally.MaxAp * ventSkill.ApRestorePct));
                ally.CurrentAp = Math.Min(ally.MaxAp, ally.CurrentAp + apGain);
            }
        }

        // Apply Cleanse (vent_lyra_serene_draft)
        if (ventSkill.CleanseCount > 0)
        {
            for (int i = 0; i < livingFront.Count; i++)
            {
                StatusEngine.Cleanse(livingFront[i], ventSkill.CleanseCount);
            }
        }

        // Apply Status Effects (handles target: "kael", "front_allies", or default FrontAllies)
        ApplyAllyScopedStatusEffects(state, actor, ventSkill.StatusEffects, ventSkill.TargetScope, hasChainConductor, defaultTargets: livingFront);

        // Offensive Reserve Vent (vent_juno_heat_sink: 1.10x 2-hit Fire AoE using Fixed Character Element!)
        if (ventSkill.DamageType is DamageCategory.Physical or DamageCategory.Magic or DamageCategory.Breath)
        {
            IReadOnlyList<ElementType> fixedElems = KithResonanceEngine.GetFixedSkillElements(Database, actor.DefinitionId, ventSkill);
            var ventRes = new ComboStepResolution
            {
                ResolutionType = ComboResolutionType.None,
                ComboStepIndex = 0,
                EffectiveElements = fixedElems
            };

            ExecutePlayerOffensiveSkill(
                game,
                state,
                actor,
                ventSkill,
                ventSkill,
                ventRes,
                chain: null,
                targetEnemyIndex: -1,
                meal,
                preset,
                tracker,
                kaelAssistActive: false);
        }

        if (!string.Equals(actor.DefinitionId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal))
        {
            BondEngine.RecordCombatSynergy(game, Database, actor.DefinitionId);
        }

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = state.RoundNumber,
            Phase = CombatPhase.ReserveVent,
            EventType = TelemetryEventType.ReserveVent,
            ActorId = actor.Id,
            SkillId = ventSkill.Id,
            Value = -consume.ConsumedAmount,
            StrainBefore = consume.StrainBefore,
            StrainAfter = consume.StrainAfter,
            Summary = $"{actor.DisplayName} executed Reserve Vent {ventSkill.Name} (-{consume.ConsumedAmount} Strain)."
        });

        state.RoundLog.Add(new CombatLogEntry
        {
            RoundNumber = state.RoundNumber,
            Phase = CombatPhase.ReserveVent,
            ActorId = actor.Id,
            ActionName = ventSkill.Name,
            StrainDelta = -consume.ConsumedAmount,
            Message = $"{actor.DisplayName} vented {consume.ConsumedAmount} Strain with {ventSkill.Name} in Phase 1."
        });
    }

    // =========================================================================
    // PHASE 2 PLAYER EXECUTION
    // =========================================================================

    private void ExecuteFrontHeroTurn(
        GameState game,
        CombatState state,
        InitiativeRibbonEntry entry,
        ComboChainContext chain,
        MealBuffSpec meal,
        DifficultyPresetDefinition preset,
        RoundExecutionTracker tracker)
    {
        CombatantState? actor = FormationRules.GetHeroAtSlot(state, entry.SlotOrEnemyIndex);
        CombatOrder? order = entry.Order;
        if (actor is null ||
            order is null ||
            !string.Equals(actor.Id, entry.ActorId, StringComparison.Ordinal) ||
            !actor.IsAlive ||
            actor.IsMerged)
        {
            if (order is not null && order.ReservedStrainCost > 0)
            {
                KithResonanceEngine.ReleaseReservedStrain(state, order.ReservedStrainCost);
            }

            return;
        }

        // Guard was already activated at Phase 2 start; log and preserve chain for subsequent allies.
        if (order.ActionType == CombatActionType.Guard)
        {
            actor.IsGuarding = true;
            state.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = state.RoundNumber,
                Phase = CombatPhase.MainInitiative,
                ActorId = actor.Id,
                ActionName = "Guard",
                Message = $"{actor.DisplayName} took a Guard stance (50% damage mitigation + Azure Rune observation)."
            });
            return;
        }

        // Kael's individual Phase-2 Dragon Turn-Start Lifecycle Hook (strictly after Phase 1 Reserve Vent, §4.1 & §5.1)
        CombatOrder effectiveOrder = order;
        if (actor.IsDragon && state.Dragon.IsActive)
        {
            if (effectiveOrder.ActionType == CombatActionType.Revert)
            {
                AspectLoomEngine.Revert(Database, game, state, applyDefensiveStance: true);
                chain.Reset();
                return;
            }

            DragonTurnStartResult turnStart = StrainEngine.ApplyDragonTurnStart(Database, game, state, Rng);
            if (turnStart.TriggeredOverburn)
            {
                HandlePostOverburnChecks(game, state);
                chain.Reset();
                return;
            }

            if (turnStart.AutoRevertedZeroAp)
            {
                // Reverted to human form because AP hit 0: if queued skill was Dragon-only, fall back to basic Attack.
                if (effectiveOrder.ActionType == CombatActionType.Skill &&
                    !string.IsNullOrWhiteSpace(effectiveOrder.SkillId) &&
                    Database.Skills.TryGetValue(effectiveOrder.SkillId, out SkillDefinition? queuedSkill) &&
                    queuedSkill.Category is SkillCategory.Dragon or SkillCategory.Hybrid)
                {
                    effectiveOrder = new CombatOrder
                    {
                        ActorId = actor.Id,
                        ActorSlotIndex = actor.SlotIndex,
                        IsPlayer = true,
                        ActionType = CombatActionType.Attack,
                        TargetIndex = effectiveOrder.TargetIndex
                    };
                }
            }
            else if (turnStart.FeralCheckResult is { WentFeral: true } feral &&
                     !string.IsNullOrWhiteSpace(feral.ForcedSkillId))
            {
                // Feral Brink forces highest-power Dragon attack at random living enemy (never allies!).
                effectiveOrder = new CombatOrder
                {
                    ActorId = actor.Id,
                    ActorSlotIndex = actor.SlotIndex,
                    IsPlayer = true,
                    ActionType = CombatActionType.Skill,
                    SkillId = feral.ForcedSkillId,
                    TargetIndex = feral.ForcedTargetEnemyIndex,
                    TargetId = feral.ForcedTargetEnemyId
                };
            }
        }

        switch (effectiveOrder.ActionType)
        {
            case CombatActionType.Flee:
                state.Outcome = CombatOutcome.Fled;
                state.Phase = CombatPhase.BattleEnded;
                chain.Reset();
                state.RoundLog.Add(new CombatLogEntry
                {
                    RoundNumber = state.RoundNumber,
                    Phase = CombatPhase.MainInitiative,
                    ActorId = actor.Id,
                    ActionName = "Flee",
                    Message = "The party withdrew safely from combat."
                });
                return;

            case CombatActionType.Transform:
            {
                if (!game.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom))
                {
                    if (effectiveOrder.ReservedStrainCost > 0)
                    {
                        KithResonanceEngine.ReleaseReservedStrain(state, effectiveOrder.ReservedStrainCost);
                    }

                    chain.Reset();
                    return;
                }

                TransformResult transformRes = AspectLoomEngine.Transform(
                    Database,
                    game,
                    state,
                    effectiveOrder.ChassisId ?? string.Empty,
                    effectiveOrder.AffinityId,
                    effectiveOrder.CatalystId,
                    effectiveOrder.BondPartnerHeroId,
                    Rng);

                if (transformRes.Success && !string.IsNullOrWhiteSpace(effectiveOrder.BondPartnerHeroId))
                {
                    BondEngine.RecordCombatSynergy(game, Database, effectiveOrder.BondPartnerHeroId);
                }

                if (transformRes.OverburnResult?.Triggered == true)
                {
                    HandlePostOverburnChecks(game, state);
                }

                chain.Reset();
                return;
            }

            case CombatActionType.Revert:
                AspectLoomEngine.Revert(Database, game, state, applyDefensiveStance: true);
                chain.Reset();
                return;

            case CombatActionType.Item:
                ExecuteItemOrder(game, state, actor, effectiveOrder);
                chain.Reset();
                return;

            case CombatActionType.Attack:
            case CombatActionType.Skill:
            case CombatActionType.KithArt:
                ExecutePlayerCombatOrder(game, state, actor, effectiveOrder, chain, meal, preset, tracker);
                return;
        }
    }

    private void ExecutePlayerCombatOrder(
        GameState game,
        CombatState state,
        CombatantState actor,
        CombatOrder order,
        ComboChainContext chain,
        MealBuffSpec meal,
        DifficultyPresetDefinition preset,
        RoundExecutionTracker tracker)
    {
        CombatOrder resolvedOrder = SanitizeCombatOrderForProgression(game, state, actor, order, out SkillDefinition? baseSkill);

        // 1) Strain cost payment & §5.1 Edge Case 4 graceful fallback to basic Attack
        if (baseSkill is not null && baseSkill.StrainCost > 0)
        {
            StrainConsumeResult consume = KithResonanceEngine.ConsumeStrain(
                state,
                game,
                baseSkill.StrainCost,
                releaseReservation: true,
                actorId: actor.Id,
                skillId: baseSkill.Id);

            if (!consume.Success)
            {
                baseSkill = null;
                resolvedOrder = new CombatOrder
                {
                    ActorId = actor.Id,
                    ActorSlotIndex = actor.SlotIndex,
                    IsPlayer = true,
                    ActionType = CombatActionType.Attack,
                    TargetIndex = resolvedOrder.TargetIndex,
                    TargetId = resolvedOrder.TargetId
                };
            }
        }
        else if (resolvedOrder.ReservedStrainCost > 0)
        {
            KithResonanceEngine.ReleaseReservedStrain(state, resolvedOrder.ReservedStrainCost);
        }

        // 2) AP cost payment (fallback to Attack if AP dropped below cost mid-round)
        if (baseSkill is not null && baseSkill.ApCost > 0)
        {
            if (actor.CurrentAp < baseSkill.ApCost)
            {
                baseSkill = null;
                resolvedOrder = new CombatOrder
                {
                    ActorId = actor.Id,
                    ActorSlotIndex = actor.SlotIndex,
                    IsPlayer = true,
                    ActionType = CombatActionType.Attack,
                    TargetIndex = order.TargetIndex,
                    TargetId = order.TargetId
                };
            }
            else
            {
                actor.CurrentAp -= baseSkill.ApCost;
            }
        }

        // 3) Cooldown tracking
        if (baseSkill is not null && baseSkill.CooldownTurns > 0)
        {
            actor.SkillCooldowns[baseSkill.Id] = baseSkill.CooldownTurns;
            tracker.MarkSkillPutOnCooldown(actor.Id, baseSkill.Id);
        }

        // 4) Companion Kith Art Bond synergy + Kael Back-Row Passive Assist (assist_kael_ember_guard)
        bool kaelAssistActive = false;
        if (baseSkill is not null && baseSkill.Category == SkillCategory.KithArt)
        {
            BondEngine.RecordCombatSynergy(game, Database, actor.DefinitionId);

            CombatantState? kael = game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes)
                ? HeroStatCalculator.FindHeroCombatant(state, HeroStatCalculator.KaelHeroId)
                : null;
            if (kael is not null && kael.IsBackRow && kael.IsAlive && !kael.ReserveAssistUsedThisRound)
            {
                kaelAssistActive = true;
                kael.ReserveAssistUsedThisRound = true;
                int apBonus = Math.Max(1, (int)Math.Ceiling(kael.MaxAp * 0.05));
                kael.CurrentAp = Math.Min(kael.MaxAp, kael.CurrentAp + apBonus);

                game.Telemetry.Record(new TelemetryEvent
                {
                    RoundNumber = state.RoundNumber,
                    Phase = state.Phase,
                    EventType = TelemetryEventType.ReserveAssist,
                    ActorId = kael.Id,
                    TargetId = actor.Id,
                    SkillId = "assist_kael_ember_guard",
                    Value = apBonus,
                    StrainBefore = state.ActiveStrain,
                    StrainAfter = state.ActiveStrain,
                    Summary = $"Kael's Ember Guard boosted {actor.DisplayName}'s Kith Art (+10%) and restored {apBonus} AP."
                });
            }
        }

        // 5) 6-Tier Combo Resolution (§4.2)
        ComboStepResolution comboRes = game.Progression.HasFeature(CanonicalFeatureFlags.ElementalCombos)
            ? ComboResolver.ResolveAndAdvanceChain(chain, actor, resolvedOrder, baseSkill, state.Dragon, Database)
            : new ComboStepResolution
            {
                ResolutionType = ComboResolutionType.None,
                ComboStepIndex = 0,
                EffectiveElements = ComboResolver.GetEffectiveSkillElements(baseSkill, actor, state.Dragon)
            };

        if (comboRes.ComboStepIndex >= 1)
        {
            state.HadAnyComboChain = true;
        }

        state.RoundComboStepCount = Math.Max(state.RoundComboStepCount, chain.StepCount);

        if (comboRes.ResolutionType != ComboResolutionType.None)
        {
            tracker.CombosTriggered.Add(comboRes);
            game.Telemetry.Record(new TelemetryEvent
            {
                RoundNumber = state.RoundNumber,
                Phase = state.Phase,
                EventType = TelemetryEventType.Combo,
                ActorId = actor.Id,
                SkillId = comboRes.ComboId ?? baseSkill?.Id,
                ComboStep = comboRes.ComboStepIndex,
                ComboName = comboRes.ComboDisplayName,
                StrainBefore = state.ActiveStrain,
                StrainAfter = state.ActiveStrain,
                Summary = $"{actor.DisplayName} triggered {comboRes.ComboDisplayName} ({comboRes.ResolutionType}, step {comboRes.ComboStepIndex + 1})."
            });
        }

        SkillDefinition? activeSkill = (comboRes.ReplacesClosingSkill && comboRes.ReplacementSkill is not null)
            ? comboRes.ReplacementSkill
            : baseSkill;

        // Enforce Fixed Character Elements for companion Kith Arts when not replaced by a fusion/finisher
        if (activeSkill is not null &&
            !comboRes.ReplacesClosingSkill &&
            comboRes.ResolutionType != ComboResolutionType.ResonanceAmp &&
            activeSkill.Category == SkillCategory.KithArt)
        {
            IReadOnlyList<ElementType> fixedElems = KithResonanceEngine.GetFixedSkillElements(Database, actor.DefinitionId, activeSkill);
            comboRes = comboRes with { EffectiveElements = fixedElems };
        }

        bool hasChainConductor = MentorEngine.HeroHasCreed(game, Database, actor.DefinitionId, CanonicalCreedIds.ChainConductor);

        // 6) Execute Offensive or Support/Heal Action
        bool isOffensive = activeSkill is null ||
                           activeSkill.DamageType is DamageCategory.Physical or DamageCategory.Magic or DamageCategory.Breath;

        bool earnedStaggerExTurn = false;
        int staggerTargetEnemyIndex = -1;

        if (isOffensive)
        {
            (earnedStaggerExTurn, staggerTargetEnemyIndex) = ExecutePlayerOffensiveSkill(
                game,
                state,
                actor,
                baseSkill,
                activeSkill,
                comboRes,
                chain,
                resolvedOrder.TargetIndex,
                meal,
                preset,
                tracker,
                kaelAssistActive);

            // Radiant Amp or Radiant skill self-cleanse (skill_lyra_sunburst, kith_lyra_radiant_squall, skill_codex_prism_spark)
            int totalSelfCleanse = (activeSkill?.CleanseCount ?? 0) + comboRes.BonusSelfCleanseCount;
            if (totalSelfCleanse > 0)
            {
                StatusEngine.Cleanse(actor, totalSelfCleanse);
            }

            // Hybrid / Offensive secondary party heal or self heal (skill_hyb_aureole_gale, skill_codex_siphon_lure)
            if (activeSkill is not null &&
                (activeSkill.HealPctMaxHp > 0.0 || activeSkill.HealIntScale > 0.0 || activeSkill.FlatHeal > 0))
            {
                if (string.Equals(activeSkill.TriggerCondition, "heal_self", StringComparison.Ordinal))
                {
                    ApplyHealing(game, state, actor, actor, activeSkill, meal, isReserveVentOrAssist: false);
                }
                else
                {
                    List<CombatantState> frontAllies = GetLivingFrontHeroes(state);
                    for (int f = 0; f < frontAllies.Count; f++)
                    {
                        ApplyHealing(game, state, actor, frontAllies[f], activeSkill, meal, isReserveVentOrAssist: false);
                    }
                }
            }

            // Self-status effects on offensive skills (kith_torin_gale_rend, skill_brenna_taunt_slam, skill_codex_tailwind_step, skill_codex_aegis_pulse)
            if (activeSkill is not null && activeSkill.SelfStatusEffects.Count > 0)
            {
                ApplyAllyScopedStatusEffects(state, actor, activeSkill.SelfStatusEffects, TargetScope.Self, hasChainConductor, [actor]);
            }

            // Front-ally buffs attached to offensive skills (skill_hyb_aegis_quake -> front_allies buff_aegis)
            if (activeSkill is not null && activeSkill.StatusEffects.Count > 0)
            {
                List<StatusEffectSpec> allySpecs = activeSkill.StatusEffects
                    .Where(s => string.Equals(s.Target, "front_allies", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(s.Target, "self", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(s.Target, "kael", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (allySpecs.Count > 0)
                {
                    ApplyAllyScopedStatusEffects(state, actor, allySpecs, TargetScope.FrontAllies, hasChainConductor, GetLivingFrontHeroes(state));
                }
            }
        }
        else if (activeSkill is not null)
        {
            (earnedStaggerExTurn, staggerTargetEnemyIndex) = ExecutePlayerSupportOrHealSkill(
                game, state, actor, activeSkill, resolvedOrder, comboRes, meal, hasChainConductor);
        }

        // 7) Back-Row Passive Assist: assist_juno_covering_salvo (on >= 2-step Elemental Combo!)
        if (comboRes.IsElementalCombo && AnyEnemyAlive(state))
        {
            TryTriggerJunoCoveringSalvo(game, state, chain, meal, preset, tracker);
        }

        // 8) Mentor Feat Metrics (mentor_vess: elemental_combos_landed, unique_fusions_triggered, max_single_combo_damage)
        if (comboRes.IsElementalCombo)
        {
            MentorEngine.RecordFeatProgress(game, Database, CanonicalFeatMetrics.ElementalCombosLanded, 1);
        }

        if (comboRes.ResolutionType == ComboResolutionType.DirectionalFusion &&
            !string.IsNullOrWhiteSpace(comboRes.ComboId))
        {
            MentorEngine.RecordUniqueFusion(game, Database, comboRes.ComboId);
        }

        if (chain.StepCount >= 2 && chain.ChainDamageTotal > 0)
        {
            MentorEngine.RecordComboDamage(game, Database, chain.ChainDamageTotal);
        }

        // 9) Post-action Strain Gain (Dragon Arts, Hybrid Arts, skill_kael_resonance_spark)
        // Base skill Strain gain still applies even when closing step was replaced by a Catastrophe/Finisher/Fusion (§4.2),
        // gated so Stage 0-1 Resonance Spark never leaks Strain before DragonLoom/KithResonance unlock.
        if (baseSkill is not null &&
            baseSkill.StrainGain > 0 &&
            state.Outcome == CombatOutcome.Ongoing &&
            (game.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom) ||
             game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance)))
        {
            StrainGainSource gainSource = (actor.IsDragon && state.Dragon.IsActive)
                ? StrainGainSource.DragonSkill
                : StrainGainSource.HumanSkill;

            StrainChangeResult strainGain = StrainEngine.AddStrain(Database, game, state, baseSkill.StrainGain, gainSource, Rng);
            if (strainGain.TriggeredOverburn)
            {
                HandlePostOverburnChecks(game, state);
            }
        }

        // 10) Immediate Stagger/Disrupt Break EX Turn (§2.4, §3.3)
        if (earnedStaggerExTurn &&
            state.Outcome == CombatOutcome.Ongoing &&
            AnyEnemyAlive(state) &&
            ExTurnCalculator.CanEarnStaggerBreakExTurn(actor))
        {
            int targetIdx = (staggerTargetEnemyIndex >= 0 &&
                             staggerTargetEnemyIndex < state.Enemies.Count &&
                             state.Enemies[staggerTargetEnemyIndex].IsAlive)
                ? staggerTargetEnemyIndex
                : FindFirstAliveEnemyIndex(state);

            var staggerExOrder = new CombatOrder
            {
                ActorId = actor.Id,
                ActorSlotIndex = actor.SlotIndex,
                IsPlayer = true,
                ActionType = CombatActionType.Attack,
                TargetIndex = targetIdx
            };

            ExecuteBonusExTurn(game, state, actor, staggerExOrder, meal, preset, tracker, exSourceLabel: "Stagger-Break EX Turn");
        }
    }

    private (bool EarnedStaggerExTurn, int StaggerTargetIndex) ExecutePlayerOffensiveSkill(
        GameState game,
        CombatState state,
        CombatantState actor,
        SkillDefinition? baseSkill,
        SkillDefinition? activeSkill,
        ComboStepResolution comboRes,
        ComboChainContext? chain,
        int targetEnemyIndex,
        MealBuffSpec meal,
        DifficultyPresetDefinition preset,
        RoundExecutionTracker tracker,
        bool kaelAssistActive)
    {
        List<CombatantState> targets = ResolveEnemyTargets(state, activeSkill?.TargetScope ?? TargetScope.SingleEnemy, targetEnemyIndex);
        if (targets.Count == 0)
        {
            return (false, -1);
        }

        HeroRuntimeState? heroRuntime = game.Party.GetHero(actor.DefinitionId);
        HeroCombatStatSnapshot snap = heroRuntime is not null
            ? HeroStatCalculator.ComputeCombatSnapshot(Database, game, heroRuntime, state, actor)
            : CreateFallbackHeroSnapshot(actor, state, meal);

        StatusStatMultipliers actorStatusMults = StatusEngine.GetStatMultipliers(actor);
        CatalystDefinition? activeCatalyst = (actor.IsDragon && state.Dragon.IsActive)
            ? AspectLoomEngine.GetActiveCatalyst(Database, state)
            : null;

        double creedComboBonus = HasChainConductorInChain(game, actor, chain) ? 0.10 : 0.0;
        double comboMult = ComboResolver.ComputeComboMultiplier(
            comboRes.ComboStepIndex,
            creedComboBonus: creedComboBonus,
            mealComboBonus: meal.ComboDmgBonus,
            accessoryComboBonus: snap.EquipmentComboDmgBonus,
            ventComboBonus: tracker.SteadyHearthActive ? 0.10 : 0.0);

        double offenseBandMult = (actor.IsDragon && state.Dragon.IsActive)
            ? StrainEngine.GetDragonOffenseMultiplier(state.ActiveStrain, Database.StrainRules)
            : (baseSkill?.Category == SkillCategory.KithArt
                ? KithResonanceEngine.ComputeKithArtDamageMultiplier(game, actor.DefinitionId, kaelAssistActive, tracker.SteadyHearthActive)
                : 1.00);

        DamageCategory dmgCat = activeSkill?.DamageType ?? DamageCategory.Physical;
        double powerMult = activeSkill is not null ? activeSkill.PowerMult : 1.00;
        double armorPierce = activeSkill?.ArmorPiercePct ?? 0.0;
        double baseAcc = activeSkill?.BaseAccuracy ?? 1.00;
        int hitCount = Math.Max(1, activeSkill?.HitCount ?? 1);
        bool canCrit = activeSkill?.CanCrit ?? true;
        double bonusCrit = activeSkill?.BonusCrit ?? 0.0;
        double catalystCrit = activeCatalyst?.BonusCrit ?? 0.0;
        bool piercesFlatBarrier = (activeSkill?.PiercesFlatBarrier == true) ||
                                  StrainEngine.DoesDragonPierceFlatBarrier(state.ActiveStrain, actor.IsDragon, Database.StrainRules);

        bool earnedStaggerEx = false;
        int staggerTargetIdx = -1;
        int totalDamageAllTargets = 0;

        for (int t = 0; t < targets.Count; t++)
        {
            CombatantState target = targets[t];
            if (!target.IsAlive)
            {
                continue;
            }

            // Accuracy Check (§3.2 Step 4)
            double hitChance = Math.Clamp(baseAcc + snap.AccuracyBonus + actorStatusMults.AccuracyDelta, 0.15, 1.00);
            if (hitChance < 1.0 && Rng.NextDouble() >= hitChance)
            {
                state.RoundLog.Add(new CombatLogEntry
                {
                    RoundNumber = state.RoundNumber,
                    Phase = state.Phase,
                    ActorId = actor.Id,
                    TargetId = target.Id,
                    ActionName = activeSkill?.Name ?? "Attack",
                    DamageOrHeal = 0,
                    ComboName = comboRes.ComboDisplayName,
                    Message = $"{actor.DisplayName}'s {activeSkill?.Name ?? "Attack"} missed {target.DisplayName}."
                });
                continue;
            }

            double elemMult = ComputeBestElementMultiplier(target, comboRes.EffectiveElements);
            bool isWeak = elemMult >= 1.50;

            StatusStatMultipliers targetStatusMults = StatusEngine.GetStatMultipliers(target);
            double rawCore;

            if (dmgCat == DamageCategory.Breath && activeSkill is not null)
            {
                double effMdef = Math.Max(1.0, target.Mdef * targetStatusMults.TotalMdefMult * (1.0 - armorPierce));
                double breathBonus = activeSkill.IsOverburnShockwave ? 0.0 : (activeCatalyst?.BreathCoeffBonus ?? 0.0);
                rawCore = HeroStatCalculator.ComputeBreathRawCore(
                    actor.EffectiveMaxHp,
                    actor.CurrentHp,
                    activeSkill.BreathCoeff,
                    breathBonus,
                    effMdef,
                    activeSkill.IsOverburnShockwave);
            }
            else if (dmgCat == DamageCategory.Magic)
            {
                double offense = comboRes.UseMaxAtkOrInt
                    ? Math.Max(snap.EffectivePwr, snap.EffectiveInt)
                    : snap.EffectiveInt;
                double effMdef = Math.Max(1.0, target.Mdef * targetStatusMults.TotalMdefMult * (1.0 - armorPierce));
                rawCore = Math.Max(offense * 0.25, offense * 1.90 - effMdef * 0.80) * powerMult * comboRes.AmpPowerMult;
            }
            else
            {
                double effAtk = snap.EffectivePwr;
                double effDef = Math.Max(1.0, target.Def * targetStatusMults.TotalDefMult * (1.0 - armorPierce));
                rawCore = Math.Max(effAtk * 0.20, effAtk * 1.85 - effDef * 0.85) * powerMult * comboRes.AmpPowerMult;
            }

            bool guaranteedCrit = activeSkill?.GuaranteedCrit == true ||
                                  (string.Equals(activeSkill?.TriggerCondition, "guaranteed_crit_on_weak_or_disrupted", StringComparison.Ordinal) &&
                                   (isWeak || target.HasStatus(StatusId.StatusDisrupted)));

            bool isCrit;
            if (guaranteedCrit)
            {
                isCrit = true;
            }
            else if (canCrit)
            {
                double critChance = Math.Clamp(
                    0.05 + snap.EffectiveLck * 0.004 + bonusCrit + snap.EquipmentBonusCrit + catalystCrit,
                    0.0,
                    0.85);
                isCrit = Rng.NextDouble() < critChance;
            }
            else
            {
                isCrit = false;
            }

            double critMult = isCrit ? 1.50 : 1.00;
            double disruptedMult = targetStatusMults.IncomingDamageMult;
            double guardMult = target.IsGuarding ? 0.50 : 1.00;
            double barrierPctMult = (elemMult < 0.0) ? 1.00 : (1.00 - target.ActiveBarrierPct);
            double variance = 0.95 + 0.10 * Rng.NextDouble();

            double preBarrierDmg = rawCore
                                   * comboMult
                                   * critMult
                                   * elemMult
                                   * offenseBandMult
                                   * disruptedMult
                                   * guardMult
                                   * barrierPctMult
                                   * preset.PlayerDmgMult
                                   * variance;

            (int finalDmg, int absorbHeal, bool wardBlocked, bool barrierBlocked) =
                StatusEngine.ResolvePostBarrierDamage(target, elemMult, preBarrierDmg, piercesFlatBarrier);

            if (absorbHeal > 0)
            {
                target.CurrentHp = Math.Min(target.EffectiveMaxHp, target.CurrentHp + absorbHeal);
                state.RoundLog.Add(new CombatLogEntry
                {
                    RoundNumber = state.RoundNumber,
                    Phase = state.Phase,
                    ActorId = actor.Id,
                    TargetId = target.Id,
                    ActionName = activeSkill?.Name ?? "Attack",
                    DamageOrHeal = absorbHeal,
                    ComboName = comboRes.ComboDisplayName,
                    Message = $"{target.DisplayName} absorbed {activeSkill?.Name ?? "Attack"} for +{absorbHeal} HP."
                });
                continue;
            }

            if (finalDmg > 0)
            {
                int[] hitTicks = ComboResolver.SplitDamageAcrossHits(finalDmg, hitCount);
                target.CurrentHp = Math.Max(0, target.CurrentHp - finalDmg);
                totalDamageAllTargets += finalDmg;
                state.RoundComboHitCounter += hitTicks.Length;
                if (chain is not null)
                {
                    chain.ChainDamageTotal += finalDmg;
                    state.RoundComboDamageTotal = Math.Max(state.RoundComboDamageTotal, chain.ChainDamageTotal);
                }

                // Lifesteal (skill_drg_scale_fang: 20% drain)
                if (activeSkill is not null && activeSkill.LifestealPct > 0.0 && actor.IsAlive)
                {
                    int drainHeal = Math.Max(1, (int)Math.Round(finalDmg * activeSkill.LifestealPct, MidpointRounding.AwayFromZero));
                    actor.CurrentHp = Math.Min(actor.EffectiveMaxHp, actor.CurrentHp + drainHeal);
                }
            }

            game.Telemetry.Record(new TelemetryEvent
            {
                RoundNumber = state.RoundNumber,
                Phase = state.Phase,
                EventType = TelemetryEventType.Damage,
                ActorId = actor.Id,
                TargetId = target.Id,
                SkillId = activeSkill?.Id ?? "basic_attack",
                Value = finalDmg,
                StrainBefore = state.ActiveStrain,
                StrainAfter = state.ActiveStrain,
                ComboStep = comboRes.ComboStepIndex,
                ComboName = comboRes.ComboDisplayName,
                Summary = wardBlocked
                    ? $"{target.DisplayName} ward-blocked {activeSkill?.Name ?? "Attack"} (0 dmg)."
                    : barrierBlocked
                        ? $"{target.DisplayName}'s Flat Barrier ({target.FlatBarrierValue}) blocked {activeSkill?.Name ?? "Attack"} (0 dmg)."
                        : $"{actor.DisplayName} dealt {finalDmg} dmg to {target.DisplayName} with {activeSkill?.Name ?? "Attack"}."
            });

            state.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = state.RoundNumber,
                Phase = state.Phase,
                ActorId = actor.Id,
                TargetId = target.Id,
                ActionName = activeSkill?.Name ?? "Attack",
                DamageOrHeal = finalDmg,
                IsCrit = isCrit,
                IsWeak = isWeak,
                IsBarrierBlocked = barrierBlocked,
                IsWardBlocked = wardBlocked,
                ComboName = comboRes.ComboDisplayName,
                Message = wardBlocked
                    ? $"{target.DisplayName} nullified {activeSkill?.Name ?? "Attack"} with 100% Ward."
                    : barrierBlocked
                        ? $"{target.DisplayName}'s Flat Barrier ({target.FlatBarrierValue}) blocked {activeSkill?.Name ?? "Attack"}."
                        : $"{actor.DisplayName} hit {target.DisplayName} for {finalDmg} damage{(isWeak ? " (WEAK!)" : "")}{(isCrit ? " (CRIT!)" : "")}."
            });

            // Apply enemy-targeted statuses (only if not Immune/WardBlocked)
            if (activeSkill is not null && elemMult > 0.0 && !wardBlocked && target.IsAlive)
            {
                for (int s = 0; s < activeSkill.StatusEffects.Count; s++)
                {
                    StatusEffectSpec spec = activeSkill.StatusEffects[s];
                    if (string.Equals(spec.Target, "front_allies", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(spec.Target, "self", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(spec.Target, "kael", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    StatusApplicationResult applied = StatusEngine.ApplySkillStatusEffect(target, spec, actor.Id);
                    if (applied.Applied)
                    {
                        game.Telemetry.Record(new TelemetryEvent
                        {
                            RoundNumber = state.RoundNumber,
                            Phase = state.Phase,
                            EventType = TelemetryEventType.StatusApplied,
                            ActorId = actor.Id,
                            TargetId = target.Id,
                            SkillId = spec.StatusId,
                            Value = applied.ResultingDuration,
                            StrainBefore = state.ActiveStrain,
                            StrainAfter = state.ActiveStrain,
                            Summary = $"Applied {spec.StatusId} ({applied.ResultingDuration}t) to {target.DisplayName}."
                        });
                    }
                }
            }

            // Boss Disrupt Meter buildup & Stagger Break (§3.3)
            bool disruptTriggered = false;
            int totalDisrupt = (activeSkill?.DisruptBuildup ?? 0)
                             + comboRes.BonusDisruptBuildup
                             + (isWeak ? StatusEngine.WeakHitDisruptBuildup : 0);

            if (totalDisrupt > 0 && elemMult > 0.0 && !wardBlocked && target.IsAlive)
            {
                DisruptResult disrupt = StatusEngine.AddDisruptBuildup(target, totalDisrupt, actor.Id);
                if (disrupt.Triggered)
                {
                    disruptTriggered = true;
                    earnedStaggerEx = true;
                    staggerTargetIdx = state.Enemies.IndexOf(target);

                    game.Telemetry.Record(new TelemetryEvent
                    {
                        RoundNumber = state.RoundNumber,
                        Phase = state.Phase,
                        EventType = TelemetryEventType.DisruptBreak,
                        ActorId = actor.Id,
                        TargetId = target.Id,
                        SkillId = activeSkill?.Id,
                        Value = disrupt.ThresholdBefore,
                        StrainBefore = state.ActiveStrain,
                        StrainAfter = state.ActiveStrain,
                        Summary = $"{target.DisplayName} Disrupted!{(disrupt.CancelledCharge ? " Cancelled charged ultimate!" : "")} Next threshold: {disrupt.ThresholdAfter}."
                    });

                    RecordWeaknessBreakInsight(game, state, actor, target);
                }
            }

            // Weakness-Break deterministic Codex learning (§7.1)
            if (isWeak)
            {
                RecordWeaknessBreakInsight(game, state, actor, target);
            }

            // Back-Row Passive Assist: assist_torin_shadow_snap (on enemy Weak or Disrupted!)
            if ((isWeak || disruptTriggered) && target.IsAlive)
            {
                TryTriggerTorinShadowSnap(game, state, target, meal, preset);
            }

            // Honest Boss Phase Pip Evaluation (§8)
            CheckBossPhaseTransition(state, target, preset, game);
        }

        // Boss 1: boss_mire_broodmother Elemental-Reactive Swarm triggers (Water mite heal / Spore Cloud detonation)
        SwarmReactionResult swarm = EnemyAi.EvaluateSwarmReactions(
            state, Database, comboRes.EffectiveElements, comboRes.ComboId);

        if (swarm.WaterHealedAdds)
        {
            state.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = state.RoundNumber,
                Phase = state.Phase,
                ActorId = "boss_mire_broodmother",
                ActionName = "Swarm Water Absorption",
                DamageOrHeal = swarm.AddHealAmountPerMite,
                Message = $"Water resonance healed {swarm.HealedAddIds.Count} Blight Mite(s) for +{swarm.AddHealAmountPerMite} HP!"
            });
        }

        if (swarm.DetonatedSporeCloud)
        {
            if (chain is not null)
            {
                chain.ChainDamageTotal += swarm.DetonationBonusDamage;
                state.RoundComboDamageTotal = Math.Max(state.RoundComboDamageTotal, chain.ChainDamageTotal);
            }

            state.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = state.RoundNumber,
                Phase = state.Phase,
                ActorId = actor.Id,
                ActionName = "Spore Cloud Detonation",
                DamageOrHeal = swarm.DetonationBonusDamage,
                ComboName = comboRes.ComboDisplayName,
                Message = $"Fire combo detonated Swarmqueen's Spore Cloud for +{swarm.DetonationBonusDamage} bonus AoE damage!"
            });

            for (int e = 0; e < state.Enemies.Count; e++)
            {
                CheckBossPhaseTransition(state, state.Enemies[e], preset, game);
            }
        }

        _ = totalDamageAllTargets;
        return (earnedStaggerEx, staggerTargetIdx);
    }

    private (bool EarnedStaggerExTurn, int StaggerTargetIndex) ExecutePlayerSupportOrHealSkill(
        GameState game,
        CombatState state,
        CombatantState actor,
        SkillDefinition skill,
        CombatOrder order,
        ComboStepResolution comboRes,
        MealBuffSpec meal,
        bool hasChainConductor)
    {
        List<CombatantState> allyTargets = ResolveAllyTargets(state, actor, skill.TargetScope, order.TargetIndex, order.TargetId);

        // Enemy-targeted support debuffs (e.g. skill_nyssa_wither_dew: single_enemy, support, debuff_weaken + debuff_blind + 30 Disrupt!)
        if (skill.TargetScope is TargetScope.SingleEnemy or TargetScope.AllEnemies)
        {
            bool earnedStaggerEx = false;
            int staggerTargetIdx = -1;

            List<CombatantState> enemyTargets = ResolveEnemyTargets(state, skill.TargetScope, order.TargetIndex);
            for (int e = 0; e < enemyTargets.Count; e++)
            {
                CombatantState enemy = enemyTargets[e];
                if (!enemy.IsAlive) continue;

                for (int s = 0; s < skill.StatusEffects.Count; s++)
                {
                    StatusEngine.ApplySkillStatusEffect(enemy, skill.StatusEffects[s], actor.Id);
                }

                if (skill.DisruptBuildup > 0)
                {
                    DisruptResult disrupt = StatusEngine.AddDisruptBuildup(enemy, skill.DisruptBuildup, actor.Id);
                    if (disrupt.Triggered)
                    {
                        earnedStaggerEx = true;
                        staggerTargetIdx = state.Enemies.IndexOf(enemy);

                        game.Telemetry.Record(new TelemetryEvent
                        {
                            RoundNumber = state.RoundNumber,
                            Phase = state.Phase,
                            EventType = TelemetryEventType.DisruptBreak,
                            ActorId = actor.Id,
                            TargetId = enemy.Id,
                            SkillId = skill.Id,
                            Value = disrupt.ThresholdBefore,
                            StrainBefore = state.ActiveStrain,
                            StrainAfter = state.ActiveStrain,
                            Summary = $"{enemy.DisplayName} Disrupted!{(disrupt.CancelledCharge ? " Cancelled charged ultimate!" : "")} Next threshold: {disrupt.ThresholdAfter}."
                        });

                        RecordWeaknessBreakInsight(game, state, actor, enemy);
                        TryTriggerTorinShadowSnap(game, state, enemy, meal, Database.GetDifficultyPreset(state.DifficultyPreset));
                    }
                }
            }

            state.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = state.RoundNumber,
                Phase = state.Phase,
                ActorId = actor.Id,
                ActionName = skill.Name,
                Message = $"{actor.DisplayName} used {skill.Name}."
            });
            return (earnedStaggerEx, staggerTargetIdx);
        }

        // Round Priority Bonus (skill_codex_gale_tempo: +15 Priority to Front Row)
        if (skill.RoundPriorityBonus != 0)
        {
            for (int i = 0; i < allyTargets.Count; i++)
            {
                allyTargets[i].RoundPriorityBonus += skill.RoundPriorityBonus;
            }
        }

        // Healing (honoring Sanctum Slot 2 1.35x on BOTH %MaxHP and INT+Flat, plus Dragon 0.65x cap!)
        if (skill.HealPctMaxHp > 0.0 || skill.HealIntScale > 0.0 || skill.FlatHeal > 0)
        {
            for (int i = 0; i < allyTargets.Count; i++)
            {
                ApplyHealing(game, state, actor, allyTargets[i], skill, meal, isReserveVentOrAssist: false);
            }
        }

        // AP Restoration (skill_codex_tide_tonic: +25% MaxAP)
        if (skill.ApRestorePct > 0.0)
        {
            for (int i = 0; i < allyTargets.Count; i++)
            {
                CombatantState ally = allyTargets[i];
                int apGain = Math.Max(1, (int)Math.Ceiling(ally.MaxAp * skill.ApRestorePct));
                ally.CurrentAp = Math.Min(ally.MaxAp, ally.CurrentAp + apGain);
            }
        }

        // Cleanse (skill_codex_tranquil_calm: cleanses 2 debuffs)
        if (skill.CleanseCount > 0)
        {
            for (int i = 0; i < allyTargets.Count; i++)
            {
                StatusEngine.Cleanse(allyTargets[i], skill.CleanseCount);
            }
        }

        // Status Effects on target allies & self
        ApplyAllyScopedStatusEffects(state, actor, skill.StatusEffects, skill.TargetScope, hasChainConductor, allyTargets);
        if (skill.SelfStatusEffects.Count > 0)
        {
            ApplyAllyScopedStatusEffects(state, actor, skill.SelfStatusEffects, TargetScope.Self, hasChainConductor, [actor]);
        }

        // Tier-5 Buff Broadcast (including locked buff_ward_100 -> buff_barrier_50 1t cap!)
        if (comboRes.ResolutionType == ComboResolutionType.BuffBroadcast && comboRes.BroadcastBuffs.Count > 0)
        {
            List<CombatantState> frontAllies = GetLivingFrontHeroes(state);
            for (int b = 0; b < comboRes.BroadcastBuffs.Count; b++)
            {
                BroadcastBuffOutput broadcast = comboRes.BroadcastBuffs[b];
                for (int f = 0; f < frontAllies.Count; f++)
                {
                    StatusEngine.ApplyStatus(
                        frontAllies[f],
                        broadcast.BroadcastStatusId,
                        broadcast.Duration,
                        sourceActorId: actor.Id,
                        hasChainConductorCreed: hasChainConductor);
                }
            }
        }

        state.RoundLog.Add(new CombatLogEntry
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            ActorId = actor.Id,
            ActionName = skill.Name,
            ComboName = comboRes.ComboDisplayName,
            Message = comboRes.ResolutionType == ComboResolutionType.BuffBroadcast
                ? $"{actor.DisplayName} used {skill.Name} and broadcast buffs across the Front Row!"
                : $"{actor.DisplayName} used {skill.Name}."
        });

        return (false, -1);
    }

    // =========================================================================
    // PHASE 2 ENEMY EXECUTION
    // =========================================================================

    private void ExecuteEnemyTurn(
        GameState game,
        CombatState state,
        InitiativeRibbonEntry entry,
        ComboChainContext chain,
        MealBuffSpec meal,
        DifficultyPresetDefinition preset,
        RoundExecutionTracker tracker)
    {
        if (entry.SlotOrEnemyIndex < 0 || entry.SlotOrEnemyIndex >= state.Enemies.Count)
        {
            return;
        }

        CombatantState enemy = state.Enemies[entry.SlotOrEnemyIndex];
        if (!enemy.IsAlive)
        {
            return;
        }

        // A living enemy acting between allies strictly breaks the contiguous Front-Row combo window (§4.1).
        chain.Reset();

        EnemyAiDecision decision = EnemyAi.DecideAction(enemy, state, Database, Rng, game.Haven.PracticeGolemMode);
        if (decision.IsPassTurn || string.IsNullOrWhiteSpace(decision.SkillId))
        {
            state.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = state.RoundNumber,
                Phase = CombatPhase.MainInitiative,
                ActorId = enemy.Id,
                ActionName = "Wait",
                Message = $"{enemy.DisplayName} stood passively ({decision.Reason})."
            });
            return;
        }

        if (!Database.Skills.TryGetValue(decision.SkillId, out SkillDefinition? enemySkill))
        {
            return;
        }

        Database.Enemies.TryGetValue(enemy.DefinitionId, out EnemyDefinition? enemyDef);

        if (enemySkill.CooldownTurns > 0)
        {
            enemy.SkillCooldowns[enemySkill.Id] = enemySkill.CooldownTurns;
            tracker.MarkSkillPutOnCooldown(enemy.Id, enemySkill.Id);
        }

        // Guard-Observe deterministic Azure Rune learning (§7.1)
        if (enemySkill.AzureRune && game.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex))
        {
            List<string> guardingHeroIds = [];
            for (int s = 0; s < 3; s++)
            {
                CombatantState? front = FormationRules.GetHeroAtSlot(state, s);
                if (front is not null && front.IsAlive && !front.IsMerged && front.IsGuarding)
                {
                    guardingHeroIds.Add(front.DefinitionId);
                }
            }

            if (guardingHeroIds.Count > 0)
            {
                SkillInsightResult insight = SkillCodexEngine.RecordGuardObserve(game, Database, enemySkill.Id, guardingHeroIds);
                RecordInsightTelemetry(game, state, "guard_observe", enemy.Id, insight);
            }
        }

        // Charge Telegraph start (e.g. boss_hollow_arbiter Judgment Charge)
        if (decision.StartsTelegraphCharge)
        {
            enemy.IsChargingUltimate = true;
            enemy.TelegraphedSkillId = decision.TelegraphedReleaseSkillId;
            state.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = state.RoundNumber,
                Phase = CombatPhase.MainInitiative,
                ActorId = enemy.Id,
                ActionName = enemySkill.Name,
                Message = $"{enemy.DisplayName} is telegraphing a charged ultimate ({enemy.TelegraphedSkillId})! Fill Disrupt Meter to cancel!"
            });

            if (enemySkill.DamageType == DamageCategory.Support)
            {
                return;
            }
        }

        if (decision.ReleasesTelegraphCharge)
        {
            enemy.IsChargingUltimate = false;
            enemy.TelegraphedSkillId = null;
        }

        // Swarm Summon (boss_mire_broodmother -> enemy_spore_mite)
        if (decision.SummonsAdds && !string.IsNullOrWhiteSpace(decision.SummonEnemyId))
        {
            int spawned = SpawnSwarmAdds(state, decision.SummonEnemyId, decision.SummonCount, preset, game);
            state.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = state.RoundNumber,
                Phase = CombatPhase.MainInitiative,
                ActorId = enemy.Id,
                ActionName = enemySkill.Name,
                Message = $"{enemy.DisplayName} summoned {spawned} {decision.SummonEnemyId} add(s)."
            });
            return;
        }

        // Self-buffs on enemy (skill_enemy_warden_fortify, skill_codex_tailwind_step, skill_codex_aegis_pulse)
        for (int s = 0; s < enemySkill.SelfStatusEffects.Count; s++)
        {
            StatusEngine.ApplySkillStatusEffect(enemy, enemySkill.SelfStatusEffects[s], enemy.Id);
        }

        if (enemySkill.TargetScope == TargetScope.Self)
        {
            for (int s = 0; s < enemySkill.StatusEffects.Count; s++)
            {
                StatusEngine.ApplySkillStatusEffect(enemy, enemySkill.StatusEffects[s], enemy.Id);
            }

            state.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = state.RoundNumber,
                Phase = CombatPhase.MainInitiative,
                ActorId = enemy.Id,
                ActionName = enemySkill.Name,
                Message = $"{enemy.DisplayName} used {enemySkill.Name}."
            });
            return;
        }

        // Enemy Offensive Targets (strictly Front-Row unmerged living heroes; Back-Row untargetable!)
        List<CombatantState> targets;
        if (enemySkill.TargetScope == TargetScope.AllEnemies)
        {
            targets = GetLivingFrontHeroes(state);
        }
        else
        {
            CombatantState? singleTarget = FormationRules.RetargetFrontTargetIfInvalid(
                state.ActiveFormation, decision.TargetHero, state.Heroes, Rng);
            targets = singleTarget is not null ? [singleTarget] : [];
        }

        StatusStatMultipliers enemyStatus = StatusEngine.GetStatMultipliers(enemy);

        for (int t = 0; t < targets.Count; t++)
        {
            if (state.Outcome != CombatOutcome.Ongoing)
            {
                break;
            }

            CombatantState target = targets[t];
            if (!target.IsAlive || target.IsMerged)
            {
                continue;
            }

            // Accuracy check
            double hitChance = Math.Clamp(enemySkill.BaseAccuracy + enemyStatus.AccuracyDelta, 0.15, 1.00);
            if (hitChance < 1.0 && Rng.NextDouble() >= hitChance)
            {
                state.RoundLog.Add(new CombatLogEntry
                {
                    RoundNumber = state.RoundNumber,
                    Phase = CombatPhase.MainInitiative,
                    ActorId = enemy.Id,
                    TargetId = target.Id,
                    ActionName = enemySkill.Name,
                    Message = $"{enemy.DisplayName}'s {enemySkill.Name} missed {target.DisplayName}."
                });
                continue;
            }

            HeroRuntimeState? targetRuntime = game.Party.GetHero(target.DefinitionId);
            HeroCombatStatSnapshot targetSnap = targetRuntime is not null
                ? HeroStatCalculator.ComputeCombatSnapshot(Database, game, targetRuntime, state, target)
                : CreateFallbackHeroSnapshot(target, state, meal);

            double elemMult = ComputeBestElementMultiplier(target, enemySkill.Elements);
            double rawCore;
            if (enemySkill.DamageType == DamageCategory.Magic)
            {
                double effInt = Math.Max(1.0, enemy.Int * enemyStatus.IntMult);
                double effMdef = Math.Max(1.0, targetSnap.EffectiveMdef * (1.0 - enemySkill.ArmorPiercePct));
                rawCore = Math.Max(effInt * 0.25, effInt * 1.90 - effMdef * 0.80) * enemySkill.PowerMult;
            }
            else
            {
                double effAtk = Math.Max(1.0, enemy.Pwr * enemyStatus.PwrMult);
                double effDef = Math.Max(1.0, targetSnap.EffectiveDef * (1.0 - enemySkill.ArmorPiercePct));
                rawCore = Math.Max(effAtk * 0.20, effAtk * 1.85 - effDef * 0.85) * enemySkill.PowerMult;
            }

            bool isCrit = enemySkill.GuaranteedCrit ||
                          (enemySkill.CanCrit && Rng.NextDouble() < Math.Clamp(0.05 + enemy.Lck * 0.004 + enemySkill.BonusCrit, 0.0, 0.85));
            double critMult = isCrit ? 1.50 : 1.00;
            double strainIncoming = (target.IsDragon && state.Dragon.IsActive)
                ? StrainEngine.GetDragonIncomingDamageMultiplier(state.ActiveStrain, Database.StrainRules)
                : 1.00;
            double disruptedMult = target.HasStatus(StatusId.StatusDisrupted) ? 1.25 : 1.00;
            double guardMult = target.IsGuarding ? 0.50 : 1.00;
            double barrierPctMult = (elemMult < 0.0) ? 1.00 : (1.00 - target.ActiveBarrierPct);
            double variance = 0.95 + 0.10 * Rng.NextDouble();

            double preBarrierDmg = rawCore
                                   * critMult
                                   * elemMult
                                   * strainIncoming
                                   * disruptedMult
                                   * guardMult
                                   * barrierPctMult
                                   * preset.EnemyAtkMult
                                   * variance;

            (int finalDmg, int absorbHeal, bool wardBlocked, bool barrierBlocked) =
                StatusEngine.ResolvePostBarrierDamage(target, elemMult, preBarrierDmg, enemySkill.PiercesFlatBarrier);

            if (absorbHeal > 0)
            {
                int healAmount = target.IsDragon
                    ? Math.Max(1, (int)Math.Floor(absorbHeal * StrainEngine.GetDragonHealEfficacy(Database.StrainRules)))
                    : absorbHeal;
                target.CurrentHp = Math.Min(target.EffectiveMaxHp, target.CurrentHp + healAmount);
                continue;
            }

            // Practice Golem damage cap (never kills party; max 1 HP damage, §8)
            if (enemyDef?.MaxDamageDealt is { } maxCap && finalDmg > 0)
            {
                finalDmg = Math.Min(finalDmg, maxCap);
                finalDmg = Math.Min(finalDmg, Math.Max(0, target.CurrentHp - 1));
            }

            // Back-Row Passive Assist: assist_brenna_iron_intercept (intercepts lethal Front-Row hit at 50% dmg, 1-rd CD)
            bool intercepted = false;
            if (finalDmg > 0 && finalDmg >= target.CurrentHp && target.CurrentHp > 0)
            {
                intercepted = TryTriggerBrennaIronIntercept(game, state, target, finalDmg, tracker);
            }

            if (!intercepted && finalDmg > 0)
            {
                target.CurrentHp = Math.Max(0, target.CurrentHp - finalDmg);
            }

            state.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = state.RoundNumber,
                Phase = CombatPhase.MainInitiative,
                ActorId = enemy.Id,
                TargetId = target.Id,
                ActionName = enemySkill.Name,
                DamageOrHeal = intercepted ? 0 : finalDmg,
                IsCrit = isCrit,
                IsWeak = elemMult >= 1.50,
                IsBarrierBlocked = barrierBlocked,
                IsWardBlocked = wardBlocked,
                Message = wardBlocked
                    ? $"{target.DisplayName} blocked {enemy.DisplayName}'s {enemySkill.Name} with 100% Ward (0 dmg)!"
                    : intercepted
                        ? $"Brenna intercepted {enemy.DisplayName}'s lethal {enemySkill.Name} aimed at {target.DisplayName}!"
                        : $"{enemy.DisplayName} hit {target.DisplayName} with {enemySkill.Name} for {finalDmg} damage."
            });

            // Enemy status effects on hero (if hit landed and not blocked)
            if (!intercepted && !wardBlocked && !barrierBlocked && elemMult > 0.0 && target.IsAlive)
            {
                for (int s = 0; s < enemySkill.StatusEffects.Count; s++)
                {
                    StatusEngine.ApplySkillStatusEffect(target, enemySkill.StatusEffects[s], enemy.Id);
                }
            }

            // Back-Row Passive Assist: assist_lyra_aerie_cheer (when living Front hero drops < 25% MaxHP)
            if (target.IsAlive && target.CurrentHp < target.EffectiveMaxHp * 0.25)
            {
                TryTriggerLyraAerieCheer(game, state, target, meal);
            }

            // §5.1 Edge Case 3: Dragon KO while Strain < 100 reverts cleanly & un-merges Bond partner without Overburn
            if (target.IsDragon && !target.IsAlive)
            {
                DragonKoResult koRes = AspectLoomEngine.HandleDragonKo(Database, game, state, Rng);
                if (koRes.TriggeredOverburn && state.Outcome == CombatOutcome.Ongoing)
                {
                    HandlePostOverburnChecks(game, state);
                }

                if (state.Outcome != CombatOutcome.Ongoing)
                {
                    break;
                }
            }

            // Counter Attack (§2.3): surviving Front-Row hero counters direct physical attack for 1.00x phys (0 AP)
            if (!intercepted &&
                target.IsAlive &&
                !target.IsMerged &&
                target.IsFrontRow &&
                enemy.IsAlive &&
                enemySkill.DamageType == DamageCategory.Physical)
            {
                TryExecuteCounterAttack(game, state, target, enemy, meal, preset);
            }

            // Front-Row Collapse Emergency Back-Row Vault (§2.2)
            if (state.Outcome == CombatOutcome.Ongoing && FormationRules.ShouldTriggerEmergencyVault(state))
            {
                IReadOnlyList<CombatantState> vaulted = FormationRules.ExecuteEmergencyVault(state);
                tracker.EmergencyVaultTriggered = true;
                for (int v = 0; v < vaulted.Count; v++)
                {
                    tracker.VaultedThisRoundActorIds.Add(vaulted[v].Id);
                }

                state.RoundLog.Add(new CombatLogEntry
                {
                    RoundNumber = state.RoundNumber,
                    Phase = CombatPhase.MainInitiative,
                    ActorId = "party",
                    ActionName = "Emergency Back-Row Vault",
                    Message = $"Front Row collapsed! {vaulted.Count} Back-Row hero(es) vaulted forward with Rattled (1 round)."
                });
            }
            else if (state.Outcome == CombatOutcome.Ongoing && !AnyHeroAlive(state))
            {
                state.Outcome = CombatOutcome.Defeat;
                state.Phase = CombatPhase.BattleEnded;
            }
        }
    }

    // =========================================================================
    // COUNTERS, EX TURNS, PASSIVE ASSISTS & PHASE 3
    // =========================================================================

    private void TryExecuteCounterAttack(
        GameState game,
        CombatState state,
        CombatantState defender,
        CombatantState attackerEnemy,
        MealBuffSpec meal,
        DifficultyPresetDefinition preset)
    {
        double hybridCounterMult = (defender.IsDragon && state.Dragon.IsActive)
            ? (AspectLoomEngine.GetActiveHybrid(Database, state)?.CounterRateMult ?? 1.0)
            : 1.0;

        double effCounterRate = FormationRules.ComputeEffectiveCounterRate(defender, state.ActiveFormation, hybridCounterMult);
        if (effCounterRate <= 0.0)
        {
            return;
        }

        if (effCounterRate < 1.0 && Rng.NextDouble() >= effCounterRate)
        {
            return;
        }

        HeroRuntimeState? heroRuntime = game.Party.GetHero(defender.DefinitionId);
        HeroCombatStatSnapshot snap = heroRuntime is not null
            ? HeroStatCalculator.ComputeCombatSnapshot(Database, game, heroRuntime, state, defender)
            : CreateFallbackHeroSnapshot(defender, state, meal);

        StatusStatMultipliers enemyStatus = StatusEngine.GetStatMultipliers(attackerEnemy);
        double effDef = Math.Max(1.0, attackerEnemy.Def * enemyStatus.TotalDefMult);
        double rawCore = Math.Max(snap.EffectivePwr * 0.20, snap.EffectivePwr * 1.85 - effDef * 0.85);

        bool guaranteedCrit = defender.HasStatus(StatusId.BuffBastionCounter);
        double catalystCrit = (defender.IsDragon && state.Dragon.IsActive)
            ? (AspectLoomEngine.GetActiveCatalyst(Database, state)?.BonusCrit ?? 0.0)
            : 0.0;
        bool isCrit = guaranteedCrit ||
                      Rng.NextDouble() < Math.Clamp(0.05 + snap.EffectiveLck * 0.004 + snap.EquipmentBonusCrit + catalystCrit, 0.0, 0.85);

        double critMult = isCrit ? 1.50 : 1.00;
        double elemMult = ComputeBestElementMultiplier(attackerEnemy, [ElementType.Physical]);
        double offenseMult = (defender.IsDragon && state.Dragon.IsActive)
            ? StrainEngine.GetDragonOffenseMultiplier(state.ActiveStrain, Database.StrainRules)
            : 1.00;
        double disruptedMult = enemyStatus.IncomingDamageMult;
        double barrierPctMult = (elemMult < 0.0) ? 1.00 : (1.00 - attackerEnemy.ActiveBarrierPct);
        double variance = 0.95 + 0.10 * Rng.NextDouble();

        double preBarrier = rawCore * critMult * elemMult * offenseMult * disruptedMult * barrierPctMult * preset.PlayerDmgMult * variance;
        bool piercesFlatBarrier = StrainEngine.DoesDragonPierceFlatBarrier(state.ActiveStrain, defender.IsDragon, Database.StrainRules);

        (int finalDmg, _, bool wardBlocked, bool barrierBlocked) =
            StatusEngine.ResolvePostBarrierDamage(attackerEnemy, elemMult, preBarrier, piercesFlatBarrier);

        if (finalDmg > 0)
        {
            attackerEnemy.CurrentHp = Math.Max(0, attackerEnemy.CurrentHp - finalDmg);
            CheckBossPhaseTransition(state, attackerEnemy, preset, game);
        }

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            EventType = TelemetryEventType.Counter,
            ActorId = defender.Id,
            TargetId = attackerEnemy.Id,
            Value = finalDmg,
            StrainBefore = state.ActiveStrain,
            StrainAfter = state.ActiveStrain,
            Summary = $"{defender.DisplayName} countered {attackerEnemy.DisplayName} for {finalDmg} dmg{(isCrit ? " (CRIT!)" : "")}."
        });

        state.RoundLog.Add(new CombatLogEntry
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            ActorId = defender.Id,
            TargetId = attackerEnemy.Id,
            ActionName = "Counter Attack",
            DamageOrHeal = finalDmg,
            IsCrit = isCrit,
            IsWardBlocked = wardBlocked,
            IsBarrierBlocked = barrierBlocked,
            Message = $"{defender.DisplayName} counter-attacked {attackerEnemy.DisplayName} for {finalDmg} damage!"
        });
    }

    private void ExecuteBonusExTurn(
        GameState game,
        CombatState state,
        CombatantState actor,
        CombatOrder exOrder,
        MealBuffSpec meal,
        DifficultyPresetDefinition preset,
        RoundExecutionTracker tracker,
        string exSourceLabel)
    {
        CombatOrder effectiveExOrder = SanitizeCombatOrderForProgression(game, state, actor, exOrder, out _);

        ExTurnCalculator.ApplyExCooldown(actor);
        tracker.EarnedExTurnActorIds.Add(actor.Id);
        tracker.ExTurnActors.Add(actor.Id);

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            EventType = TelemetryEventType.ExTurn,
            ActorId = actor.Id,
            SkillId = effectiveExOrder.SkillId ?? "basic_attack",
            Value = 1,
            StrainBefore = state.ActiveStrain,
            StrainAfter = state.ActiveStrain,
            Summary = $"{actor.DisplayName} earned {exSourceLabel} (1-round EX cooldown applied)."
        });

        state.RoundLog.Add(new CombatLogEntry
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            ActorId = actor.Id,
            ActionName = exSourceLabel,
            Message = $"{actor.DisplayName} triggered {exSourceLabel}!"
        });

        var soloChain = new ComboChainContext();
        ExecutePlayerCombatOrder(game, state, actor, effectiveExOrder, soloChain, meal, preset, tracker);
    }

    private void TryTriggerTorinShadowSnap(
        GameState game,
        CombatState state,
        CombatantState targetEnemy,
        MealBuffSpec meal,
        DifficultyPresetDefinition preset)
    {
        if (!game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes))
        {
            return;
        }

        CombatantState? torin = HeroStatCalculator.FindHeroCombatant(state, "hero_torin");
        if (torin is null || !torin.IsBackRow || !torin.IsAlive || torin.ReserveAssistUsedThisRound)
        {
            return;
        }

        if (!Database.Skills.TryGetValue("assist_torin_shadow_snap", out SkillDefinition? assistSkill))
        {
            return;
        }

        torin.ReserveAssistUsedThisRound = true;
        IReadOnlyList<ElementType> fixedElems = KithResonanceEngine.GetFixedSkillElements(Database, torin.DefinitionId, assistSkill);
        int targetIdx = state.Enemies.IndexOf(targetEnemy);
        var dummyTracker = new RoundExecutionTracker();

        ExecutePlayerOffensiveSkill(
            game,
            state,
            torin,
            assistSkill,
            assistSkill,
            new ComboStepResolution { EffectiveElements = fixedElems },
            chain: null,
            targetEnemyIndex: targetIdx,
            meal,
            preset,
            dummyTracker,
            kaelAssistActive: false);

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            EventType = TelemetryEventType.ReserveAssist,
            ActorId = torin.Id,
            TargetId = targetEnemy.Id,
            SkillId = assistSkill.Id,
            StrainBefore = state.ActiveStrain,
            StrainAfter = state.ActiveStrain,
            Summary = $"Torin's Shadow Snap struck {targetEnemy.DisplayName} from Reserve!"
        });
    }

    private void TryTriggerJunoCoveringSalvo(
        GameState game,
        CombatState state,
        ComboChainContext chain,
        MealBuffSpec meal,
        DifficultyPresetDefinition preset,
        RoundExecutionTracker tracker)
    {
        if (!game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes))
        {
            return;
        }

        CombatantState? juno = HeroStatCalculator.FindHeroCombatant(state, "hero_juno");
        if (juno is null || !juno.IsBackRow || !juno.IsAlive || juno.ReserveAssistUsedThisRound)
        {
            return;
        }

        if (!Database.Skills.TryGetValue("assist_juno_covering_salvo", out SkillDefinition? assistSkill))
        {
            return;
        }

        juno.ReserveAssistUsedThisRound = true;
        IReadOnlyList<ElementType> fixedElems = KithResonanceEngine.GetFixedSkillElements(Database, juno.DefinitionId, assistSkill);

        ExecutePlayerOffensiveSkill(
            game,
            state,
            juno,
            assistSkill,
            assistSkill,
            new ComboStepResolution { ComboStepIndex = 0, EffectiveElements = fixedElems },
            chain: chain,
            targetEnemyIndex: -1,
            meal,
            preset,
            tracker,
            kaelAssistActive: false);

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            EventType = TelemetryEventType.ReserveAssist,
            ActorId = juno.Id,
            SkillId = assistSkill.Id,
            StrainBefore = state.ActiveStrain,
            StrainAfter = state.ActiveStrain,
            Summary = "Juno fired Covering Salvo from Reserve to extend the Elemental Combo!"
        });
    }

    private bool TryTriggerBrennaIronIntercept(
        GameState game,
        CombatState state,
        CombatantState threatenedAlly,
        int incomingDamage,
        RoundExecutionTracker tracker)
    {
        if (!game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes))
        {
            return false;
        }

        CombatantState? brenna = HeroStatCalculator.FindHeroCombatant(state, "hero_brenna");
        if (brenna is null ||
            !brenna.IsBackRow ||
            !brenna.IsAlive ||
            brenna.ReserveAssistUsedThisRound ||
            brenna.ReserveAssistCooldownRounds > 0)
        {
            return false;
        }

        brenna.ReserveAssistUsedThisRound = true;
        brenna.ReserveAssistCooldownRounds = 1;
        tracker.AssistCooldownSetActorIds.Add(brenna.Id);

        int mitigated = Math.Max(1, (int)Math.Round(incomingDamage * 0.50, MidpointRounding.AwayFromZero));
        brenna.CurrentHp = Math.Max(0, brenna.CurrentHp - mitigated);

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            EventType = TelemetryEventType.ReserveAssist,
            ActorId = brenna.Id,
            TargetId = threatenedAlly.Id,
            SkillId = "assist_brenna_iron_intercept",
            Value = mitigated,
            StrainBefore = state.ActiveStrain,
            StrainAfter = state.ActiveStrain,
            Summary = $"Brenna intercepted a lethal hit for {threatenedAlly.DisplayName}, taking {mitigated} damage (50% reduced, 1-rd CD)."
        });

        return true;
    }

    private void TryTriggerLyraAerieCheer(
        GameState game,
        CombatState state,
        CombatantState lowHpAlly,
        MealBuffSpec meal)
    {
        if (!game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes))
        {
            return;
        }

        CombatantState? lyra = HeroStatCalculator.FindHeroCombatant(state, "hero_lyra");
        if (lyra is null || !lyra.IsBackRow || !lyra.IsAlive || lyra.ReserveAssistUsedThisRound)
        {
            return;
        }

        if (!Database.Skills.TryGetValue("assist_lyra_aerie_cheer", out SkillDefinition? assistSkill))
        {
            return;
        }

        lyra.ReserveAssistUsedThisRound = true;
        int healed = ApplyHealing(game, state, lyra, lowHpAlly, assistSkill, meal, isReserveVentOrAssist: true);
        StatusEngine.Cleanse(lowHpAlly, assistSkill.CleanseCount);

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            EventType = TelemetryEventType.ReserveAssist,
            ActorId = lyra.Id,
            TargetId = lowHpAlly.Id,
            SkillId = assistSkill.Id,
            Value = healed,
            StrainBefore = state.ActiveStrain,
            StrainAfter = state.ActiveStrain,
            Summary = $"Lyra's Aerie Cheer restored +{healed} HP and cleansed 1 ailment on {lowHpAlly.DisplayName}."
        });
    }

    private void ExecutePhase3DoTs(
        GameState game,
        CombatState state,
        RoundExecutionTracker tracker)
    {
        DifficultyPresetDefinition preset = Database.GetDifficultyPreset(state.DifficultyPreset);

        for (int i = 0; i < state.Enemies.Count; i++)
        {
            CombatantState enemy = state.Enemies[i];
            if (!enemy.IsAlive) continue;

            IReadOnlyList<DotTickResult> ticks = StatusEngine.TickDoTs(enemy);
            for (int t = 0; t < ticks.Count; t++)
            {
                tracker.DotTicks.Add(ticks[t]);
                state.RoundLog.Add(new CombatLogEntry
                {
                    RoundNumber = state.RoundNumber,
                    Phase = CombatPhase.EndOfRound,
                    TargetId = enemy.Id,
                    ActionName = CanonicalStatusIds.ToId(ticks[t].StatusId),
                    DamageOrHeal = ticks[t].DamageDealt,
                    Message = $"{enemy.DisplayName} took {ticks[t].DamageDealt} {ticks[t].Element} DoT damage."
                });
            }

            if (ticks.Count > 0)
            {
                CheckBossPhaseTransition(state, enemy, preset, game);
            }
        }

        for (int s = 0; s < 3; s++)
        {
            CombatantState? front = FormationRules.GetHeroAtSlot(state, s);
            if (front is null || !front.IsAlive || front.IsMerged) continue;

            IReadOnlyList<DotTickResult> ticks = StatusEngine.TickDoTs(front);
            for (int t = 0; t < ticks.Count; t++)
            {
                tracker.DotTicks.Add(ticks[t]);
                state.RoundLog.Add(new CombatLogEntry
                {
                    RoundNumber = state.RoundNumber,
                    Phase = CombatPhase.EndOfRound,
                    TargetId = front.Id,
                    ActionName = CanonicalStatusIds.ToId(ticks[t].StatusId),
                    DamageOrHeal = ticks[t].DamageDealt,
                    Message = $"{front.DisplayName} took {ticks[t].DamageDealt} {ticks[t].Element} DoT damage."
                });
            }

            if (front.IsDragon && !front.IsAlive)
            {
                DragonKoResult koRes = AspectLoomEngine.HandleDragonKo(Database, game, state, Rng);
                if (koRes.TriggeredOverburn && state.Outcome == CombatOutcome.Ongoing)
                {
                    HandlePostOverburnChecks(game, state);
                }

                if (state.Outcome != CombatOutcome.Ongoing)
                {
                    break;
                }
            }
        }

        if (state.Outcome == CombatOutcome.Ongoing && FormationRules.ShouldTriggerEmergencyVault(state))
        {
            IReadOnlyList<CombatantState> vaulted = FormationRules.ExecuteEmergencyVault(state);
            tracker.EmergencyVaultTriggered = true;
            for (int v = 0; v < vaulted.Count; v++)
            {
                tracker.VaultedThisRoundActorIds.Add(vaulted[v].Id);
            }
        }
    }

    private void ExecutePhase3BackRowCpRegen(GameState game, CombatState state)
    {
        if (!game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes))
        {
            return;
        }

        for (int slot = 3; slot < 6; slot++)
        {
            CombatantState? backHero = FormationRules.GetHeroAtSlot(state, slot);
            if (backHero is null || !backHero.IsAlive || backHero.IsMerged)
            {
                continue;
            }

            HeroRuntimeState? runtime = game.Party.GetHero(backHero.DefinitionId);
            double cpRate = runtime is not null
                ? HeroStatCalculator.ComputeEffectiveBackRowCpRate(Database, game, runtime, state)
                : Math.Min(HeroStatCalculator.MaxBackRowCpRate, backHero.BackRowCpRate);

            int apRecovered = Math.Max(1, (int)Math.Ceiling(backHero.MaxAp * cpRate));
            int hpRecovered = Math.Max(1, (int)Math.Ceiling(backHero.EffectiveMaxHp * 0.05));

            backHero.CurrentAp = Math.Min(backHero.MaxAp, backHero.CurrentAp + apRecovered);
            backHero.CurrentHp = Math.Min(backHero.EffectiveMaxHp, backHero.CurrentHp + hpRecovered);
        }
    }

    private void ExecutePhase3PassiveAssists(GameState game, CombatState state, MealBuffSpec meal)
    {
        if (!game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes))
        {
            return;
        }

        CombatantState? nyssa = HeroStatCalculator.FindHeroCombatant(state, "hero_nyssa");
        if (nyssa is null || !nyssa.IsBackRow || !nyssa.IsAlive || nyssa.ReserveAssistUsedThisRound)
        {
            return;
        }

        List<CombatantState> livingFront = GetLivingFrontHeroes(state);
        bool anyDebuffed = false;
        for (int i = 0; i < livingFront.Count; i++)
        {
            if (StatusEngine.HasAnyCleansableDebuffOrDot(livingFront[i]))
            {
                anyDebuffed = true;
                StatusEngine.ReduceDebuffDurations(livingFront[i], 1);
            }
        }

        if (!anyDebuffed || livingFront.Count == 0)
        {
            return;
        }

        nyssa.ReserveAssistUsedThisRound = true;
        CombatantState lowestHp = livingFront
            .OrderBy(h => (double)h.CurrentHp / Math.Max(1, h.EffectiveMaxHp))
            .ThenBy(h => h.SlotIndex)
            .First();

        int healed = 0;
        if (Database.Skills.TryGetValue("assist_nyssa_spore_mend", out SkillDefinition? assistSkill))
        {
            healed = ApplyHealing(game, state, nyssa, lowestHp, assistSkill, meal, isReserveVentOrAssist: true);
        }

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = state.RoundNumber,
            Phase = CombatPhase.EndOfRound,
            EventType = TelemetryEventType.ReserveAssist,
            ActorId = nyssa.Id,
            TargetId = lowestHp.Id,
            SkillId = "assist_nyssa_spore_mend",
            Value = healed,
            StrainBefore = state.ActiveStrain,
            StrainAfter = state.ActiveStrain,
            Summary = $"Nyssa's Spore Mend reduced Front-Row ailment durations by 1t and healed {lowestHp.DisplayName} for +{healed} HP."
        });
    }

    // =========================================================================
    // HEALING, ITEMS & BATTLE END FINALIZATION
    // =========================================================================

    private int ApplyHealing(
        GameState game,
        CombatState state,
        CombatantState caster,
        CombatantState target,
        SkillDefinition skill,
        MealBuffSpec meal,
        bool isReserveVentOrAssist)
    {
        if (!target.IsAlive)
        {
            return 0;
        }

        // §3.2 Step 5 & #52: Sanctum Front Slot 2 applies 1.35x to BOTH %MaxHP and INT+Flat;
        // Back-Row Reserve Vents & Reserve Assists ALWAYS use 1.00!
        double formHealMult = FormationRules.GetHealPowerMultiplier(
            state.ActiveFormation, caster, isReserveVentOrAssist);

        double baseHeal;
        if (skill.HealPctMaxHp > 0.0)
        {
            baseHeal = target.EffectiveMaxHp * skill.HealPctMaxHp;
        }
        else
        {
            baseHeal = (caster.Int * meal.AllStatsMult * skill.HealIntScale) + skill.FlatHeal;
        }

        double rawHeal = baseHeal * formHealMult;
        int finalHeal = target.IsDragon
            ? Math.Max(1, (int)Math.Floor(rawHeal * StrainEngine.GetDragonHealEfficacy(Database.StrainRules)))
            : Math.Max(1, (int)Math.Round(rawHeal, MidpointRounding.AwayFromZero));

        int before = target.CurrentHp;
        target.CurrentHp = Math.Min(target.EffectiveMaxHp, target.CurrentHp + finalHeal);
        int actual = target.CurrentHp - before;

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            EventType = TelemetryEventType.Heal,
            ActorId = caster.Id,
            TargetId = target.Id,
            SkillId = skill.Id,
            Value = finalHeal,
            StrainBefore = state.ActiveStrain,
            StrainAfter = state.ActiveStrain,
            Summary = $"{caster.DisplayName} healed {target.DisplayName} for +{finalHeal} HP (actual +{actual})."
        });

        return finalHeal;
    }

    private void ExecuteItemOrder(
        GameState game,
        CombatState state,
        CombatantState actor,
        CombatOrder order)
    {
        if (string.IsNullOrWhiteSpace(order.ItemId) || !game.Party.TryConsumeItem(order.ItemId, 1))
        {
            return;
        }

        CombatantState target = ResolveSingleAllyTarget(state, actor, order.TargetIndex, order.TargetId);
        string effectType;
        int amount;
        string itemName;

        if (Database.Consumables.TryGetValue(order.ItemId, out ConsumableDefinition? con))
        {
            effectType = con.Effect;
            amount = con.Amount;
            itemName = con.Name;
        }
        else if (Database.FishSpecies.TryGetValue(order.ItemId, out FishSpeciesDefinition? fish))
        {
            effectType = fish.CombatEffect.Type;
            amount = fish.CombatEffect.Amount;
            itemName = fish.Name;
        }
        else
        {
            return;
        }

        switch (effectType)
        {
            case "heal_hp":
            {
                if (target.IsAlive)
                {
                    int heal = target.IsDragon
                        ? Math.Max(1, (int)Math.Floor(amount * StrainEngine.GetDragonHealEfficacy(Database.StrainRules)))
                        : amount;
                    target.CurrentHp = Math.Min(target.EffectiveMaxHp, target.CurrentHp + heal);
                }

                break;
            }
            case "restore_ap":
                target.CurrentAp = Math.Min(target.MaxAp, target.CurrentAp + amount);
                break;

            case "reduce_strain":
            {
                int before = state.ActiveStrain;
                int after = Math.Max(0, before - amount);
                state.ActiveStrain = after;
                state.ReservedStrain = Math.Min(state.ReservedStrain, after);
                game.Party.DelveLingeringStrain = Math.Max(0, Math.Min(game.Party.DelveLingeringStrain, after));
                break;
            }
            case "heal_hp_and_ap":
            {
                if (target.IsAlive)
                {
                    int heal = target.IsDragon
                        ? Math.Max(1, (int)Math.Floor(amount * StrainEngine.GetDragonHealEfficacy(Database.StrainRules)))
                        : amount;
                    target.CurrentHp = Math.Min(target.EffectiveMaxHp, target.CurrentHp + heal);
                }

                target.CurrentAp = Math.Min(target.MaxAp, target.CurrentAp + amount);
                break;
            }
        }

        state.RoundLog.Add(new CombatLogEntry
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            ActorId = actor.Id,
            TargetId = target.Id,
            ActionName = itemName,
            DamageOrHeal = amount,
            Message = $"{actor.DisplayName} used {itemName} on {target.DisplayName}."
        });
    }

    private bool CheckBattleEnd(
        GameState game,
        CombatState state,
        out BattleEndSummary? summary)
    {
        summary = null;

        if (state.Outcome == CombatOutcome.Ongoing)
        {
            if (!AnyEnemyAlive(state))
            {
                state.Outcome = CombatOutcome.Victory;
                state.Phase = CombatPhase.BattleEnded;
            }
            else if (!AnyHeroAlive(state))
            {
                state.Outcome = CombatOutcome.Defeat;
                state.Phase = CombatPhase.BattleEnded;
            }
        }

        if (state.Outcome == CombatOutcome.Ongoing)
        {
            return false;
        }

        summary = FinalizeBattle(game, state);
        return true;
    }

    private BattleEndSummary FinalizeBattle(GameState game, CombatState state)
    {
        state.Phase = CombatPhase.BattleEnded;

        // 1) Auto-revert Dragon Form & commit DelveLingeringStrain (unless Ironbound Collapse)
        int committedStrain = state.Outcome == CombatOutcome.IronboundCollapse
            ? state.ActiveStrain
            : StrainEngine.CommitPostBattleDelveStrain(Database, game, state);

        // 2) Sync Party row order, formation, HP/AP, Drained, and KO Exhaustion (-10% MaxHP/stack, §2.1)
        game.Party.ActiveFormation = state.ActiveFormation;
        game.Party.FrontIndices = [.. state.FrontIndices];
        game.Party.BackIndices = [.. state.BackIndices];
        game.Party.EnsureSlotArraysNormalized();

        var exhaustedHeroIds = new List<string>();
        int activeKoCount = 0;

        for (int i = 0; i < state.Heroes.Count; i++)
        {
            CombatantState c = state.Heroes[i];
            HeroRuntimeState? runtime = game.Party.GetHero(c.DefinitionId);
            if (runtime is null) continue;

            if (c.HasStatus(StatusId.StatusDrained))
            {
                runtime.HasDrained = true;
            }

            if (c.CurrentHp <= 0)
            {
                activeKoCount++;
                if (state.Outcome == CombatOutcome.Victory)
                {
                    runtime.ExhaustionStacks = Math.Min(3, runtime.ExhaustionStacks + 1);
                    exhaustedHeroIds.Add(runtime.HeroId);
                }

                runtime.CurrentHp = 0;
            }
            else
            {
                int effMaxHp = HeroStatCalculator.ComputeHumanEffectiveMaxHp(Database, game, runtime);
                runtime.CurrentHp = Math.Clamp(c.CurrentHp, 1, effMaxHp);
            }

            int effMaxAp = HeroStatCalculator.ComputeEffectiveMaxAp(Database, game, runtime);
            runtime.CurrentAp = Math.Clamp(c.CurrentAp, 0, effMaxAp);
        }

        if (state.Outcome != CombatOutcome.Victory)
        {
            game.Telemetry.Record(new TelemetryEvent
            {
                RoundNumber = state.RoundNumber,
                Phase = CombatPhase.BattleEnded,
                EventType = TelemetryEventType.CombatSummary,
                Value = state.RoundNumber,
                StrainBefore = state.ActiveStrain,
                StrainAfter = committedStrain,
                Summary = $"Battle ended ({state.Outcome}) after {state.RoundNumber} round(s)."
            });

            return new BattleEndSummary
            {
                Outcome = state.Outcome,
                RoundsElapsed = state.RoundNumber,
                ParRounds = state.ParRounds,
                ExhaustedHeroIds = exhaustedHeroIds,
                CommittedDelveStrain = committedStrain
            };
        }

        // 3) Victory Rewards: 100% 6-way EXP + Efficiency PartyXpBank + Gold + Drops + Bestiary + Haven Tick + Bond Synergy
        Database.EncounterPacks.TryGetValue(state.EncounterPackId, out EncounterPackDefinition? pack);
        bool isPracticeDrill = state.Enemies.Count > 0 &&
                               state.Enemies.All(e => e.BossArchetype == BossArchetype.PracticeGolem);

        int baseExp = 0;
        if (pack?.BaseExp is { } packBaseExp)
        {
            baseExp = packBaseExp;
        }
        else
        {
            for (int i = 0; i < state.Enemies.Count; i++)
            {
                if (Database.Enemies.TryGetValue(state.Enemies[i].DefinitionId, out EnemyDefinition? edef))
                {
                    baseExp += edef.ExpReward;
                }
            }
        }

        bool earnedEfficiency = !isPracticeDrill &&
                                baseExp > 0 &&
                                state.RoundNumber <= state.ParRounds &&
                                activeKoCount == 0 &&
                                state.HadAnyComboChain;

        PartyExpAwardResult expResult = MentorEngine.AwardPartyExp(game, Database, baseExp, earnedEfficiency);

        int zennyAwarded = 0;
        var drops = new List<(string ItemId, int Quantity)>();

        for (int i = 0; i < state.Enemies.Count; i++)
        {
            CombatantState enemy = state.Enemies[i];
            if (!Database.Enemies.TryGetValue(enemy.DefinitionId, out EnemyDefinition? edef))
            {
                continue;
            }

            zennyAwarded += edef.GoldReward;
            SkillCodexEngine.RecordBestiaryKill(game, Database, edef.Id);

            for (int d = 0; d < edef.DropTable.Count; d++)
            {
                DropTableEntry entry = edef.DropTable[d];
                if (entry.Chance >= 1.0 || Rng.NextDouble() < entry.Chance)
                {
                    int qty = Math.Max(1, entry.Quantity);
                    game.Party.AddItem(entry.ItemId, qty);
                    drops.Add((entry.ItemId, qty));
                }
            }
        }

        game.Zenny += zennyAwarded;

        if (pack is not null && !isPracticeDrill)
        {
            game.WorldSlice.DefeatedPackIds.Add(pack.Id);
        }

        HavenTickResult? havenTick = isPracticeDrill
            ? null
            : HavenEngine.AdvanceBattleTicks(game, Database, 1);

        var bondAwards = new List<BondAwardResult>();
        if (!isPracticeDrill)
        {
            for (int s = 0; s < 3; s++)
            {
                CombatantState? front = FormationRules.GetHeroAtSlot(state, s);
                if (front is not null &&
                    front.IsAlive &&
                    !string.Equals(front.DefinitionId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal))
                {
                    BondAwardResult award = BondEngine.RecordCombatSynergy(game, Database, front.DefinitionId);
                    if (award.Success && award.XpApplied > 0)
                    {
                        bondAwards.Add(award);
                    }
                }
            }
        }

        int partyCount = game.Party.Heroes.Count;
        string expScopeLabel = partyCount == 1 ? "1 hero" : $"all {partyCount} heroes";

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = state.RoundNumber,
            Phase = CombatPhase.BattleEnded,
            EventType = TelemetryEventType.CombatSummary,
            Value = baseExp,
            StrainBefore = state.ActiveStrain,
            StrainAfter = committedStrain,
            Summary = $"Victory in {state.RoundNumber} rd(s)! +{baseExp} EXP ({expScopeLabel}), +{expResult.PartyXpBankAdded} XP Bank, +{zennyAwarded} Zenny, Delve Strain {committedStrain}%."
        });

        return new BattleEndSummary
        {
            Outcome = CombatOutcome.Victory,
            RoundsElapsed = state.RoundNumber,
            ParRounds = state.ParRounds,
            EarnedEfficiencyBonus = earnedEfficiency,
            BaseExpPerHero = baseExp,
            PartyXpBankAdded = expResult.PartyXpBankAdded,
            ZennyAwarded = zennyAwarded,
            DroppedItems = drops,
            ExhaustedHeroIds = exhaustedHeroIds,
            CommittedDelveStrain = committedStrain,
            ExpResult = expResult,
            HavenTickResult = havenTick,
            BondAwards = bondAwards
        };
    }

    // =========================================================================
    // HELPER UTILITIES
    // =========================================================================

    private void HandlePostOverburnChecks(GameState game, CombatState state)
    {
        // Note: IronboundCollapse already sets Outcome & Phase in StrainEngine.
        if (state.Outcome != CombatOutcome.Ongoing)
        {
            return;
        }

        // Check Boss Phase Pips for any enemies damaged by Overburn Shockwave (including Phase-2 summons & logs).
        DifficultyPresetDefinition preset = Database.GetDifficultyPreset(state.DifficultyPreset);
        int initialCount = state.Enemies.Count;
        for (int i = 0; i < initialCount; i++)
        {
            CombatantState foe = state.Enemies[i];
            if (foe.IsAlive)
            {
                CheckBossPhaseTransition(state, foe, preset, game);
            }
        }
    }

    private void CheckBossPhaseTransition(
        CombatState state,
        CombatantState enemy,
        DifficultyPresetDefinition preset,
        GameState game)
    {
        if (!enemy.IsAlive || !Database.Enemies.TryGetValue(enemy.DefinitionId, out EnemyDefinition? def))
        {
            return;
        }

        BossPhaseTransition transition = EnemyAi.EvaluateBossPhaseTransition(enemy, def);
        if (!transition.Transitioned)
        {
            return;
        }

        state.RoundLog.Add(new CombatLogEntry
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            ActorId = enemy.Id,
            ActionName = $"Phase {transition.NewPhaseIndex + 1}",
            Message = $"{enemy.DisplayName} crossed a Phase Pip into Phase {transition.NewPhaseIndex + 1} (Flat Barrier: {transition.NewFlatBarrierValue})."
        });

        if (transition.ShouldTriggerPhaseSummon && !string.IsNullOrWhiteSpace(transition.SummonEnemyId))
        {
            SpawnSwarmAdds(state, transition.SummonEnemyId, transition.SummonCount, preset, game);
        }
    }

    private int SpawnSwarmAdds(
        CombatState state,
        string summonEnemyId,
        int summonCount,
        DifficultyPresetDefinition preset,
        GameState game)
    {
        if (!Database.Enemies.TryGetValue(summonEnemyId, out EnemyDefinition? summonDef))
        {
            return 0;
        }

        int aliveSame = 0;
        for (int i = 0; i < state.Enemies.Count; i++)
        {
            if (state.Enemies[i].IsAlive &&
                string.Equals(state.Enemies[i].DefinitionId, summonEnemyId, StringComparison.Ordinal))
            {
                aliveSame++;
            }
        }

        int toSpawn = Math.Min(Math.Max(0, summonCount), Math.Max(0, 2 - aliveSame));
        for (int k = 0; k < toSpawn; k++)
        {
            int idx = state.Enemies.Count;
            CombatantState add = CreateEnemyCombatant(
                summonDef,
                $"{summonEnemyId}_spawn_{idx}",
                idx,
                preset,
                game.Party.ScannedEnemyIds.Contains(summonEnemyId),
                game.Haven.PracticeGolemMode);
            state.Enemies.Add(add);
        }

        return toSpawn;
    }

    private CombatantState CreateEnemyCombatant(
        EnemyDefinition def,
        string instanceId,
        int slotIndex,
        DifficultyPresetDefinition preset,
        bool isScanned,
        string practiceGolemMode)
    {
        int scaledHp = def.BossArchetype == BossArchetype.PracticeGolem
            ? def.Stats.Hp
            : Math.Max(1, (int)Math.Round(def.Stats.Hp * preset.EnemyHpMult, MidpointRounding.AwayFromZero));

        var enemy = new CombatantState
        {
            Id = instanceId,
            DefinitionId = def.Id,
            DisplayName = def.Name,
            IsPlayer = false,
            IsBoss = def.IsBoss,
            BossArchetype = def.BossArchetype,
            SlotIndex = slotIndex,
            Level = def.Level,
            MaxHp = scaledHp,
            EffectiveMaxHp = scaledHp,
            CurrentHp = scaledHp,
            MaxAp = def.Stats.Ap,
            CurrentAp = def.Stats.Ap,
            Pwr = def.Stats.Pwr,
            Def = def.Stats.Def,
            Int = def.Stats.Int,
            Mdef = def.Stats.Mdef,
            Agl = def.Stats.Agl,
            Lck = def.Stats.Lck,
            IsScanned = isScanned,
            ElementAffinities = new Dictionary<ElementType, ElementAffinity>(def.ElementAffinities)
        };

        EnemyAi.InitializeEnemyCombatant(enemy, def, practiceGolemMode);
        return enemy;
    }

    private Dictionary<string, string?> BuildEnemySkillPreviewMap(GameState game, CombatState state)
    {
        var map = new Dictionary<string, string?>(StringComparer.Ordinal);
        for (int i = 0; i < state.Enemies.Count; i++)
        {
            CombatantState enemy = state.Enemies[i];
            if (!enemy.IsAlive) continue;
            map[enemy.Id] = EnemyAi.PreviewNextSkillId(enemy, state, Database, game.Haven.PracticeGolemMode);
        }

        return map;
    }

    private static void SyncProgressionFlags(GameState game, CombatState state)
    {
        state.BoundProgression = game.Progression;
        state.AllowReserveLanes = game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes);
        state.AllowElementalCombos = game.Progression.HasFeature(CanonicalFeatureFlags.ElementalCombos);
        state.AllowKithResonance = game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance);
    }

    private static bool IsDirectFrontCastableSkillCategory(SkillCategory category) => category is
        SkillCategory.Base or
        SkillCategory.CodexEnemy or
        SkillCategory.CodexMentor or
        SkillCategory.KithArt or
        SkillCategory.Dragon or
        SkillCategory.Hybrid;

    private static bool IsValidKithArtSkill(SkillDefinition skill) =>
        skill.Category == SkillCategory.KithArt ||
        (skill.Category is SkillCategory.Base or SkillCategory.CodexEnemy or SkillCategory.CodexMentor &&
         skill.StrainCost > 0);

    private CombatOrder SanitizeCombatOrderForProgression(
        GameState game,
        CombatState state,
        CombatantState actor,
        CombatOrder order,
        out SkillDefinition? baseSkill)
    {
        baseSkill = null;
        if (order.ActionType is CombatActionType.Skill or CombatActionType.KithArt &&
            !string.IsNullOrWhiteSpace(order.SkillId))
        {
            Database.Skills.TryGetValue(order.SkillId, out baseSkill);
        }

        bool isCastableSkillCategory = baseSkill is not null &&
            IsDirectFrontCastableSkillCategory(baseSkill.Category);

        bool isValidDragonOrder = baseSkill is not null &&
            game.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom) &&
            actor.IsDragon &&
            state.Dragon?.IsActive == true &&
            state.Dragon.ActiveDragonSkillIds is not null &&
            state.Dragon.ActiveDragonSkillIds.Contains(baseSkill.Id, StringComparer.Ordinal);

        bool isOnCooldown = baseSkill is not null &&
            actor.SkillCooldowns.TryGetValue(baseSkill.Id, out int cooldownTurns) &&
            cooldownTurns > 0;

        bool isValidKithOrder = baseSkill is not null &&
            !actor.IsDragon &&
            IsValidKithArtSkill(baseSkill) &&
            KithResonanceEngine.ValidateKithArtOrder(
                Database, state, actor.DefinitionId, baseSkill.Id, game, checkStrainAvailability: false).IsValid;

        bool actorOwnsHumanCombatSkill = baseSkill is not null &&
            !actor.IsDragon &&
            baseSkill.Category is not (SkillCategory.Dragon or SkillCategory.Hybrid or SkillCategory.KithArt) &&
            SkillCodexEngine.GetHeroAvailableCombatSkills(game, Database, actor.DefinitionId)
                .Contains(baseSkill.Id, StringComparer.Ordinal);

        bool fallbackToAttack = order.ActionType switch
        {
            CombatActionType.Attack => false,
            CombatActionType.KithArt =>
                isOnCooldown ||
                !game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance) ||
                !isValidKithOrder,
            CombatActionType.Skill =>
                isOnCooldown ||
                !game.Progression.HasFeature(CanonicalFeatureFlags.HeroSkills) ||
                !isCastableSkillCategory ||
                (baseSkill!.Category is SkillCategory.Dragon or SkillCategory.Hybrid && !isValidDragonOrder) ||
                (baseSkill.Category == SkillCategory.KithArt && !isValidKithOrder) ||
                (baseSkill.StrainCost > 0 && !game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance)) ||
                (actor.IsDragon && !isValidDragonOrder) ||
                (!actor.IsDragon &&
                 baseSkill.Category is not (SkillCategory.Dragon or SkillCategory.Hybrid or SkillCategory.KithArt) &&
                 !actorOwnsHumanCombatSkill),
            _ => true
        };

        if (!fallbackToAttack)
        {
            return order;
        }

        if (order.ReservedStrainCost > 0)
        {
            KithResonanceEngine.ReleaseReservedStrain(state, order.ReservedStrainCost);
        }

        baseSkill = null;
        return new CombatOrder
        {
            ActorId = actor.Id,
            ActorSlotIndex = actor.SlotIndex,
            IsPlayer = true,
            ActionType = CombatActionType.Attack,
            TargetIndex = order.TargetIndex,
            TargetId = order.TargetId
        };
    }

    private void RecordWeaknessBreakInsight(
        GameState game,
        CombatState state,
        CombatantState actor,
        CombatantState enemy)
    {
        if (!game.Progression.HasFeature(CanonicalFeatureFlags.ScanCodex))
        {
            return;
        }

        IReadOnlyList<SkillInsightResult> results = SkillCodexEngine.RecordWeaknessBreak(game, Database, enemy.DefinitionId);
        for (int i = 0; i < results.Count; i++)
        {
            RecordInsightTelemetry(game, state, actor.Id, enemy.Id, results[i]);
        }
    }

    private static void RecordInsightTelemetry(
        GameState game,
        CombatState state,
        string actorId,
        string targetId,
        SkillInsightResult result)
    {
        if (!result.Success || result.PipsAdded <= 0)
        {
            return;
        }

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = state.RoundNumber,
            Phase = state.Phase,
            EventType = TelemetryEventType.InsightGain,
            ActorId = actorId,
            TargetId = targetId,
            SkillId = result.SkillId,
            Value = result.PipsAdded,
            StrainBefore = state.ActiveStrain,
            StrainAfter = state.ActiveStrain,
            Summary = $"Gained +{result.PipsAdded} Insight Pip(s) for {result.SkillId} ({result.CurrentPips}/{result.RequiredPips})."
        });

        if (result.NewlyLearned)
        {
            game.Telemetry.Record(new TelemetryEvent
            {
                RoundNumber = state.RoundNumber,
                Phase = state.Phase,
                EventType = TelemetryEventType.SkillLearned,
                ActorId = actorId,
                TargetId = targetId,
                SkillId = result.SkillId,
                Value = result.RequiredPips,
                StrainBefore = state.ActiveStrain,
                StrainAfter = state.ActiveStrain,
                Summary = $"Learned Azure Rune Codex skill '{result.SkillId}' into open Party Skill Codex!"
            });
        }
    }

    private static void ApplyAllyScopedStatusEffects(
        CombatState state,
        CombatantState caster,
        IReadOnlyList<StatusEffectSpec> specs,
        TargetScope defaultScope,
        bool hasChainConductor,
        IReadOnlyList<CombatantState> defaultTargets)
    {
        for (int i = 0; i < specs.Count; i++)
        {
            StatusEffectSpec spec = specs[i];
            if (spec.ParsedStatusId is null)
            {
                continue;
            }

            IReadOnlyList<CombatantState> recipients;
            if (string.Equals(spec.Target, "kael", StringComparison.OrdinalIgnoreCase))
            {
                CombatantState? kael = HeroStatCalculator.FindHeroCombatant(state, HeroStatCalculator.KaelHeroId);
                recipients = kael is not null && kael.IsAlive ? [kael] : [];
            }
            else if (string.Equals(spec.Target, "self", StringComparison.OrdinalIgnoreCase))
            {
                recipients = caster.IsAlive ? [caster] : [];
            }
            else if (string.Equals(spec.Target, "front_allies", StringComparison.OrdinalIgnoreCase))
            {
                recipients = GetLivingFrontHeroes(state);
            }
            else if (defaultScope == TargetScope.Self)
            {
                recipients = caster.IsAlive ? [caster] : [];
            }
            else if (defaultScope == TargetScope.FrontAllies)
            {
                recipients = GetLivingFrontHeroes(state);
            }
            else if (defaultScope == TargetScope.AllAllies)
            {
                recipients = state.Heroes.Where(h => h.IsAlive && !h.IsMerged).ToList();
            }
            else
            {
                recipients = defaultTargets;
            }

            for (int r = 0; r < recipients.Count; r++)
            {
                StatusEngine.ApplySkillStatusEffect(recipients[r], spec, caster.Id, hasChainConductor);
            }
        }
    }

    private static double ComputeBestElementMultiplier(CombatantState target, IReadOnlyList<ElementType> elements)
    {
        if (elements.Count == 0)
        {
            return 1.00;
        }

        double best = double.NegativeInfinity;
        for (int i = 0; i < elements.Count; i++)
        {
            ElementType elem = elements[i];
            ElementAffinity affinity = target.ElementAffinities.TryGetValue(elem, out ElementAffinity found)
                ? found
                : ElementAffinity.Neutral;
            double mult = CombatDomainHelpers.GetElementAffinityMultiplier(affinity);
            if (mult > best)
            {
                best = mult;
            }
        }

        return double.IsNegativeInfinity(best) ? 1.00 : best;
    }

    private bool HasChainConductorInChain(GameState game, CombatantState actor, ComboChainContext? chain)
    {
        if (MentorEngine.HeroHasCreed(game, Database, actor.DefinitionId, CanonicalCreedIds.ChainConductor))
        {
            return true;
        }

        if (chain is not null)
        {
            for (int i = 0; i < chain.ChainActorIds.Count; i++)
            {
                if (MentorEngine.HeroHasCreed(game, Database, chain.ChainActorIds[i], CanonicalCreedIds.ChainConductor))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static List<CombatantState> ResolveEnemyTargets(CombatState state, TargetScope scope, int targetIndex)
    {
        if (scope == TargetScope.AllEnemies)
        {
            return state.Enemies.Where(e => e.IsAlive).ToList();
        }

        if (targetIndex >= 0 && targetIndex < state.Enemies.Count && state.Enemies[targetIndex].IsAlive)
        {
            return [state.Enemies[targetIndex]];
        }

        for (int i = 0; i < state.Enemies.Count; i++)
        {
            if (state.Enemies[i].IsAlive)
            {
                return [state.Enemies[i]];
            }
        }

        return [];
    }

    private static List<CombatantState> ResolveAllyTargets(
        CombatState state,
        CombatantState caster,
        TargetScope scope,
        int targetIndex,
        string? targetId)
    {
        return scope switch
        {
            TargetScope.Self => caster.IsAlive ? [caster] : [],
            TargetScope.FrontAllies => GetLivingFrontHeroes(state),
            TargetScope.AllAllies => state.Heroes.Where(h => h.IsAlive && !h.IsMerged).ToList(),
            TargetScope.SingleAlly => [ResolveSingleAllyTarget(state, caster, targetIndex, targetId)],
            _ => caster.IsAlive ? [caster] : []
        };
    }

    private static CombatantState ResolveSingleAllyTarget(
        CombatState state,
        CombatantState caster,
        int targetIndex,
        string? targetId)
    {
        if (!string.IsNullOrWhiteSpace(targetId))
        {
            CombatantState? byId = HeroStatCalculator.FindHeroCombatant(state, targetId);
            if (byId is not null && byId.IsAlive && !byId.IsMerged)
            {
                return byId;
            }
        }

        if (targetIndex is >= 0 and <= 5)
        {
            CombatantState? bySlot = FormationRules.GetHeroAtSlot(state, targetIndex);
            if (bySlot is not null && bySlot.IsAlive && !bySlot.IsMerged)
            {
                return bySlot;
            }
        }

        return caster;
    }

    private static List<CombatantState> GetLivingFrontHeroes(CombatState state)
    {
        var list = new List<CombatantState>(3);
        for (int s = 0; s < 3; s++)
        {
            CombatantState? h = FormationRules.GetHeroAtSlot(state, s);
            if (h is not null && h.IsAlive && !h.IsMerged)
            {
                list.Add(h);
            }
        }

        return list;
    }

    private static bool AnyEnemyAlive(CombatState state)
    {
        for (int i = 0; i < state.Enemies.Count; i++)
        {
            if (state.Enemies[i].IsAlive)
            {
                return true;
            }
        }

        return false;
    }

    private static bool AnyHeroAlive(CombatState state)
    {
        for (int i = 0; i < state.Heroes.Count; i++)
        {
            if (state.Heroes[i].IsAlive)
            {
                return true;
            }
        }

        return false;
    }

    private static int FindFirstAliveEnemyIndex(CombatState state)
    {
        for (int i = 0; i < state.Enemies.Count; i++)
        {
            if (state.Enemies[i].IsAlive)
            {
                return i;
            }
        }

        return -1;
    }

    private static HeroCombatStatSnapshot CreateFallbackHeroSnapshot(
        CombatantState hero,
        CombatState state,
        MealBuffSpec meal)
    {
        FormationSlotModifiers form = FormationRules.GetSlotModifiers(state.ActiveFormation, hero);
        StatusStatMultipliers status = StatusEngine.GetStatMultipliers(hero);
        DragonStatMultipliers d = (hero.IsDragon && state.Dragon.IsActive)
            ? state.Dragon.ResolvedMultipliers
            : DragonStatMultipliers.Identity;

        return new HeroCombatStatSnapshot
        {
            HeroId = hero.DefinitionId,
            EffectiveMaxHp = hero.EffectiveMaxHp,
            EffectiveMaxAp = hero.MaxAp,
            EffectivePwr = Math.Max(1.0, hero.Pwr * d.Pwr * meal.AllStatsMult * form.PwrMult * status.PwrMult),
            EffectiveDef = Math.Max(1.0, hero.Def * d.Def * meal.AllStatsMult * form.DefMult * status.TotalDefMult),
            EffectiveInt = Math.Max(1.0, hero.Int * d.Int * meal.AllStatsMult * form.IntMult * status.IntMult),
            EffectiveMdef = Math.Max(1.0, hero.Mdef * d.Mdef * meal.AllStatsMult * form.MdefMult * status.TotalMdefMult),
            EffectiveAgl = ExTurnCalculator.ComputeCombatEffectiveAgl(hero, state, meal.AllStatsMult),
            EffectiveLck = hero.Lck,
            MealAllStatsMult = meal.AllStatsMult,
            MealMaxHpMult = meal.MaxHpMult,
            MealStrainGainMult = meal.StrainGainMult,
            IsDragonScaled = hero.IsDragon && state.Dragon.IsActive
        };
    }

    private static RoundExecutionResult BuildRoundResult(
        int roundNumber,
        CombatOutcome outcome,
        IReadOnlyList<InitiativeRibbonEntry> ribbon,
        RoundExecutionTracker tracker,
        BattleEndSummary? battleEnd)
    {
        return new RoundExecutionResult
        {
            CompletedRoundNumber = roundNumber,
            Outcome = outcome,
            ReserveVentExecuted = tracker.ReserveVentExecuted,
            ReserveVentSkillId = tracker.ReserveVentSkillId,
            ExecutedRibbon = ribbon,
            CombosTriggered = tracker.CombosTriggered,
            ExTurnActors = tracker.ExTurnActors,
            DotTicks = tracker.DotTicks,
            EmergencyVaultTriggered = tracker.EmergencyVaultTriggered,
            BattleEnd = battleEnd
        };
    }
}
