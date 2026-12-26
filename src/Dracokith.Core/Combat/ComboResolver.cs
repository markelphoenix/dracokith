using Dracokith.Core.Data;
using Dracokith.Core.Models;

namespace Dracokith.Core.Combat;

/// <summary>
/// Six-tier deterministic combo resolution classification ordered from highest to lowest precedence (§4.2):
/// Catastrophe &gt; SignatureFinisher &gt; DirectionalFusion &gt; ResonanceAmp &gt; BuffBroadcast &gt; PhysicalChain.
/// </summary>
public enum ComboResolutionType
{
    None = 0,
    PhysicalChain = 1,
    BuffBroadcast = 2,
    ResonanceAmp = 3,
    DirectionalFusion = 4,
    SignatureFinisher = 5,
    Catastrophe = 6
}

/// <summary>
/// A single broadcastable buff queued on the active chain for Tier-5 Buff Broadcast resolution (§4.2).
/// </summary>
public sealed record BroadcastBuffOutput(
    StatusId SourceStatusId,
    StatusId BroadcastStatusId,
    int Duration,
    TargetScope TargetScope);

/// <summary>
/// Single actor entry on the sorted Phase-2 Initiative Ribbon (§4.1).
/// </summary>
public sealed record InitiativeRibbonEntry
{
    public string ActorId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public bool IsPlayer { get; init; }
    public int SlotOrEnemyIndex { get; init; }
    public int EffectiveAgl { get; init; }
    public int PriorityOffset { get; init; }
    public int RoundPriorityBonus { get; init; }
    public int InitiativeScore => EffectiveAgl + PriorityOffset + RoundPriorityBonus;
    public CombatOrder? Order { get; init; }
    public string? PreviewSkillId { get; init; }
    public bool IsGuardStance { get; init; }
    public int? ChainBracketId { get; init; }
}

/// <summary>
/// Detailed resolution for one ally action within a contiguous Phase-2 chain window (§4.2).
/// </summary>
public sealed record ComboStepResolution
{
    public ComboResolutionType ResolutionType { get; init; } = ComboResolutionType.None;
    public int ComboStepIndex { get; init; }
    public bool ReplacesClosingSkill { get; init; }
    public SkillDefinition? ReplacementSkill { get; init; }
    public string? ComboId { get; init; }
    public string? ComboDisplayName { get; init; }

    /// <summary>
    /// True for Directional Fusions (<c>combo_*</c>), whose magic damage uses <c>Max(EffATK, EffINT)</c> (§3.2).
    /// </summary>
    public bool UseMaxAtkOrInt { get; init; }

    /// <summary>
    /// Extra power multiplier applied by Radiant/Umbral Resonance Amp (<c>1.25</c> when active, else <c>1.00</c>).
    /// </summary>
    public double AmpPowerMult { get; init; } = 1.0;

    /// <summary>
    /// Effective elements after fusion, Dragon Affinity/Invert, or Radiant/Umbral amplification.
    /// </summary>
    public IReadOnlyList<ElementType> EffectiveElements { get; init; } = [];

    /// <summary>
    /// Bonus debuff cleanses on caster from Radiant Resonance Amp (<c>amp_radiant</c>).
    /// </summary>
    public int BonusSelfCleanseCount { get; init; }

    /// <summary>
    /// Bonus Boss Disrupt buildup from Umbral Resonance Amp (<c>amp_umbral</c>).
    /// </summary>
    public int BonusDisruptBuildup { get; init; }

    /// <summary>
    /// Broadcasted Front-Row buffs produced by Tier-5 Buff Broadcast (including <c>buff_ward_100 -&gt; buff_barrier_50</c> cap).
    /// </summary>
    public IReadOnlyList<BroadcastBuffOutput> BroadcastBuffs { get; init; } = [];

    /// <summary>
    /// Whether this step counts as an Elemental Combo for mentor feats (<c>elemental_combos_landed</c>) and Juno's assist.
    /// </summary>
    public bool IsElementalCombo => ResolutionType is
        ComboResolutionType.Catastrophe or
        ComboResolutionType.SignatureFinisher or
        ComboResolutionType.DirectionalFusion or
        ComboResolutionType.ResonanceAmp;
}

/// <summary>
/// UI-ready deterministic Chain Bracket preview shown in Phase 0 before round confirmation (§4.1).
/// </summary>
public sealed record ComboBracketPreview
{
    public int BracketId { get; init; }
    public IReadOnlyList<string> ActorIds { get; init; } = [];
    public IReadOnlyList<int> RibbonIndices { get; init; } = [];
    public ComboResolutionType HighestResolutionType { get; init; }
    public string? OutputComboId { get; init; }
    public string? OutputDisplayName { get; init; }
    public IReadOnlyList<ComboStepResolution> StepResolutions { get; init; } = [];
}

/// <summary>
/// Combined Phase-0 round preview containing the deterministic Initiative Ribbon and Chain Brackets.
/// </summary>
public sealed record RoundInitiativePreview
{
    public IReadOnlyList<InitiativeRibbonEntry> Ribbon { get; init; } = [];
    public IReadOnlyList<ComboBracketPreview> ChainBrackets { get; init; } = [];
}

/// <summary>
/// Mutable state tracking an active contiguous Front-Row ally chain during Phase-2 execution (or preview).
/// Resets whenever a living enemy acts between allies or an unchainable action breaks the link (§4.1).
/// </summary>
public sealed class ComboChainContext
{
    public int StepCount { get; set; }
    public bool LastWasOffensive { get; set; }
    public bool HasClockwiseFusion { get; set; }
    public ElementType? CurrentFusionStep2Element { get; set; }
    public ComboRecipeDefinition? ActiveRecipe { get; set; }
    public List<ElementType> LatestElements { get; } = [];
    public List<StatusId> PendingBroadcastSourceStatuses { get; } = [];
    public List<string> ChainActorIds { get; } = [];
    public int ChainDamageTotal { get; set; }

    public void Reset()
    {
        StepCount = 0;
        LastWasOffensive = false;
        HasClockwiseFusion = false;
        CurrentFusionStep2Element = null;
        ActiveRecipe = null;
        LatestElements.Clear();
        PendingBroadcastSourceStatuses.Clear();
        ChainActorIds.Clear();
        ChainDamageTotal = 0;
    }
}

/// <summary>
/// Deterministic Initiative Ribbon sorter, Chain Bracket previewer, 6-tier combo resolver,
/// clockwise 4-element wheel evaluator, <c>ComboMult</c> calculator, and multi-hit damage splitter (§3.2, §4.1–§4.2).
/// </summary>
public static class ComboResolver
{
    public const int GuardPriorityOffset = 1000;
    public const int RevertPriorityOffset = 15;

    /// <summary>
    /// Clockwise 4-element wheel: <c>Fire -&gt; Wind -&gt; Water -&gt; Earth -&gt; Fire</c> (§4.2).
    /// </summary>
    public static ElementType? GetNextClockwiseElement(ElementType element) => element switch
    {
        ElementType.Fire => ElementType.Wind,
        ElementType.Wind => ElementType.Water,
        ElementType.Water => ElementType.Earth,
        ElementType.Earth => ElementType.Fire,
        _ => null
    };

    public static bool IsWheelElement(ElementType element) => element is
        ElementType.Fire or
        ElementType.Wind or
        ElementType.Water or
        ElementType.Earth;

    public static bool IsAnyElementalTag(ElementType element) => element is
        ElementType.Fire or
        ElementType.Wind or
        ElementType.Water or
        ElementType.Earth or
        ElementType.Radiant or
        ElementType.Umbral;

    /// <summary>
    /// Exact §3.2 Step 2 &amp; #52 additive Combo Multiplier formula:
    /// Step 0 = <c>1.00</c>; Step &gt;= 1 = <c>Min(2.00, Min(1.50, 1.00 + 0.10 * step) + externalBonuses)</c>.
    /// </summary>
    public static double ComputeComboMultiplier(
        int comboStepIndex,
        double creedComboBonus = 0.0,
        double mealComboBonus = 0.0,
        double accessoryComboBonus = 0.0,
        double ventComboBonus = 0.0)
    {
        if (comboStepIndex <= 0)
        {
            return 1.00;
        }

        double baseChain = Math.Min(1.50, 1.00 + 0.10 * comboStepIndex);
        double externalComboBonus = Math.Max(0.0, creedComboBonus)
                                  + Math.Max(0.0, mealComboBonus)
                                  + Math.Max(0.0, accessoryComboBonus)
                                  + Math.Max(0.0, ventComboBonus);
        return Math.Min(2.00, baseChain + externalComboBonus);
    }

    /// <summary>
    /// Splits final post-barrier damage cleanly across <paramref name="hitCount"/> visual hits
    /// after a single <c>FlatBarrier</c> check, adding any remainder to the final hit so <c>sum(hits) == finalDamage</c> (§3.2).
    /// </summary>
    public static int[] SplitDamageAcrossHits(int finalDamage, int hitCount)
    {
        int count = Math.Max(1, hitCount);
        int[] hits = new int[count];
        if (finalDamage <= 0)
        {
            return hits;
        }

        int perHit = finalDamage / count;
        int remainder = finalDamage % count;
        for (int i = 0; i < count; i++)
        {
            hits[i] = perHit;
        }

        hits[count - 1] += remainder;
        return hits;
    }

    /// <summary>
    /// Resolves the effective elemental tags for an actor's skill (accounting for Dragon Affinity,
    /// <c>chassis_bond</c> partner element inheritance, and <c>catalyst_invert</c> element flipping).
    /// </summary>
    public static IReadOnlyList<ElementType> GetEffectiveSkillElements(
        SkillDefinition? skill,
        CombatantState actor,
        DragonTransformState? dragon)
    {
        if (skill is null)
        {
            return [ElementType.Physical];
        }

        if (skill.IsOverburnShockwave)
        {
            return [ElementType.NonElemental];
        }

        if (actor.IsDragon && dragon is { IsActive: true })
        {
            if (string.Equals(skill.Id, "skill_drg_breath", StringComparison.Ordinal))
            {
                if (dragon.ResolvedElement != ElementType.NonElemental)
                {
                    return [dragon.ResolvedElement];
                }
            }
            else if (skill.Category == SkillCategory.Dragon &&
                     skill.DamageType == DamageCategory.Breath &&
                     IsWheelElement(dragon.ResolvedElement))
            {
                return [dragon.ResolvedElement];
            }
        }

        return skill.Elements.Count > 0 ? skill.Elements : [ElementType.Physical];
    }

    /// <summary>
    /// Builds the deterministically sorted Phase-2 Initiative Ribbon (§4.1):
    /// descending by <c>EffAGL + PriorityOffset + RoundPriorityBonus</c>,
    /// tie-broken by <c>IsPlayer &gt; LowerSlotIndex &gt; LowerEnemyIndex</c>.
    /// When <paramref name="previewPhase1Vent"/> is true, simulates Phase-1 Reserve Vent Haste/Priority effects
    /// non-destructively so Phase-0 previews reflect <c>vent_torin_slipstream_vent</c>.
    /// </summary>
    public static IReadOnlyList<InitiativeRibbonEntry> BuildInitiativeRibbon(
        CombatState state,
        BalanceDatabase db,
        IReadOnlyDictionary<string, string?>? plannedEnemySkillIds = null,
        double mealAllStatsMult = 1.0,
        bool previewPhase1Vent = false)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(db);

        bool ventGrantsFrontHaste = false;
        int ventFrontPriorityBonus = 0;

        if (previewPhase1Vent &&
            state.QueuedReserveVent is { SkillId: not null } ventOrder &&
            db.Skills.TryGetValue(ventOrder.SkillId, out SkillDefinition? ventSkill))
        {
            CombatantState? ventActor = FormationRules.GetHeroAtSlot(state, ventOrder.ActorSlotIndex);
            if (ventActor is not null && ventActor.IsAlive && state.ActiveStrain >= ventSkill.StrainCost)
            {
                ventFrontPriorityBonus = ventSkill.RoundPriorityBonus;
                for (int i = 0; i < ventSkill.StatusEffects.Count; i++)
                {
                    if (ventSkill.StatusEffects[i].ParsedStatusId == StatusId.BuffHaste)
                    {
                        ventGrantsFrontHaste = true;
                        break;
                    }
                }
            }
        }

        var entries = new List<InitiativeRibbonEntry>(3 + state.Enemies.Count);

        // Precompute Front Slot 0 preview EffAGL for Relay inheritance if needed
        CombatantState? slot0Hero = FormationRules.GetHeroAtSlot(state, 0);
        int slot0PreviewAgl = 1;
        if (slot0Hero is not null && slot0Hero.IsAlive && !slot0Hero.IsMerged)
        {
            slot0PreviewAgl = ComputePreviewHeroOwnAgl(slot0Hero, state, mealAllStatsMult, ventGrantsFrontHaste);
        }

        // Front-Row Heroes (slots 0..2)
        for (int slot = 0; slot < 3; slot++)
        {
            CombatantState? hero = FormationRules.GetHeroAtSlot(state, slot);
            if (hero is null || !hero.IsAlive || hero.IsMerged)
            {
                continue;
            }

            CombatOrder? order = state.QueuedFrontOrders[slot];
            if (order is null)
            {
                continue;
            }

            if (order.ActionType == CombatActionType.Scan)
            {
                // Scan is a free Phase-0 action, never occupies Phase-2 Initiative.
                continue;
            }

            int ownAgl = ComputePreviewHeroOwnAgl(hero, state, mealAllStatsMult, ventGrantsFrontHaste);
            int effAgl = FormationRules.ResolveRelayEffectiveAgl(
                state.ActiveFormation,
                slot,
                isFrontRow: true,
                ownAgl,
                slot0Hero,
                slot0PreviewAgl);

            int priorityOffset = GetOrderPriorityOffset(order, db);
            int roundPriority = hero.RoundPriorityBonus + ventFrontPriorityBonus;

            entries.Add(new InitiativeRibbonEntry
            {
                ActorId = hero.Id,
                DisplayName = hero.DisplayName,
                IsPlayer = true,
                SlotOrEnemyIndex = slot,
                EffectiveAgl = effAgl,
                PriorityOffset = priorityOffset,
                RoundPriorityBonus = roundPriority,
                Order = order,
                PreviewSkillId = order.SkillId,
                IsGuardStance = order.ActionType == CombatActionType.Guard
            });
        }

        // Living Enemies (unless Ambush Opening EX Turn suppresses enemy actions in Round 1)
        bool enemiesAct = !(state.IsAmbushEx && state.RoundNumber == 1);
        if (enemiesAct)
        {
            for (int i = 0; i < state.Enemies.Count; i++)
            {
                CombatantState enemy = state.Enemies[i];
                if (!enemy.IsAlive)
                {
                    continue;
                }

                int effAgl = ExTurnCalculator.ComputeCombatEffectiveAgl(enemy, state, mealAllStatsMult);
                string? plannedSkillId = null;
                if (plannedEnemySkillIds is not null && plannedEnemySkillIds.TryGetValue(enemy.Id, out string? sid))
                {
                    plannedSkillId = sid;
                }

                int priorityOffset = 0;
                if (!string.IsNullOrWhiteSpace(plannedSkillId) && db.Skills.TryGetValue(plannedSkillId, out SkillDefinition? enemySkill))
                {
                    priorityOffset = enemySkill.PriorityOffset;
                }

                entries.Add(new InitiativeRibbonEntry
                {
                    ActorId = enemy.Id,
                    DisplayName = enemy.DisplayName,
                    IsPlayer = false,
                    SlotOrEnemyIndex = i,
                    EffectiveAgl = effAgl,
                    PriorityOffset = priorityOffset,
                    RoundPriorityBonus = enemy.RoundPriorityBonus,
                    Order = null,
                    PreviewSkillId = plannedSkillId,
                    IsGuardStance = false
                });
            }
        }

        entries.Sort(CompareInitiativeEntries);

        if (previewPhase1Vent)
        {
            SimulateMidRoundPriorityBonuses(state, db, entries);
        }

        return entries;
    }

    private static void SimulateMidRoundPriorityBonuses(
        CombatState state,
        BalanceDatabase db,
        List<InitiativeRibbonEntry> entries)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            InitiativeRibbonEntry entry = entries[i];
            if (!entry.IsPlayer ||
                entry.Order is not { ActionType: CombatActionType.Skill or CombatActionType.KithArt, SkillId: not null } order ||
                !db.Skills.TryGetValue(order.SkillId, out SkillDefinition? skill) ||
                skill.RoundPriorityBonus == 0)
            {
                continue;
            }

            if (skill.DamageType is DamageCategory.Physical or DamageCategory.Magic or DamageCategory.Breath)
            {
                continue;
            }

            CombatantState? caster = FormationRules.GetHeroAtSlot(state, entry.SlotOrEnemyIndex);
            if (caster is null || !caster.IsAlive || caster.IsMerged)
            {
                continue;
            }

            if (caster.CurrentAp < skill.ApCost ||
                (caster.SkillCooldowns.TryGetValue(skill.Id, out int cd) && cd > 0))
            {
                continue;
            }

            if (caster.IsDragon &&
                (state.Dragon?.IsActive != true ||
                 state.Dragon.ActiveDragonSkillIds is null ||
                 !state.Dragon.ActiveDragonSkillIds.Contains(skill.Id, StringComparer.Ordinal)))
            {
                continue;
            }

            bool affectsAllFront = skill.TargetScope is TargetScope.FrontAllies or TargetScope.AllAllies;
            bool changed = false;
            for (int j = i + 1; j < entries.Count; j++)
            {
                InitiativeRibbonEntry candidate = entries[j];
                if (!candidate.IsPlayer)
                {
                    continue;
                }

                bool matchesTarget = affectsAllFront ||
                    (skill.TargetScope == TargetScope.SingleAlly &&
                     ((order.TargetIndex >= 0 && candidate.SlotOrEnemyIndex == order.TargetIndex) ||
                      (!string.IsNullOrWhiteSpace(order.TargetId) &&
                       string.Equals(candidate.ActorId, order.TargetId, StringComparison.Ordinal))));

                if (matchesTarget)
                {
                    entries[j] = candidate with
                    {
                        RoundPriorityBonus = candidate.RoundPriorityBonus + skill.RoundPriorityBonus
                    };
                    changed = true;
                }
            }

            if (changed && i + 1 < entries.Count)
            {
                entries.Sort(
                    i + 1,
                    entries.Count - (i + 1),
                    Comparer<InitiativeRibbonEntry>.Create(CompareInitiativeEntries));
            }
        }
    }

    /// <summary>
    /// Computes both the deterministic Initiative Ribbon and glowing Chain Bracket Previews
    /// for Phase-0 display before round confirmation (§4.1–§4.2).
    /// </summary>
    public static RoundInitiativePreview PreviewInitiativeAndChains(
        CombatState state,
        BalanceDatabase db,
        IReadOnlyDictionary<string, string?>? plannedEnemySkillIds = null,
        double mealAllStatsMult = 1.0)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(db);

        IReadOnlyList<InitiativeRibbonEntry> rawRibbon = BuildInitiativeRibbon(
            state,
            db,
            plannedEnemySkillIds,
            mealAllStatsMult,
            previewPhase1Vent: true);

        if (!state.IsElementalCombosAllowed)
        {
            return new RoundInitiativePreview
            {
                Ribbon = rawRibbon,
                ChainBrackets = []
            };
        }

        var ribbonWithBrackets = rawRibbon.ToList();
        var brackets = new List<ComboBracketPreview>();

        var chain = new ComboChainContext();
        var currentActorIds = new List<string>();
        var currentRibbonIndices = new List<int>();
        var currentSteps = new List<ComboStepResolution>();
        int nextBracketId = 1;

        void FlushBracket()
        {
            if (currentActorIds.Count >= 2 &&
                currentSteps.Any(s => s.ResolutionType != ComboResolutionType.None))
            {
                ComboStepResolution best = currentSteps
                    .OrderByDescending(s => (int)s.ResolutionType)
                    .ThenByDescending(s => s.ComboStepIndex)
                    .First();

                int bracketId = nextBracketId++;
                for (int k = 0; k < currentRibbonIndices.Count; k++)
                {
                    int idx = currentRibbonIndices[k];
                    ribbonWithBrackets[idx] = ribbonWithBrackets[idx] with { ChainBracketId = bracketId };
                }

                brackets.Add(new ComboBracketPreview
                {
                    BracketId = bracketId,
                    ActorIds = [.. currentActorIds],
                    RibbonIndices = [.. currentRibbonIndices],
                    HighestResolutionType = best.ResolutionType,
                    OutputComboId = best.ComboId,
                    OutputDisplayName = best.ComboDisplayName,
                    StepResolutions = [.. currentSteps]
                });
            }

            currentActorIds.Clear();
            currentRibbonIndices.Clear();
            currentSteps.Clear();
            chain.Reset();
        }

        for (int i = 0; i < ribbonWithBrackets.Count; i++)
        {
            InitiativeRibbonEntry entry = ribbonWithBrackets[i];
            if (!entry.IsPlayer)
            {
                // Living enemy separates Front-Row allies -> breaks contiguous chain window!
                FlushBracket();
                continue;
            }

            if (entry.IsGuardStance || entry.Order is null)
            {
                // Guard stance executes before attacks and does not break subsequent links.
                continue;
            }

            CombatantState? actor = FormationRules.GetHeroAtSlot(state, entry.SlotOrEnemyIndex);
            if (actor is null || !actor.IsAlive || actor.IsMerged)
            {
                continue;
            }

            if (!IsOrderChainEligible(entry.Order))
            {
                FlushBracket();
                continue;
            }

            SkillDefinition? skill = ResolveOrderSkill(entry.Order, db);
            ComboStepResolution stepRes = ResolveAndAdvanceChain(chain, actor, entry.Order, skill, state.Dragon, db);

            if (stepRes.ComboStepIndex == 0 && currentActorIds.Count > 0)
            {
                // Previous action could not link with this one; flush prior bracket and start new chain at this actor.
                FlushBracket();
                stepRes = ResolveAndAdvanceChain(chain, actor, entry.Order, skill, state.Dragon, db);
            }

            currentActorIds.Add(actor.Id);
            currentRibbonIndices.Add(i);
            currentSteps.Add(stepRes);
        }

        FlushBracket();

        return new RoundInitiativePreview
        {
            Ribbon = ribbonWithBrackets,
            ChainBrackets = brackets
        };
    }

    /// <summary>
    /// Evaluates a single Front-Row ally action against <paramref name="chain"/> using exact 6-tier precedence:
    /// <c>Catastrophe &gt; Signature Finisher &gt; Directional Fusion &gt; Radiant/Umbral Amp &gt; Buff Broadcast &gt; Physical Chain</c>,
    /// and advances <paramref name="chain"/> in place (§4.2).
    /// </summary>
    public static ComboStepResolution ResolveAndAdvanceChain(
        ComboChainContext chain,
        CombatantState actor,
        CombatOrder order,
        SkillDefinition? skill,
        DragonTransformState? dragon,
        BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(db);

        if (!IsOrderChainEligible(order))
        {
            chain.Reset();
            return new ComboStepResolution
            {
                ResolutionType = ComboResolutionType.None,
                ComboStepIndex = 0,
                EffectiveElements = GetEffectiveSkillElements(skill, actor, dragon)
            };
        }

        bool isOffensive = IsOrderOffensive(order, skill);
        IReadOnlyList<ElementType> effectiveElements = GetEffectiveSkillElements(skill, actor, dragon);

        // If chain is empty (Step 1), seed the chain with this action's properties.
        if (chain.StepCount == 0)
        {
            SeedChainStep1(chain, actor, skill, isOffensive, effectiveElements);
            return new ComboStepResolution
            {
                ResolutionType = ComboResolutionType.None,
                ComboStepIndex = 0,
                EffectiveElements = effectiveElements
            };
        }

        // === TIER 1: Tier-4 Dragon Catastrophe ===
        if (TryResolveCatastrophe(chain, actor, skill, dragon, db, out SkillDefinition? catastropheSkill, out ElementType catastropheElem))
        {
            int stepIndex = chain.StepCount;
            chain.StepCount++;
            chain.LastWasOffensive = true;
            chain.HasClockwiseFusion = true;
            chain.CurrentFusionStep2Element = catastropheElem;
            chain.LatestElements.Clear();
            chain.LatestElements.Add(catastropheElem);
            chain.PendingBroadcastSourceStatuses.Clear();
            chain.ChainActorIds.Add(actor.Id);

            return new ComboStepResolution
            {
                ResolutionType = ComboResolutionType.Catastrophe,
                ComboStepIndex = stepIndex,
                ReplacesClosingSkill = true,
                ReplacementSkill = catastropheSkill,
                ComboId = catastropheSkill!.Id,
                ComboDisplayName = catastropheSkill.Name,
                UseMaxAtkOrInt = false,
                EffectiveElements = catastropheSkill.Elements
            };
        }

        // === TIER 2: Companion Signature Martial Finisher ===
        if (TryResolveSignatureFinisher(chain, skill, db, out SkillDefinition? finisherSkill, out ElementType? finisherStep2Elem))
        {
            int stepIndex = chain.StepCount;
            chain.StepCount++;
            chain.LastWasOffensive = true;
            chain.LatestElements.Clear();
            if (finisherStep2Elem is { } s2 && IsWheelElement(s2))
            {
                chain.HasClockwiseFusion = true;
                chain.CurrentFusionStep2Element = s2;
                chain.LatestElements.Add(s2);
            }
            else
            {
                chain.LatestElements.AddRange(finisherSkill!.Elements);
            }
            chain.PendingBroadcastSourceStatuses.Clear();
            chain.ChainActorIds.Add(actor.Id);

            return new ComboStepResolution
            {
                ResolutionType = ComboResolutionType.SignatureFinisher,
                ComboStepIndex = stepIndex,
                ReplacesClosingSkill = true,
                ReplacementSkill = finisherSkill,
                ComboId = finisherSkill!.Id,
                ComboDisplayName = finisherSkill.Name,
                UseMaxAtkOrInt = false,
                EffectiveElements = finisherSkill.Elements
            };
        }

        // === TIER 3: Directional Elemental Fusion (Fire->Wind->Water->Earth->Fire) ===
        if (isOffensive &&
            TryResolveDirectionalFusion(chain, skill, effectiveElements, db, out SkillDefinition? fusionSkill, out ComboRecipeDefinition? matchedRecipe))
        {
            int stepIndex = chain.StepCount;
            chain.StepCount++;
            chain.LastWasOffensive = true;
            chain.HasClockwiseFusion = true;
            chain.CurrentFusionStep2Element = matchedRecipe!.Step2Element;
            chain.ActiveRecipe = matchedRecipe;
            chain.LatestElements.Clear();
            chain.LatestElements.Add(matchedRecipe.Step2Element);
            chain.PendingBroadcastSourceStatuses.Clear();
            chain.ChainActorIds.Add(actor.Id);

            return new ComboStepResolution
            {
                ResolutionType = ComboResolutionType.DirectionalFusion,
                ComboStepIndex = stepIndex,
                ReplacesClosingSkill = true,
                ReplacementSkill = fusionSkill,
                ComboId = fusionSkill!.Id,
                ComboDisplayName = fusionSkill.Name,
                UseMaxAtkOrInt = true,
                EffectiveElements = fusionSkill.Elements
            };
        }

        // === TIER 4: Radiant / Umbral Resonance Amp ===
        if (isOffensive &&
            TryResolveResonanceAmp(chain, effectiveElements, out bool hasRadiant, out bool hasUmbral, out List<ElementType> ampedElements))
        {
            int stepIndex = chain.StepCount;
            chain.StepCount++;
            chain.LastWasOffensive = true;
            chain.LatestElements.Clear();
            chain.LatestElements.AddRange(ampedElements);
            chain.PendingBroadcastSourceStatuses.Clear();
            chain.ChainActorIds.Add(actor.Id);

            string ampId = (hasRadiant, hasUmbral) switch
            {
                (true, true) => "amp_prism",
                (true, false) => "amp_radiant",
                _ => "amp_umbral"
            };
            string ampName = (hasRadiant, hasUmbral) switch
            {
                (true, true) => "Prism Resonance Amp",
                (true, false) => "Radiant Resonance Amp",
                _ => "Umbral Resonance Amp"
            };

            return new ComboStepResolution
            {
                ResolutionType = ComboResolutionType.ResonanceAmp,
                ComboStepIndex = stepIndex,
                ReplacesClosingSkill = false,
                ReplacementSkill = null,
                ComboId = ampId,
                ComboDisplayName = ampName,
                AmpPowerMult = 1.25,
                EffectiveElements = ampedElements,
                BonusSelfCleanseCount = hasRadiant ? 1 : 0,
                BonusDisruptBuildup = hasUmbral ? 35 : 0
            };
        }

        // === TIER 5: Buff Broadcast (with buff_ward_100 -> buff_barrier_50 1t cap) ===
        if (skill is not null &&
            skill.IsBuffBroadcaster &&
            chain.PendingBroadcastSourceStatuses.Count > 0)
        {
            List<BroadcastBuffOutput> outputs = ResolveBroadcastOutputs(chain.PendingBroadcastSourceStatuses, db);
            if (outputs.Count > 0)
            {
                int stepIndex = chain.StepCount;
                chain.StepCount++;
                chain.LastWasOffensive = false;
                chain.PendingBroadcastSourceStatuses.Clear();
                chain.ChainActorIds.Add(actor.Id);

                return new ComboStepResolution
                {
                    ResolutionType = ComboResolutionType.BuffBroadcast,
                    ComboStepIndex = stepIndex,
                    ReplacesClosingSkill = false,
                    ReplacementSkill = null,
                    ComboId = "combo_buff_broadcast",
                    ComboDisplayName = "Buff Broadcast",
                    EffectiveElements = effectiveElements,
                    BroadcastBuffs = outputs
                };
            }
        }

        // === TIER 6: Multi-Hit Physical Chain ===
        if (isOffensive && chain.LastWasOffensive)
        {
            int stepIndex = chain.StepCount;
            chain.StepCount++;
            chain.LastWasOffensive = true;
            chain.LatestElements.Clear();
            chain.LatestElements.AddRange(effectiveElements);
            chain.PendingBroadcastSourceStatuses.Clear();
            chain.ChainActorIds.Add(actor.Id);

            return new ComboStepResolution
            {
                ResolutionType = ComboResolutionType.PhysicalChain,
                ComboStepIndex = stepIndex,
                ReplacesClosingSkill = false,
                ReplacementSkill = null,
                ComboId = "combo_physical_chain",
                ComboDisplayName = "Multi-Hit Physical Chain",
                EffectiveElements = effectiveElements
            };
        }

        // No link rule matched -> reset chain and seed a fresh Step 1 with this action.
        chain.Reset();
        SeedChainStep1(chain, actor, skill, isOffensive, effectiveElements);
        return new ComboStepResolution
        {
            ResolutionType = ComboResolutionType.None,
            ComboStepIndex = 0,
            EffectiveElements = effectiveElements
        };
    }

    /// <summary>
    /// Maps a Tier-4 Catastrophe wheel element (<c>E3</c>) to its canonical catastrophe skill ID (§4.2).
    /// </summary>
    public static string? GetCatastropheSkillIdForClosingElement(ElementType closingElement, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(db);

        // Data-driven lookup via combo_recipes -> affinity element match
        foreach (ComboRecipeDefinition recipe in db.ComboRecipes.Values)
        {
            if (db.Affinities.TryGetValue(recipe.CatastropheAffinity, out AffinityDefinition? aff) &&
                aff.Element == closingElement)
            {
                return recipe.CatastropheSkillId;
            }
        }

        return closingElement switch
        {
            ElementType.Water => "catastrophe_skybreak",
            ElementType.Earth => "catastrophe_tectonic",
            ElementType.Fire => "catastrophe_volcanic",
            ElementType.Wind => "catastrophe_supernova",
            _ => null
        };
    }

    private static void SeedChainStep1(
        ComboChainContext chain,
        CombatantState actor,
        SkillDefinition? skill,
        bool isOffensive,
        IReadOnlyList<ElementType> effectiveElements)
    {
        chain.StepCount = 1;
        chain.LastWasOffensive = isOffensive;
        chain.HasClockwiseFusion = false;
        chain.CurrentFusionStep2Element = null;
        chain.ActiveRecipe = null;
        chain.LatestElements.Clear();

        bool primesEnemyElements = isOffensive ||
                                   (skill is not null && skill.TargetScope is TargetScope.SingleEnemy or TargetScope.AllEnemies);
        if (primesEnemyElements)
        {
            chain.LatestElements.AddRange(effectiveElements);
        }

        chain.PendingBroadcastSourceStatuses.Clear();
        chain.ChainActorIds.Clear();
        chain.ChainActorIds.Add(actor.Id);

        if (skill is not null && IsSkillBroadcastable(skill))
        {
            for (int i = 0; i < skill.StatusEffects.Count; i++)
            {
                if (skill.StatusEffects[i].ParsedStatusId is { } sid &&
                    CanonicalStatusIds.IsBroadcastable(sid))
                {
                    chain.PendingBroadcastSourceStatuses.Add(sid);
                }
            }
        }
    }

    private static bool TryResolveCatastrophe(
        ComboChainContext chain,
        CombatantState actor,
        SkillDefinition? skill,
        DragonTransformState? dragon,
        BalanceDatabase db,
        out SkillDefinition? catastropheSkill,
        out ElementType matchedClosingElement)
    {
        catastropheSkill = null;
        matchedClosingElement = ElementType.NonElemental;

        if (!actor.IsDragon || dragon is not { IsActive: true } || skill is null)
        {
            return false;
        }

        if (skill.Category is not (SkillCategory.Dragon or SkillCategory.Hybrid) ||
            skill.IsOverburnShockwave ||
            skill.DamageType is DamageCategory.Heal or DamageCategory.Support)
        {
            return false;
        }

        // Collect candidate closing wheel elements for the Dragon action.
        var candidateElements = new List<ElementType>(2);
        if (IsWheelElement(dragon.ResolvedElement))
        {
            candidateElements.Add(dragon.ResolvedElement);
        }

        if (skill.Category == SkillCategory.Hybrid)
        {
            for (int i = 0; i < skill.Elements.Count; i++)
            {
                ElementType el = skill.Elements[i];
                if (IsWheelElement(el) && !candidateElements.Contains(el))
                {
                    candidateElements.Add(el);
                }
            }
        }

        if (candidateElements.Count == 0)
        {
            return false;
        }

        // Path A: Standard 3-Step Rule — requires an active clockwise E1 -> E2 fusion closed by Dragon(E3).
        if (chain.HasClockwiseFusion && chain.CurrentFusionStep2Element is { } e2)
        {
            ElementType? requiredE3 = GetNextClockwiseElement(e2);
            if (requiredE3 is { } e3 && candidateElements.Contains(e3))
            {
                string? catId = GetCatastropheSkillIdForClosingElement(e3, db);
                if (!string.IsNullOrWhiteSpace(catId) && db.Skills.TryGetValue(catId, out SkillDefinition? found))
                {
                    catastropheSkill = found;
                    matchedClosingElement = e3;
                    return true;
                }
            }
        }

        // Path B: catalyst_ascend 2-Step Escalation Rule — Ally(E2) -> Ascended Dragon(E3).
        bool enablesTwoStep = !string.IsNullOrWhiteSpace(dragon.CatalystId) &&
                              db.Catalysts.TryGetValue(dragon.CatalystId, out CatalystDefinition? catDef) &&
                              catDef.EnablesTwoStepCatastrophe;

        if (enablesTwoStep && chain.StepCount >= 1)
        {
            for (int i = 0; i < chain.LatestElements.Count; i++)
            {
                ElementType? requiredE3 = GetNextClockwiseElement(chain.LatestElements[i]);
                if (requiredE3 is { } e3 && candidateElements.Contains(e3))
                {
                    string? catId = GetCatastropheSkillIdForClosingElement(e3, db);
                    if (!string.IsNullOrWhiteSpace(catId) && db.Skills.TryGetValue(catId, out SkillDefinition? found))
                    {
                        catastropheSkill = found;
                        matchedClosingElement = e3;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool TryResolveSignatureFinisher(
        ComboChainContext chain,
        SkillDefinition? closingSkill,
        BalanceDatabase db,
        out SkillDefinition? finisherSkill,
        out ElementType? closingWheelElement)
    {
        finisherSkill = null;
        closingWheelElement = null;

        if (closingSkill is null || chain.StepCount < 1 || chain.LatestElements.Count == 0)
        {
            return false;
        }

        foreach (FinisherRecipeDefinition recipe in db.FinisherRecipes.Values)
        {
            if (!string.Equals(recipe.ClosingSkillId, closingSkill.Id, StringComparison.Ordinal))
            {
                continue;
            }

            if (!chain.LatestElements.Contains(recipe.Step1Element))
            {
                continue;
            }

            if (db.Skills.TryGetValue(recipe.FinisherSkillId, out SkillDefinition? found))
            {
                finisherSkill = found;
                closingWheelElement = GetNextClockwiseElement(recipe.Step1Element);
                return true;
            }
        }

        return false;
    }

    private static bool TryResolveDirectionalFusion(
        ComboChainContext chain,
        SkillDefinition? closingSkill,
        IReadOnlyList<ElementType> closingElements,
        BalanceDatabase db,
        out SkillDefinition? fusionSkill,
        out ComboRecipeDefinition? matchedRecipe)
    {
        fusionSkill = null;
        matchedRecipe = null;

        if (chain.StepCount < 1 || chain.LatestElements.Count == 0 || closingElements.Count == 0)
        {
            return false;
        }

        foreach (ComboRecipeDefinition recipe in db.ComboRecipes.Values)
        {
            if (!chain.LatestElements.Contains(recipe.Step1Element))
            {
                continue;
            }

            if (!closingElements.Contains(recipe.Step2Element))
            {
                continue;
            }

            bool isTier3 = (closingSkill is not null && closingSkill.ComboTier >= 2) || chain.StepCount >= 2;
            string skillId = isTier3 ? recipe.Tier3SkillId : recipe.Tier2SkillId;
            if (db.Skills.TryGetValue(skillId, out SkillDefinition? found))
            {
                fusionSkill = found;
                matchedRecipe = recipe;
                return true;
            }
        }

        return false;
    }

    private static bool TryResolveResonanceAmp(
        ComboChainContext chain,
        IReadOnlyList<ElementType> closingElements,
        out bool hasRadiant,
        out bool hasUmbral,
        out List<ElementType> ampedElements)
    {
        hasRadiant = false;
        hasUmbral = false;
        ampedElements = [];

        if (chain.StepCount < 1)
        {
            return false;
        }

        bool prevHasElement = false;
        for (int i = 0; i < chain.LatestElements.Count; i++)
        {
            if (IsAnyElementalTag(chain.LatestElements[i]))
            {
                prevHasElement = true;
                break;
            }
        }

        if (!prevHasElement)
        {
            return false;
        }

        for (int i = 0; i < closingElements.Count; i++)
        {
            if (closingElements[i] == ElementType.Radiant)
            {
                hasRadiant = true;
            }
            else if (closingElements[i] == ElementType.Umbral)
            {
                hasUmbral = true;
            }
        }

        if (!hasRadiant && !hasUmbral)
        {
            return false;
        }

        for (int i = 0; i < chain.LatestElements.Count; i++)
        {
            ElementType el = chain.LatestElements[i];
            if (IsAnyElementalTag(el) && !ampedElements.Contains(el))
            {
                ampedElements.Add(el);
            }
        }

        for (int i = 0; i < closingElements.Count; i++)
        {
            ElementType el = closingElements[i];
            if (!ampedElements.Contains(el))
            {
                ampedElements.Add(el);
            }
        }

        return true;
    }

    private static List<BroadcastBuffOutput> ResolveBroadcastOutputs(
        IReadOnlyList<StatusId> pendingSources,
        BalanceDatabase db)
    {
        var results = new List<BroadcastBuffOutput>(pendingSources.Count);
        IReadOnlyList<BuffBroadcastRuleDefinition> rules = db.SkillsFile.BuffBroadcastRules;

        for (int i = 0; i < pendingSources.Count; i++)
        {
            StatusId source = pendingSources[i];
            string sourceId = CanonicalStatusIds.ToId(source);

            BuffBroadcastRuleDefinition? matched = null;
            for (int r = 0; r < rules.Count; r++)
            {
                if (string.Equals(rules[r].SourceStatusId, sourceId, StringComparison.Ordinal))
                {
                    matched = rules[r];
                    break;
                }
            }

            if (matched is not null && CanonicalStatusIds.TryParse(matched.BroadcastStatusId, out StatusId mappedStatus))
            {
                results.Add(new BroadcastBuffOutput(source, mappedStatus, matched.Duration, matched.TargetScope));
            }
            else if (source == StatusId.BuffWard100)
            {
                // Locked Charter Cap: buff_ward_100 broadcasts strictly as buff_barrier_50 (1t) across Front Row!
                results.Add(new BroadcastBuffOutput(source, StatusId.BuffBarrier50, 1, TargetScope.FrontAllies));
            }
            else if (CanonicalStatusIds.IsBroadcastable(source))
            {
                results.Add(new BroadcastBuffOutput(source, source, 3, TargetScope.FrontAllies));
            }
        }

        return results;
    }

    private static bool IsSkillBroadcastable(SkillDefinition skill)
    {
        if (skill.Broadcastable)
        {
            return true;
        }

        if (skill.TargetScope is not (TargetScope.SingleAlly or TargetScope.Self))
        {
            return false;
        }

        for (int i = 0; i < skill.StatusEffects.Count; i++)
        {
            if (skill.StatusEffects[i].ParsedStatusId is { } sid && CanonicalStatusIds.IsBroadcastable(sid))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsOrderChainEligible(CombatOrder order) => order.ActionType is
        CombatActionType.Attack or
        CombatActionType.Skill or
        CombatActionType.KithArt;

    private static bool IsOrderOffensive(CombatOrder order, SkillDefinition? skill)
    {
        if (order.ActionType == CombatActionType.Attack)
        {
            return true;
        }

        if (skill is null)
        {
            return false;
        }

        return skill.DamageType is DamageCategory.Physical or DamageCategory.Magic or DamageCategory.Breath;
    }

    private static SkillDefinition? ResolveOrderSkill(CombatOrder order, BalanceDatabase db)
    {
        if (string.IsNullOrWhiteSpace(order.SkillId))
        {
            return null;
        }

        return db.Skills.TryGetValue(order.SkillId, out SkillDefinition? skill) ? skill : null;
    }

    private static int GetOrderPriorityOffset(CombatOrder order, BalanceDatabase db)
    {
        return order.ActionType switch
        {
            CombatActionType.Guard => GuardPriorityOffset,
            CombatActionType.Revert => RevertPriorityOffset,
            CombatActionType.Skill or CombatActionType.KithArt when
                !string.IsNullOrWhiteSpace(order.SkillId) &&
                db.Skills.TryGetValue(order.SkillId, out SkillDefinition? skill) => skill.PriorityOffset,
            _ => 0
        };
    }

    private static int ComputePreviewHeroOwnAgl(
        CombatantState hero,
        CombatState state,
        double mealAllStatsMult,
        bool ventAddsHaste)
    {
        double dragonAglMult = (hero.IsDragon && state.Dragon.IsActive)
            ? state.Dragon.ResolvedMultipliers.Agl
            : 1.0;

        StatusStatMultipliers statusMults = StatusEngine.GetStatMultipliers(hero);
        double buffAglMult = statusMults.BuffAglMult;
        if (ventAddsHaste && !hero.HasStatus(StatusId.BuffHaste))
        {
            buffAglMult *= 1.25;
        }

        double formAglMult = FormationRules.GetSlotModifiers(state.ActiveFormation, hero).AglMult;
        return ExTurnCalculator.ComputeEffectiveAgl(
            baseAgl: hero.Agl,
            equipAglBonus: 0,
            totalEquipmentWeight: hero.EquipmentWeight,
            dragonAglMult: dragonAglMult,
            mealAllStatsMult: mealAllStatsMult,
            formationAglMult: formAglMult,
            buffAglMult: buffAglMult,
            statusAglMult: statusMults.StatusAglMult);
    }

    public static int CompareInitiativeEntries(InitiativeRibbonEntry a, InitiativeRibbonEntry b)
    {
        int scoreCmp = b.InitiativeScore.CompareTo(a.InitiativeScore);
        if (scoreCmp != 0)
        {
            return scoreCmp;
        }

        int playerCmp = b.IsPlayer.CompareTo(a.IsPlayer);
        if (playerCmp != 0)
        {
            return playerCmp;
        }

        return a.SlotOrEnemyIndex.CompareTo(b.SlotOrEnemyIndex);
    }
}
