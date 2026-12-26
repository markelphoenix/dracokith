using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Dracokith.Core.Rng;

namespace Dracokith.Core.Dragon;

/// <summary>
/// Full non-mutating preview of a 1-, 2-, or 3-slot Aspect Loom splice, including AP costs,
/// resolved form identity, multipliers, stats, palette/aura hexes, resistances, Dragon skills,
/// and validation errors (§5.1–§5.2).
/// </summary>
public sealed record AspectSplicePreview
{
    public bool IsValid { get; init; }
    public IReadOnlyList<string> ValidationErrors { get; init; } = [];
    public string ChassisId { get; init; } = string.Empty;
    public string? AffinityId { get; init; }
    public string? CatalystId { get; init; }
    public string? BondPartnerHeroId { get; init; }
    public string? HybridId { get; init; }
    public string BaseFormId { get; init; } = string.Empty;
    public string FormId { get; init; } = string.Empty;
    public string RecipeKey { get; init; } = string.Empty;
    public string FormName { get; init; } = string.Empty;
    public int SlotCount { get; init; } = 1;
    public int EntryApCost { get; init; }
    public int TurnUpkeepAp { get; init; }
    public int EstimatedEntryStrainGain { get; init; }
    public int EstimatedTurnStrainGain { get; init; }
    public DragonStatMultipliers ResolvedMultipliers { get; init; } = DragonStatMultipliers.Identity;
    public int HumanEffectiveMaxHp { get; init; }
    public int DragonMaxHp { get; init; }
    public int DragonEntryCurrentHp { get; init; }
    public StatBlock EffectiveStats { get; init; } = StatBlock.Zero;
    public int EffectiveAgl { get; init; }
    public double EffectiveCounterRate { get; init; }
    public ElementType ResolvedElement { get; init; } = ElementType.Physical;
    public ElementType? ResolvedResistElement { get; init; }
    public ElementType? ResolvedWeakElement { get; init; }
    public IReadOnlyDictionary<ElementType, ElementAffinity> Resistances { get; init; } =
        new Dictionary<ElementType, ElementAffinity>();
    public HeroPalette Palette { get; init; } = new();
    public string AuraHex { get; init; } = string.Empty;
    public IReadOnlyList<string> AvailableSkillIds { get; init; } = [];
    public bool EnablesTwoStepCatastrophe { get; init; }
    public bool AutoPassesFeralCheck { get; init; }
    public double BreathCoeffBonus { get; init; }
    public double CatalystBonusCrit { get; init; }
    public bool IsNewRecipeDiscovery { get; init; }
}

/// <summary>
/// Result of executing a 3-Slot Aspect Loom transformation (§5.1).
/// </summary>
public sealed record TransformResult
{
    public bool Success { get; init; }
    public AspectSplicePreview Preview { get; init; } = new();
    public int EntryApPaid { get; init; }
    public int DragonMaxHp { get; init; }
    public int DragonCurrentHp { get; init; }
    public bool NewlyDiscoveredRecipe { get; init; }
    public StrainChangeResult? EntryStrainResult { get; init; }
    public OverburnResult? OverburnResult { get; init; }
    public IReadOnlyList<string> ValidationErrors { get; init; } = [];
}

/// <summary>
/// Result of reverting Kael from Dragon Form back to Human Form (§5.1).
/// </summary>
public sealed record RevertResult
{
    public bool WasTransformed { get; init; }
    public bool AppliedDefensiveStance { get; init; }
    public int HumanEffectiveMaxHp { get; init; }
    public int RevertedHumanHp { get; init; }
    public string? UnmergedPartnerHeroId { get; init; }
    public int UnmergedPartnerRestoredHp { get; init; }
}

/// <summary>
/// Result of handling Dragon Kael reaching 0 HP in battle (§5.1 Edge Case 3).
/// </summary>
public sealed record DragonKoResult
{
    public bool WasTransformed { get; init; }
    public bool TriggeredOverburn { get; init; }
    public OverburnResult? OverburnResult { get; init; }
    public RevertResult? RevertResult { get; init; }
    public int PreservedStrain { get; init; }
}

/// <summary>
/// Pure deterministic 3-Slot Dragon Aspect Loom splice previewer, transformer, reverter,
/// and KO handler covering all 3×4×3 splices and all 5 Ally-Resonance Hybrids (§5.1–§5.2).
/// </summary>
public static class AspectLoomEngine
{
    public const string BondChassisId = "chassis_bond";
    public const string BaseDragonBreathSkillId = "skill_drg_breath";
    public const double MinDragonStatMultiplier = 0.70;

    /// <summary>
    /// Flips elemental Affinity polarity for <c>catalyst_invert</c>:
    /// <c>Fire &lt;-&gt; Water</c>, <c>Wind &lt;-&gt; Earth</c>; other elements unchanged (§5.2).
    /// </summary>
    public static ElementType InvertElement(ElementType element) => element switch
    {
        ElementType.Fire => ElementType.Water,
        ElementType.Water => ElementType.Fire,
        ElementType.Wind => ElementType.Earth,
        ElementType.Earth => ElementType.Wind,
        _ => element
    };

    /// <summary>
    /// Computes bounded entry AP cost from slot count (1: 12%, 2: 18%, 3: 25%, rounded up) (§5.1).
    /// </summary>
    public static int ComputeEntryApCost(BalanceDatabase db, int maxAp, int slotCount)
    {
        ArgumentNullException.ThrowIfNull(db);
        AspectApCostRule rule = db.GetApCostRule(slotCount);
        return (int)Math.Ceiling(Math.Max(0, maxAp) * rule.EntryPct);
    }

    /// <summary>
    /// Computes bounded turn upkeep AP cost from slot count (1: 5%, 2: 8%, 3: 10%, rounded up) (§5.1).
    /// </summary>
    public static int ComputeTurnUpkeepAp(BalanceDatabase db, int maxAp, int slotCount)
    {
        ArgumentNullException.ThrowIfNull(db);
        AspectApCostRule rule = db.GetApCostRule(slotCount);
        return (int)Math.Ceiling(Math.Max(0, maxAp) * rule.UpkeepPct);
    }

    /// <summary>
    /// Computes Kael's turn upkeep AP in the active battle for the given slot count.
    /// </summary>
    public static int ComputeTurnUpkeepAp(
        BalanceDatabase db,
        GameState game,
        CombatState combat,
        int slotCount)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);

        int maxAp = ResolveKaelMaxAp(db, game, combat, out _, out _);
        return ComputeTurnUpkeepAp(db, maxAp, slotCount);
    }

    /// <summary>
    /// Builds the canonical Living Aspect Codex recipe key (e.g., <c>"chassis_whelp|affinity_ember|catalyst_anchor"</c>).
    /// </summary>
    public static string BuildRecipeKey(string baseFormId, string? affinityId, string? catalystId)
    {
        var parts = new List<string>(3) { baseFormId };
        if (!string.IsNullOrWhiteSpace(affinityId))
        {
            parts.Add(affinityId);
        }

        if (!string.IsNullOrWhiteSpace(catalystId))
        {
            parts.Add(catalystId);
        }

        return string.Join("|", parts);
    }

    /// <summary>
    /// Deterministic 4-step multiplier pipeline (§5.1–§5.2):
    /// <c>Chassis/Hybrid (+0.05 if partner BondRank &gt;= 2) -&gt; +Affinity -&gt; ApplyCatalyst -&gt; Clamp(&gt;=0.70)</c>.
    /// </summary>
    public static DragonStatMultipliers ResolveMultipliers(
        BalanceDatabase db,
        GameState game,
        ChassisDefinition chassis,
        AllyHybridDefinition? hybrid,
        AffinityDefinition? affinity,
        CatalystDefinition? catalyst)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(chassis);

        DragonStatMultipliers mults;
        if (chassis.IsBondHybrid && hybrid is not null)
        {
            mults = hybrid.StatMults;
            if (game.Bonds.GetBondRank(hybrid.PartnerHeroId) >= 2)
            {
                mults = mults.AddUniform(hybrid.BondRank2Bonus);
            }
        }
        else
        {
            mults = chassis.StatMults ?? DragonStatMultipliers.Identity;
        }

        if (affinity is not null)
        {
            mults = mults.Add(affinity.StatBonus);
        }

        if (catalyst is not null)
        {
            if (catalyst.InvertsElementAndStats)
            {
                mults = mults with
                {
                    Pwr = mults.Def,
                    Def = mults.Pwr,
                    Int = mults.Mdef,
                    Mdef = mults.Int
                };
            }

            mults = mults.Add(catalyst.StatBonus);
        }

        return mults.ClampMin(MinDragonStatMultiplier);
    }

    /// <summary>
    /// Resolves the active Catalyst definition for Kael's current transformation, or null when human/unslotted.
    /// </summary>
    public static CatalystDefinition? GetActiveCatalyst(BalanceDatabase db, CombatState combat)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(combat);

        if (!combat.Dragon.IsActive || string.IsNullOrWhiteSpace(combat.Dragon.CatalystId))
        {
            return null;
        }

        return db.Catalysts.TryGetValue(combat.Dragon.CatalystId, out CatalystDefinition? cat) ? cat : null;
    }

    /// <summary>
    /// Resolves the active Ally-Resonance Hybrid definition when <c>chassis_bond</c> is active, else null.
    /// </summary>
    public static AllyHybridDefinition? GetActiveHybrid(BalanceDatabase db, CombatState combat)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(combat);

        if (!combat.Dragon.IsActive || string.IsNullOrWhiteSpace(combat.Dragon.BondPartnerId))
        {
            return null;
        }

        return db.AllyHybridsByPartnerHeroId.TryGetValue(combat.Dragon.BondPartnerId, out AllyHybridDefinition? hybrid)
            ? hybrid
            : null;
    }

    /// <summary>
    /// Returns true if Kael's active Dragon form enables 2-step Tier-4 Dragon Catastrophe escalation (<c>catalyst_ascend</c>).
    /// </summary>
    public static bool CanTriggerTwoStepCatastrophe(BalanceDatabase db, CombatState combat)
    {
        return GetActiveCatalyst(db, combat)?.EnablesTwoStepCatastrophe == true;
    }

    /// <summary>
    /// Resolves the effective element list of a Dragon or Hybrid skill under Kael's active splice (§5.2):
    /// Hybrid signature arts keep their signature elements; <c>skill_drg_breath</c> and Affinity breaths use
    /// <see cref="DragonTransformState.ResolvedElement"/> (capturing partner inheritance and <c>catalyst_invert</c>).
    /// </summary>
    public static IReadOnlyList<ElementType> ResolveDragonSkillElements(CombatState combat, SkillDefinition skill)
    {
        ArgumentNullException.ThrowIfNull(combat);
        ArgumentNullException.ThrowIfNull(skill);

        if (skill.IsOverburnShockwave)
        {
            return [ElementType.NonElemental];
        }

        if (skill.Category == SkillCategory.Hybrid)
        {
            return skill.Elements;
        }

        if (!combat.Dragon.IsActive)
        {
            return skill.Elements;
        }

        if (string.Equals(skill.Id, BaseDragonBreathSkillId, StringComparison.Ordinal))
        {
            return [combat.Dragon.ResolvedElement];
        }

        if (skill.Category == SkillCategory.Dragon
            && skill.DamageType == DamageCategory.Breath
            && !string.IsNullOrWhiteSpace(combat.Dragon.AffinityId))
        {
            return [combat.Dragon.ResolvedElement];
        }

        return skill.Elements;
    }

    /// <summary>
    /// Evaluates a 1-, 2-, or 3-slot Aspect Loom splice without mutating state, returning exact AP costs,
    /// form identity, multipliers, stats, palette/aura hexes, resistances, Dragon skills, and validity errors (§5.1–§5.2).
    /// </summary>
    public static AspectSplicePreview PreviewSplice(
        BalanceDatabase db,
        GameState game,
        CombatState combat,
        string chassisId,
        string? affinityId = null,
        string? catalystId = null,
        string? bondPartnerHeroId = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);

        var errors = new List<string>();
        if (!game.Progression.HasFeature(CanonicalFeatureFlags.DragonLoom))
        {
            errors.Add("Dragon Aspect Loom is not yet unlocked (requires feature_dragon_loom).");
        }

        int kaelMaxAp = ResolveKaelMaxAp(db, game, combat, out HeroRuntimeState? kaelHero, out CombatantState? kaelCombatant);

        if (kaelHero is null || kaelCombatant is null)
        {
            errors.Add("Kael is not present in the active party or combat state.");
        }
        else
        {
            if (!kaelCombatant.IsAlive)
            {
                errors.Add("Kael is KO'd and cannot transform.");
            }

            if (!kaelCombatant.IsFrontRow)
            {
                errors.Add("Kael must be in the Front Row to transform.");
            }

            if (combat.Dragon.IsActive || kaelCombatant.IsDragon)
            {
                errors.Add("Kael is already in Dragon Form.");
            }

            if (combat.Dragon.IsDrained || kaelHero.HasDrained || kaelCombatant.HasStatus(StatusId.StatusDrained))
            {
                errors.Add("Kael is Drained and cannot transform again until resting.");
            }
        }

        ChassisDefinition? chassis = null;
        if (string.IsNullOrWhiteSpace(chassisId) || !db.Chassis.TryGetValue(chassisId, out chassis))
        {
            errors.Add($"Unknown Dragon Chassis '{chassisId}'.");
        }
        else if (!game.Party.UnlockedAspectIds.Contains(chassis.Id))
        {
            errors.Add($"Chassis '{chassis.Name}' is not unlocked.");
        }

        AffinityDefinition? affinity = null;
        string? normalizedAffinityId = string.IsNullOrWhiteSpace(affinityId) ? null : affinityId;
        if (normalizedAffinityId is not null)
        {
            if (!db.Affinities.TryGetValue(normalizedAffinityId, out affinity))
            {
                errors.Add($"Unknown Dragon Affinity '{normalizedAffinityId}'.");
            }
            else if (!game.Party.UnlockedAspectIds.Contains(affinity.Id))
            {
                errors.Add($"Affinity '{affinity.Name}' is not unlocked.");
            }
        }

        CatalystDefinition? catalyst = null;
        string? normalizedCatalystId = string.IsNullOrWhiteSpace(catalystId) ? null : catalystId;
        if (normalizedCatalystId is not null)
        {
            if (!db.Catalysts.TryGetValue(normalizedCatalystId, out catalyst))
            {
                errors.Add($"Unknown Dragon Catalyst '{normalizedCatalystId}'.");
            }
            else if (!game.Party.UnlockedAspectIds.Contains(catalyst.Id))
            {
                errors.Add($"Catalyst '{catalyst.Name}' is not unlocked.");
            }
        }

        AllyHybridDefinition? hybrid = null;
        string? effectivePartnerId = null;
        bool bondPartnerIsSlotZero = false;
        if (chassis is not null && chassis.IsBondHybrid)
        {
            effectivePartnerId = string.IsNullOrWhiteSpace(bondPartnerHeroId) ? null : bondPartnerHeroId;
            if (effectivePartnerId is null)
            {
                errors.Add("Bond Chassis requires a living Front-Row partner.");
            }
            else if (string.Equals(effectivePartnerId, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal))
            {
                errors.Add("Kael cannot Bond-merge with himself.");
            }
            else if (!db.AllyHybridsByPartnerHeroId.TryGetValue(effectivePartnerId, out hybrid))
            {
                errors.Add($"No Ally-Resonance Hybrid exists for partner '{effectivePartnerId}'.");
            }
            else
            {
                CombatantState? partnerCombatant = HeroStatCalculator.FindHeroCombatant(combat, effectivePartnerId);
                if (partnerCombatant is null)
                {
                    errors.Add($"Bond partner '{effectivePartnerId}' is not in combat.");
                }
                else
                {
                    bondPartnerIsSlotZero = partnerCombatant.SlotIndex == 0;

                    if (!partnerCombatant.IsAlive)
                    {
                        errors.Add($"Bond partner '{partnerCombatant.DisplayName}' is KO'd and unavailable.");
                    }

                    if (!partnerCombatant.IsFrontRow)
                    {
                        errors.Add($"Bond partner '{partnerCombatant.DisplayName}' must be in the Front Row to merge.");
                    }

                    if (partnerCombatant.IsMerged)
                    {
                        errors.Add($"Bond partner '{partnerCombatant.DisplayName}' is already merged.");
                    }
                }
            }
        }

        int slotCount = 1 + (normalizedAffinityId is not null ? 1 : 0) + (normalizedCatalystId is not null ? 1 : 0);
        int entryApCost = ComputeEntryApCost(db, kaelMaxAp, slotCount);
        int turnUpkeepAp = ComputeTurnUpkeepAp(db, kaelMaxAp, slotCount);

        if (kaelCombatant is not null && kaelCombatant.CurrentAp < entryApCost)
        {
            errors.Add($"Insufficient AP to transform ({kaelCombatant.CurrentAp}/{entryApCost}).");
        }

        DragonStatMultipliers resolvedMultipliers = chassis is not null
            ? ResolveMultipliers(db, game, chassis, hybrid, affinity, catalyst)
            : DragonStatMultipliers.Identity;

        (ElementType resolvedElement, ElementType? resolvedResist, ElementType? resolvedWeak) =
            ResolveElementsAndResistances(db, chassis, hybrid, affinity, catalyst);

        Dictionary<ElementType, ElementAffinity> resistances = BuildDragonElementAffinities(
            db, game, combat, resolvedResist, resolvedWeak);

        List<string> skillIds = BuildAvailableSkillIds(chassis, hybrid, affinity);

        string baseFormId = hybrid?.Id ?? chassis?.Id ?? chassisId;
        string recipeKey = BuildRecipeKey(baseFormId, normalizedAffinityId, normalizedCatalystId);
        string formName = BuildFormName(db, chassis, hybrid, affinity, catalyst, resolvedElement);

        (HeroPalette palette, string auraHex) = ResolveVisualPalette(
            db, chassis, hybrid, affinity, catalyst, resolvedElement);

        int humanMaxHp = 1;
        int dragonMaxHp = 1;
        int dragonEntryHp = 1;
        StatBlock effectiveStats = StatBlock.Zero;
        int effectiveAgl = 1;
        double effectiveCounterRate = 0.0;

        if (kaelHero is not null)
        {
            HeroCombatStatSnapshot snapshot = HeroStatCalculator.ComputeCombatSnapshot(
                db,
                game,
                kaelHero,
                combat,
                kaelCombatant,
                dragonMultOverride: resolvedMultipliers,
                includeFormation: true,
                includeRelayInheritance: !bondPartnerIsSlotZero);

            humanMaxHp = snapshot.HumanEffectiveMaxHp;
            dragonMaxHp = snapshot.EffectiveMaxHp;
            int kaelCurrHp = kaelCombatant?.CurrentHp ?? kaelHero.CurrentHp;
            dragonEntryHp = HeroStatCalculator.ComputeDragonEntryCurrentHp(kaelCurrHp, resolvedMultipliers.Hp, dragonMaxHp);
            effectiveStats = snapshot.EffectiveStats;
            effectiveAgl = snapshot.EffectiveAgl;

            double hybridCounterMult = hybrid?.CounterRateMult ?? 1.0;
            FormationStatMultipliers formMults = kaelCombatant is not null
                ? HeroStatCalculator.GetFormationMultipliers(combat.ActiveFormation, kaelCombatant.SlotIndex, kaelCombatant.IsFrontRow)
                : FormationStatMultipliers.Identity;
            double bastionBonus = kaelCombatant?.HasStatus(StatusId.BuffBastionCounter) == true ? 1.0 : 0.0;
            effectiveCounterRate = Math.Clamp(snapshot.BaseCounterRate * formMults.Counter * hybridCounterMult + bastionBonus, 0.0, 1.0);
        }

        int estEntryStrain = StrainEngine.ComputeScaledStrainGain(
            db, game, combat, db.StrainRules.EntryGain, StrainGainSource.TransformEntry, catalyst, assumeDragonForm: true);
        int estTurnStrain = StrainEngine.ComputeScaledStrainGain(
            db, game, combat, db.StrainRules.TurnGain + (catalyst?.TurnStrainDelta ?? 0), StrainGainSource.DragonTurnStart, catalyst, assumeDragonForm: true);

        return new AspectSplicePreview
        {
            IsValid = errors.Count == 0,
            ValidationErrors = errors,
            ChassisId = chassis?.Id ?? chassisId,
            AffinityId = normalizedAffinityId,
            CatalystId = normalizedCatalystId,
            BondPartnerHeroId = effectivePartnerId,
            HybridId = hybrid?.Id,
            BaseFormId = baseFormId,
            FormId = recipeKey,
            RecipeKey = recipeKey,
            FormName = formName,
            SlotCount = slotCount,
            EntryApCost = entryApCost,
            TurnUpkeepAp = turnUpkeepAp,
            EstimatedEntryStrainGain = estEntryStrain,
            EstimatedTurnStrainGain = estTurnStrain,
            ResolvedMultipliers = resolvedMultipliers,
            HumanEffectiveMaxHp = humanMaxHp,
            DragonMaxHp = dragonMaxHp,
            DragonEntryCurrentHp = dragonEntryHp,
            EffectiveStats = effectiveStats,
            EffectiveAgl = effectiveAgl,
            EffectiveCounterRate = effectiveCounterRate,
            ResolvedElement = resolvedElement,
            ResolvedResistElement = resolvedResist,
            ResolvedWeakElement = resolvedWeak,
            Resistances = resistances,
            Palette = palette,
            AuraHex = auraHex,
            AvailableSkillIds = skillIds,
            EnablesTwoStepCatastrophe = catalyst?.EnablesTwoStepCatastrophe == true,
            AutoPassesFeralCheck = catalyst?.AutoPassFeral == true,
            BreathCoeffBonus = catalyst?.BreathCoeffBonus ?? 0.0,
            CatalystBonusCrit = catalyst?.BonusCrit ?? 0.0,
            IsNewRecipeDiscovery = !game.Party.DiscoveredLoomRecipes.Contains(recipeKey)
        };
    }

    /// <summary>
    /// Transforms Kael into the spliced Dragon Form: pays Entry AP, applies Dragon MaxHP &amp; HP%-preservation,
    /// merges the Bond partner when using <c>chassis_bond</c>, records Living Aspect Codex discovery, adds Entry Strain,
    /// and triggers immediate Overburn if Battle Strain reaches 100 (§5.1–§5.2).
    /// </summary>
    public static TransformResult Transform(
        BalanceDatabase db,
        GameState game,
        CombatState combat,
        string chassisId,
        string? affinityId,
        string? catalystId,
        string? bondPartnerHeroId,
        IDeterministicRng rng)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);
        ArgumentNullException.ThrowIfNull(rng);

        AspectSplicePreview preview = PreviewSplice(
            db, game, combat, chassisId, affinityId, catalystId, bondPartnerHeroId);

        if (!preview.IsValid)
        {
            return new TransformResult
            {
                Success = false,
                Preview = preview,
                ValidationErrors = preview.ValidationErrors
            };
        }

        CombatantState kael = HeroStatCalculator.FindHeroCombatant(combat, HeroStatCalculator.KaelHeroId)!;
        kael.CurrentAp = Math.Max(0, kael.CurrentAp - preview.EntryApCost);

        combat.Dragon.IsActive = true;
        combat.Dragon.ChassisId = preview.ChassisId;
        combat.Dragon.AffinityId = preview.AffinityId;
        combat.Dragon.CatalystId = preview.CatalystId;
        combat.Dragon.SlotCount = preview.SlotCount;
        combat.Dragon.TurnsActive = 0;
        combat.Dragon.ResolvedElement = preview.ResolvedElement;
        combat.Dragon.ResolvedResistElement = preview.ResolvedResistElement;
        combat.Dragon.ResolvedWeakElement = preview.ResolvedWeakElement;
        combat.Dragon.ResolvedMultipliers = preview.ResolvedMultipliers;
        combat.Dragon.HumanSavedMaxHp = preview.HumanEffectiveMaxHp;
        combat.Dragon.DragonMaxHp = preview.DragonMaxHp;
        combat.Dragon.DragonCurrentHp = preview.DragonEntryCurrentHp;
        combat.Dragon.ActiveDragonSkillIds = [.. preview.AvailableSkillIds];

        if (!string.IsNullOrWhiteSpace(preview.BondPartnerHeroId))
        {
            CombatantState partner = HeroStatCalculator.FindHeroCombatant(combat, preview.BondPartnerHeroId)!;
            HeroRuntimeState? partnerHero = game.Party.GetHero(preview.BondPartnerHeroId);
            int partnerEffMaxHp = partnerHero is not null
                ? HeroStatCalculator.ComputeHumanEffectiveMaxHp(db, game, partnerHero, combat, partner)
                : Math.Max(1, partner.EffectiveMaxHp);

            combat.Dragon.BondPartnerId = preview.BondPartnerHeroId;
            combat.Dragon.BondPartnerSavedHpPct = Math.Clamp((double)partner.CurrentHp / Math.Max(1, partnerEffMaxHp), 0.0, 1.0);
            combat.Dragon.BondPartnerFrontSlot = partner.SlotIndex;
            partner.IsMerged = true;
        }
        else
        {
            combat.Dragon.BondPartnerId = null;
            combat.Dragon.BondPartnerSavedHpPct = 1.0;
            combat.Dragon.BondPartnerFrontSlot = -1;
        }

        kael.IsDragon = true;
        kael.HasRevertDefBonus = false;
        kael.EffectiveMaxHp = preview.DragonMaxHp;
        kael.CurrentHp = preview.DragonEntryCurrentHp;
        kael.ElementAffinities = new Dictionary<ElementType, ElementAffinity>(preview.Resistances);

        bool newlyDiscovered = game.Party.DiscoveredLoomRecipes.Add(preview.RecipeKey);

        int strainBefore = combat.ActiveStrain;
        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = combat.RoundNumber,
            Phase = combat.Phase,
            EventType = TelemetryEventType.Transform,
            ActorId = kael.Id,
            SkillId = preview.FormId,
            Value = preview.EntryApCost,
            StrainBefore = strainBefore,
            StrainAfter = strainBefore,
            Summary = $"Kael transformed into {preview.FormName} ({preview.SlotCount}-slot, {preview.EntryApCost} AP)."
        });

        combat.RoundLog.Add(new CombatLogEntry
        {
            RoundNumber = combat.RoundNumber,
            Phase = combat.Phase,
            ActorId = kael.Id,
            ActionName = $"Transform: {preview.FormName}",
            DamageOrHeal = 0,
            StrainDelta = 0,
            Message = $"Kael spliced {preview.FormName} ({preview.DragonEntryCurrentHp}/{preview.DragonMaxHp} HP, -{preview.EntryApCost} AP)."
        });

        StrainChangeResult entryStrain = StrainEngine.AddStrain(
            db,
            game,
            combat,
            db.StrainRules.EntryGain,
            StrainGainSource.TransformEntry,
            rng);

        return new TransformResult
        {
            Success = true,
            Preview = preview,
            EntryApPaid = preview.EntryApCost,
            DragonMaxHp = preview.DragonMaxHp,
            DragonCurrentHp = preview.DragonEntryCurrentHp,
            NewlyDiscoveredRecipe = newlyDiscovered,
            EntryStrainResult = entryStrain,
            OverburnResult = entryStrain.OverburnResult,
            ValidationErrors = []
        };
    }

    /// <summary>
    /// Reverts Kael from Dragon Form back to Human Form, preserving HP% (min 1 while alive),
    /// safely un-merging any <c>chassis_bond</c> partner at their saved HP% (min 1), and optionally
    /// granting the free voluntary Revert defensive stance (<c>+25% DEF/MDEF</c> for the current round) (§5.1).
    /// </summary>
    public static RevertResult Revert(
        BalanceDatabase db,
        GameState game,
        CombatState combat,
        bool applyDefensiveStance = true)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);

        CombatantState? kael = HeroStatCalculator.FindHeroCombatant(combat, HeroStatCalculator.KaelHeroId);
        HeroRuntimeState? kaelHero = game.Party.GetHero(HeroStatCalculator.KaelHeroId);

        if (!combat.Dragon.IsActive && kael?.IsDragon != true)
        {
            return new RevertResult { WasTransformed = false };
        }

        int dragonMaxHp = Math.Max(1, combat.Dragon.DragonMaxHp > 0 ? combat.Dragon.DragonMaxHp : (kael?.EffectiveMaxHp ?? 1));
        int dragonCurrHp = kael is not null
            ? Math.Clamp(kael.CurrentHp, 0, dragonMaxHp)
            : Math.Clamp(combat.Dragon.DragonCurrentHp, 0, dragonMaxHp);
        combat.Dragon.DragonCurrentHp = dragonCurrHp;

        int humanEffectiveMaxHp = kaelHero is not null
            ? HeroStatCalculator.ComputeHumanEffectiveMaxHp(db, game, kaelHero, combat, kael)
            : Math.Max(1, combat.Dragon.HumanSavedMaxHp > 0 ? combat.Dragon.HumanSavedMaxHp : (kael?.MaxHp ?? 1));

        int revertedHp = dragonCurrHp <= 0
            ? 0
            : Math.Clamp(
                (int)Math.Round(humanEffectiveMaxHp * ((double)dragonCurrHp / dragonMaxHp), MidpointRounding.AwayFromZero),
                1,
                humanEffectiveMaxHp);

        string? unmergedPartnerId = null;
        int unmergedPartnerHp = 0;

        if (!string.IsNullOrWhiteSpace(combat.Dragon.BondPartnerId))
        {
            unmergedPartnerId = combat.Dragon.BondPartnerId;
            CombatantState? partner = HeroStatCalculator.FindHeroCombatant(combat, unmergedPartnerId);
            HeroRuntimeState? partnerHero = game.Party.GetHero(unmergedPartnerId);

            if (partner is not null)
            {
                int partnerEffMaxHp = partnerHero is not null
                    ? HeroStatCalculator.ComputeHumanEffectiveMaxHp(db, game, partnerHero, combat, partner)
                    : Math.Max(1, partner.EffectiveMaxHp);

                unmergedPartnerHp = Math.Clamp(
                    (int)Math.Round(partnerEffMaxHp * combat.Dragon.BondPartnerSavedHpPct, MidpointRounding.AwayFromZero),
                    1,
                    partnerEffMaxHp);

                partner.EffectiveMaxHp = partnerEffMaxHp;
                partner.CurrentHp = unmergedPartnerHp;
                partner.IsMerged = false;
            }
        }

        // Reset active Dragon transform fields while preserving IsDrained for the battle.
        combat.Dragon.IsActive = false;
        combat.Dragon.ChassisId = null;
        combat.Dragon.AffinityId = null;
        combat.Dragon.CatalystId = null;
        combat.Dragon.BondPartnerId = null;
        combat.Dragon.BondPartnerSavedHpPct = 1.0;
        combat.Dragon.BondPartnerFrontSlot = -1;
        combat.Dragon.TurnsActive = 0;
        combat.Dragon.SlotCount = 0;
        combat.Dragon.ResolvedElement = ElementType.NonElemental;
        combat.Dragon.ResolvedResistElement = null;
        combat.Dragon.ResolvedWeakElement = null;
        combat.Dragon.ResolvedMultipliers = DragonStatMultipliers.Identity;
        combat.Dragon.DragonMaxHp = 0;
        combat.Dragon.DragonCurrentHp = 0;
        combat.Dragon.HumanSavedMaxHp = 0;
        combat.Dragon.ActiveDragonSkillIds.Clear();

        bool appliedStance = applyDefensiveStance && revertedHp > 0;
        if (kael is not null)
        {
            kael.IsDragon = false;
            kael.EffectiveMaxHp = humanEffectiveMaxHp;
            kael.CurrentHp = revertedHp;
            kael.HasRevertDefBonus = appliedStance;
            kael.ElementAffinities = HeroStatCalculator.BuildHumanElementAffinities(db, game, combat);
        }

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = combat.RoundNumber,
            Phase = combat.Phase,
            EventType = TelemetryEventType.Revert,
            ActorId = kael?.Id ?? HeroStatCalculator.KaelHeroId,
            Value = revertedHp,
            StrainBefore = combat.ActiveStrain,
            StrainAfter = combat.ActiveStrain,
            Summary = appliedStance
                ? $"Kael reverted to Human Form ({revertedHp}/{humanEffectiveMaxHp} HP, +25% DEF/MDEF stance)."
                : $"Kael reverted to Human Form ({revertedHp}/{humanEffectiveMaxHp} HP)."
        });

        combat.RoundLog.Add(new CombatLogEntry
        {
            RoundNumber = combat.RoundNumber,
            Phase = combat.Phase,
            ActorId = kael?.Id ?? HeroStatCalculator.KaelHeroId,
            ActionName = "Revert",
            DamageOrHeal = 0,
            StrainDelta = 0,
            Message = unmergedPartnerId is not null
                ? $"Kael reverted to Human Form ({revertedHp}/{humanEffectiveMaxHp} HP) and un-merged {unmergedPartnerId} ({unmergedPartnerHp} HP)."
                : $"Kael reverted to Human Form ({revertedHp}/{humanEffectiveMaxHp} HP)."
        });

        return new RevertResult
        {
            WasTransformed = true,
            AppliedDefensiveStance = appliedStance,
            HumanEffectiveMaxHp = humanEffectiveMaxHp,
            RevertedHumanHp = revertedHp,
            UnmergedPartnerHeroId = unmergedPartnerId,
            UnmergedPartnerRestoredHp = unmergedPartnerHp
        };
    }

    /// <summary>
    /// Handles Dragon Kael being reduced to 0 HP (§5.1 Edge Case 3):
    /// reverts Kael to human form at 0 HP and safely un-merges any Bond partner without triggering
    /// Overburn (unless <see cref="CombatState.ActiveStrain"/> is already 100).
    /// </summary>
    public static DragonKoResult HandleDragonKo(
        BalanceDatabase db,
        GameState game,
        CombatState combat,
        IDeterministicRng? rng = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);

        CombatantState? kael = HeroStatCalculator.FindHeroCombatant(combat, HeroStatCalculator.KaelHeroId);
        if (!combat.Dragon.IsActive && kael?.IsDragon != true)
        {
            return new DragonKoResult
            {
                WasTransformed = false,
                PreservedStrain = combat.ActiveStrain
            };
        }

        if (kael is not null)
        {
            kael.CurrentHp = 0;
        }

        combat.Dragon.DragonCurrentHp = 0;

        if (combat.ActiveStrain >= 100)
        {
            OverburnResult overburn = StrainEngine.TriggerOverburn(
                db,
                game,
                combat,
                rng ?? new NeutralDeterministicRng());

            if (kael is not null && !overburn.IsIronboundCollapse)
            {
                kael.CurrentHp = 0;
            }

            return new DragonKoResult
            {
                WasTransformed = true,
                TriggeredOverburn = true,
                OverburnResult = overburn,
                RevertResult = overburn.RevertResult,
                PreservedStrain = combat.ActiveStrain
            };
        }

        int preservedStrain = combat.ActiveStrain;
        RevertResult revert = Revert(db, game, combat, applyDefensiveStance: false);
        if (kael is not null)
        {
            kael.CurrentHp = 0;
            kael.HasRevertDefBonus = false;
        }

        return new DragonKoResult
        {
            WasTransformed = true,
            TriggeredOverburn = false,
            RevertResult = revert with { RevertedHumanHp = 0, AppliedDefensiveStance = false },
            PreservedStrain = preservedStrain
        };
    }

    private static int ResolveKaelMaxAp(
        BalanceDatabase db,
        GameState game,
        CombatState combat,
        out HeroRuntimeState? kaelHero,
        out CombatantState? kaelCombatant)
    {
        kaelHero = game.Party.GetHero(HeroStatCalculator.KaelHeroId);
        kaelCombatant = HeroStatCalculator.FindHeroCombatant(combat, HeroStatCalculator.KaelHeroId);

        if (kaelCombatant is not null && kaelCombatant.MaxAp > 0)
        {
            return kaelCombatant.MaxAp;
        }

        if (kaelHero is not null)
        {
            return HeroStatCalculator.ComputeEffectiveMaxAp(db, game, kaelHero, combat);
        }

        return 15;
    }

    private static (ElementType ResolvedElement, ElementType? Resist, ElementType? Weak) ResolveElementsAndResistances(
        BalanceDatabase db,
        ChassisDefinition? chassis,
        AllyHybridDefinition? hybrid,
        AffinityDefinition? affinity,
        CatalystDefinition? catalyst)
    {
        if (affinity is not null)
        {
            ElementType elem = affinity.Element;
            ElementType resist = affinity.ResistElement;
            ElementType weak = affinity.WeakElement;

            if (catalyst?.InvertsElementAndStats == true)
            {
                elem = InvertElement(elem);
                (resist, weak) = (weak, resist);
            }

            return (elem, resist, weak);
        }

        if (chassis?.IsBondHybrid == true && hybrid is not null)
        {
            ElementType inherited = ElementType.Physical;
            if (db.Heroes.TryGetValue(hybrid.PartnerHeroId, out HeroDefinition? partnerDef) && partnerDef.FixedElements.Count > 0)
            {
                inherited = partnerDef.FixedElements[0];
            }
            else if (hybrid.BonusElements.Count > 0)
            {
                inherited = hybrid.BonusElements[0];
            }

            return (inherited, null, null);
        }

        return (ElementType.Physical, null, null);
    }

    private static Dictionary<ElementType, ElementAffinity> BuildDragonElementAffinities(
        BalanceDatabase db,
        GameState game,
        CombatState combat,
        ElementType? resistElement,
        ElementType? weakElement)
    {
        Dictionary<ElementType, ElementAffinity> map = HeroStatCalculator.BuildHumanElementAffinities(db, game, combat);

        if (resistElement.HasValue)
        {
            map[resistElement.Value] = ElementAffinity.Resist;
        }

        if (weakElement.HasValue)
        {
            map[weakElement.Value] = ElementAffinity.Weak;
        }

        return map;
    }

    private static List<string> BuildAvailableSkillIds(
        ChassisDefinition? chassis,
        AllyHybridDefinition? hybrid,
        AffinityDefinition? affinity)
    {
        var skills = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        if (hybrid is not null)
        {
            for (int i = 0; i < hybrid.SkillIds.Count; i++)
            {
                string id = hybrid.SkillIds[i];
                if (!string.IsNullOrWhiteSpace(id) && seen.Add(id))
                {
                    skills.Add(id);
                }
            }
        }

        if (chassis is not null)
        {
            for (int i = 0; i < chassis.SkillIds.Count; i++)
            {
                string id = chassis.SkillIds[i];
                if (!string.IsNullOrWhiteSpace(id) && seen.Add(id))
                {
                    skills.Add(id);
                }
            }
        }

        if (affinity is not null && !string.IsNullOrWhiteSpace(affinity.SkillId) && seen.Add(affinity.SkillId))
        {
            skills.Add(affinity.SkillId);
        }

        return skills;
    }

    private static string BuildFormName(
        BalanceDatabase db,
        ChassisDefinition? chassis,
        AllyHybridDefinition? hybrid,
        AffinityDefinition? affinity,
        CatalystDefinition? catalyst,
        ElementType resolvedElement)
    {
        string baseName = hybrid is not null
            ? hybrid.Name
            : chassis is not null
                ? $"{chassis.Name} Dragon"
                : "Unknown Dragon";

        var tokens = new List<string>(3);

        if (catalyst is not null)
        {
            string prefix = catalyst.Id switch
            {
                "catalyst_invert" => "Inverted",
                "catalyst_ascend" => "Ascended",
                "catalyst_anchor" => "Anchored",
                _ => catalyst.Name
            };
            tokens.Add(prefix);
        }

        if (affinity is not null)
        {
            AffinityDefinition? visualAffinity = catalyst?.InvertsElementAndStats == true
                ? FindAffinityByElement(db, resolvedElement) ?? affinity
                : affinity;
            tokens.Add(visualAffinity.Name);
        }

        tokens.Add(baseName);
        return string.Join(" ", tokens);
    }

    private static (HeroPalette Palette, string AuraHex) ResolveVisualPalette(
        BalanceDatabase db,
        ChassisDefinition? chassis,
        AllyHybridDefinition? hybrid,
        AffinityDefinition? affinity,
        CatalystDefinition? catalyst,
        ElementType resolvedElement)
    {
        HeroPalette basePalette = hybrid?.Palette
            ?? chassis?.Palette
            ?? (db.Heroes.TryGetValue(HeroStatCalculator.KaelHeroId, out HeroDefinition? kaelDef) ? kaelDef.Palette : new HeroPalette());

        AffinityDefinition? effectiveAffinity = affinity is not null && catalyst?.InvertsElementAndStats == true
            ? FindAffinityByElement(db, resolvedElement) ?? affinity
            : affinity;

        string primary = basePalette.Primary;
        string secondary = effectiveAffinity?.Palette?.Primary ?? basePalette.Secondary;
        string accent = catalyst?.Palette?.Accent
            ?? effectiveAffinity?.Palette?.Accent
            ?? basePalette.Accent;

        string auraHex = catalyst?.AuraHex
            ?? effectiveAffinity?.AuraHex
            ?? hybrid?.AuraHex
            ?? chassis?.AuraHex
            ?? accent;

        return (new HeroPalette { Primary = primary, Secondary = secondary, Accent = accent }, auraHex);
    }

    private static AffinityDefinition? FindAffinityByElement(BalanceDatabase db, ElementType element)
    {
        foreach (AffinityDefinition candidate in db.Affinities.Values)
        {
            if (candidate.Element == element)
            {
                return candidate;
            }
        }

        return null;
    }
}
