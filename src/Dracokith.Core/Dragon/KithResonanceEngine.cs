using Dracokith.Core.Data;
using Dracokith.Core.Models;

namespace Dracokith.Core.Dragon;

/// <summary>
/// Outcome of consuming Battle Strain when executing a Kith Art, Reserve Vent, or Strain-cost skill (§5.1).
/// </summary>
public sealed record StrainConsumeResult
{
    public bool Success { get; init; }
    public int RequestedCost { get; init; }
    public int ConsumedAmount { get; init; }
    public int StrainBefore { get; init; }
    public int StrainAfter { get; init; }
    public int ReservedAfter { get; init; }
    public bool FellBackDueToInsufficientStrain { get; init; }
}

/// <summary>
/// Validation outcome for queuing the 1 Dedicated Back-Row Reserve Vent order in Phase 0 (§4.1, §6.2).
/// </summary>
public sealed record ReserveVentValidationResult
{
    public bool IsValid { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = [];
    public SkillDefinition? Skill { get; init; }
    public IReadOnlyList<ElementType> ResolvedFixedElements { get; init; } = [];
    public int RequiredStrain { get; init; }
    public int AvailableStrain { get; init; }
}

/// <summary>
/// Validation outcome for queuing a Front-Row Kith Art (or Strain-siphoning Codex skill) in Phase 0 (§5.1, §6.2).
/// </summary>
public sealed record KithArtValidationResult
{
    public bool IsValid { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = [];
    public SkillDefinition? Skill { get; init; }
    public IReadOnlyList<ElementType> ResolvedFixedElements { get; init; } = [];
    public int RequiredStrain { get; init; }
    public int AvailableStrain { get; init; }
}

/// <summary>
/// Pure deterministic Any-Row Party Strain Siphoning, Strain-Reservation anti-double-spend,
/// Dedicated Back-Row Reserve Vent validation, and Fixed Character Element resolver (§4.1, §5.1, §6.2).
/// </summary>
public static class KithResonanceEngine
{
    /// <summary>
    /// Initializes <see cref="CombatState.ActiveStrain"/> from <see cref="PartyState.DelveLingeringStrain"/>
    /// at battle start so companions can siphon carried delve Strain even while Kael remains in human form (§5.1).
    /// </summary>
    public static int InitializeBattleStrain(
        CombatState combat,
        GameState game,
        int maxCarryover = StrainEngine.DefaultHumanStrainCap)
    {
        return StrainEngine.InitializeBattleStrain(game, combat, maxCarryover);
    }

    /// <summary>
    /// Returns unreserved Battle Strain available for queuing Phase 0 Kith Arts and the Reserve Vent:
    /// <c>Max(0, BattleStrain - ReservedStrain)</c> (§5.1 Edge Case 4).
    /// </summary>
    public static int GetAvailableStrain(CombatState combat, GameState? game = null)
    {
        ArgumentNullException.ThrowIfNull(combat);
        _ = game; // BattleStrain is initialized from game.Party.DelveLingeringStrain at battle start.
        return Math.Max(0, combat.ActiveStrain - combat.ReservedStrain);
    }

    /// <summary>
    /// Checks whether the party currently has enough unreserved Strain to pay <paramref name="strainCost"/>.
    /// Works identically in both Dragon and Human form (§5.1, §6.2).
    /// </summary>
    public static bool CanPayStrain(CombatState combat, GameState? game, int strainCost)
    {
        ArgumentNullException.ThrowIfNull(combat);

        if (strainCost <= 0)
        {
            return true;
        }

        return GetAvailableStrain(combat, game) >= strainCost;
    }

    /// <summary>
    /// Reserves <paramref name="strainCost"/> during Phase 0 command input to prevent double-spend
    /// across multiple Kith Arts and the Reserve Vent (§5.1 Edge Case 4).
    /// </summary>
    public static bool ReserveStrain(CombatState combat, GameState? game, int strainCost)
    {
        ArgumentNullException.ThrowIfNull(combat);

        if (strainCost <= 0)
        {
            return true;
        }

        if (!CanPayStrain(combat, game, strainCost))
        {
            return false;
        }

        combat.ReservedStrain += strainCost;
        return true;
    }

    /// <summary>
    /// Releases previously reserved Strain (e.g., when cancelling or changing a Phase 0 order).
    /// Returns the exact amount released; never drops <see cref="CombatState.ReservedStrain"/> below 0.
    /// </summary>
    public static int ReleaseReservedStrain(CombatState combat, int strainCost)
    {
        ArgumentNullException.ThrowIfNull(combat);

        if (strainCost <= 0 || combat.ReservedStrain <= 0)
        {
            return 0;
        }

        int released = Math.Min(combat.ReservedStrain, strainCost);
        combat.ReservedStrain -= released;
        return released;
    }

    /// <summary>
    /// Clears all pending Strain reservations (e.g., at end of round or battle reset).
    /// </summary>
    public static void ClearAllReservedStrain(CombatState combat)
    {
        ArgumentNullException.ThrowIfNull(combat);
        combat.ReservedStrain = 0;
    }

    /// <summary>
    /// Consumes <paramref name="strainCost"/> from active/carried Battle Strain at execution time (§5.1).
    /// Releases the action's reservation first; never drops Strain below 0; gracefully signals fallback
    /// if an interrupt reduced Battle Strain below cost beforehand; synchronizes carried
    /// <see cref="PartyState.DelveLingeringStrain"/> downward when siphoned below its carried floor.
    /// </summary>
    public static StrainConsumeResult ConsumeStrain(
        CombatState combat,
        GameState? game,
        int strainCost,
        bool releaseReservation = true,
        string? actorId = null,
        string? skillId = null)
    {
        ArgumentNullException.ThrowIfNull(combat);

        if (strainCost <= 0)
        {
            return new StrainConsumeResult
            {
                Success = true,
                RequestedCost = strainCost,
                ConsumedAmount = 0,
                StrainBefore = combat.ActiveStrain,
                StrainAfter = combat.ActiveStrain,
                ReservedAfter = combat.ReservedStrain,
                FellBackDueToInsufficientStrain = false
            };
        }

        if (releaseReservation)
        {
            ReleaseReservedStrain(combat, strainCost);
        }

        int before = combat.ActiveStrain;
        if (before < strainCost)
        {
            combat.ReservedStrain = Math.Min(combat.ReservedStrain, combat.ActiveStrain);
            return new StrainConsumeResult
            {
                Success = false,
                RequestedCost = strainCost,
                ConsumedAmount = 0,
                StrainBefore = before,
                StrainAfter = before,
                ReservedAfter = combat.ReservedStrain,
                FellBackDueToInsufficientStrain = true
            };
        }

        int after = Math.Max(0, before - strainCost);
        combat.ActiveStrain = after;
        combat.ReservedStrain = Math.Min(combat.ReservedStrain, after);

        if (game is not null)
        {
            // Draining below carried Delve Strain immediately lowers DelveLingeringStrain cleanly.
            game.Party.DelveLingeringStrain = Math.Max(0, Math.Min(game.Party.DelveLingeringStrain, after));

            game.Telemetry.Record(new TelemetryEvent
            {
                RoundNumber = combat.RoundNumber,
                Phase = combat.Phase,
                EventType = TelemetryEventType.StrainChange,
                ActorId = actorId,
                SkillId = skillId,
                Value = -strainCost,
                StrainBefore = before,
                StrainAfter = after,
                Summary = $"Siphoned {strainCost} Strain ({before}% -> {after}%)."
            });
        }

        return new StrainConsumeResult
        {
            Success = true,
            RequestedCost = strainCost,
            ConsumedAmount = strainCost,
            StrainBefore = before,
            StrainAfter = after,
            ReservedAfter = combat.ReservedStrain,
            FellBackDueToInsufficientStrain = false
        };
    }

    /// <summary>
    /// Validates queuing a Back-Row Reserve Vent order for Phase 1 execution (§4.1, §5.1, §6.2):
    /// verifies hero is in Back Row, alive, not merged, skill is <see cref="SkillCategory.ReserveVent"/>
    /// owned by the hero, not on cooldown, party has sufficient unreserved Strain, and strictly
    /// 1 Dedicated Reserve Vent per round.
    /// </summary>
    public static ReserveVentValidationResult ValidateReserveVentOrder(
        BalanceDatabase db,
        CombatState combat,
        string heroId,
        string ventSkillId,
        GameState? game = null,
        bool ignoreExistingQueuedVent = false)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(combat);

        var errors = new List<string>();
        int availableStrain = GetAvailableStrain(combat, game);

        if (combat.Outcome != CombatOutcome.Ongoing)
        {
            errors.Add("Battle has already ended.");
        }

        bool reserveAllowed = game is not null
            ? game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes)
            : combat.IsReserveLanesAllowed;
        bool kithAllowed = game is not null
            ? game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance)
            : combat.IsKithResonanceAllowed;

        if (!reserveAllowed)
        {
            errors.Add("Back-Row Reserve Vents are not yet unlocked (requires feature_reserve_lanes).");
        }
        else if (!kithAllowed)
        {
            errors.Add("Reserve Vents require Kith Resonance (requires feature_kith_resonance).");
        }

        if (!ignoreExistingQueuedVent && combat.QueuedReserveVent is not null)
        {
            errors.Add("Only 1 Dedicated Back-Row Reserve Vent may be queued per round.");
        }

        CombatantState? heroCombatant = HeroStatCalculator.FindHeroCombatant(combat, heroId);
        if (heroCombatant is null)
        {
            errors.Add($"Hero '{heroId}' is not present in combat.");
        }
        else
        {
            if (!heroCombatant.IsBackRow)
            {
                errors.Add($"Hero '{heroCombatant.DisplayName}' must be in the Back Row to use a Reserve Vent.");
            }

            if (!heroCombatant.IsAlive)
            {
                errors.Add($"Hero '{heroCombatant.DisplayName}' is KO'd and cannot use a Reserve Vent.");
            }

            if (heroCombatant.IsMerged)
            {
                errors.Add($"Hero '{heroCombatant.DisplayName}' is merged with Kael and cannot use a Reserve Vent.");
            }

            if (heroCombatant.IsDragon)
            {
                errors.Add($"Hero '{heroCombatant.DisplayName}' is in Dragon Form and cannot use a Reserve Vent.");
            }
        }

        SkillDefinition? skill = null;
        if (string.IsNullOrWhiteSpace(ventSkillId) || !db.Skills.TryGetValue(ventSkillId, out skill))
        {
            errors.Add($"Unknown Reserve Vent skill '{ventSkillId}'.");
        }
        else if (skill.Category != SkillCategory.ReserveVent)
        {
            errors.Add($"Skill '{skill.Name}' is not a Back-Row Reserve Vent.");
        }

        HeroDefinition? heroDef = !string.IsNullOrWhiteSpace(heroId) && db.Heroes.TryGetValue(heroId, out HeroDefinition? resolvedHeroDef)
            ? resolvedHeroDef
            : null;
        if (heroDef is null)
        {
            errors.Add($"Unknown hero definition '{heroId}'.");
        }
        else if (skill is not null && !string.Equals(heroDef.ReserveVentId, skill.Id, StringComparison.Ordinal))
        {
            errors.Add($"Hero '{heroDef.Name}' does not own Reserve Vent '{skill.Id}'.");
        }

        if (heroCombatant is not null
            && skill is not null
            && heroCombatant.SkillCooldowns.TryGetValue(skill.Id, out int cooldown)
            && cooldown > 0)
        {
            errors.Add($"Reserve Vent '{skill.Name}' is on cooldown ({cooldown} turn(s) remaining).");
        }

        int requiredStrain = skill?.StrainCost ?? 0;
        if (skill is not null && !CanPayStrain(combat, game, requiredStrain))
        {
            errors.Add($"Insufficient available Strain ({availableStrain}/{requiredStrain}).");
        }

        IReadOnlyList<ElementType> fixedElements = skill is not null && heroDef is not null
            ? GetFixedSkillElements(db, heroDef.Id, skill)
            : [];

        return new ReserveVentValidationResult
        {
            IsValid = errors.Count == 0,
            Errors = errors,
            Skill = skill,
            ResolvedFixedElements = fixedElements,
            RequiredStrain = requiredStrain,
            AvailableStrain = availableStrain
        };
    }

    /// <summary>
    /// Validates queuing a Front-Row Kith Art (or Strain-siphoning Codex skill) in Phase 0 (§5.1, §6.2).
    /// </summary>
    public static KithArtValidationResult ValidateKithArtOrder(
        BalanceDatabase db,
        CombatState combat,
        string heroId,
        string kithSkillId,
        GameState? game = null,
        bool checkStrainAvailability = true)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(combat);

        var errors = new List<string>();
        int availableStrain = GetAvailableStrain(combat, game);

        if (combat.Outcome != CombatOutcome.Ongoing)
        {
            errors.Add("Battle has already ended.");
        }

        bool kithAllowed = game is not null
            ? game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance)
            : combat.IsKithResonanceAllowed;

        if (!kithAllowed)
        {
            errors.Add("Kith Resonance Arts are not yet unlocked (requires feature_kith_resonance).");
        }

        CombatantState? heroCombatant = HeroStatCalculator.FindHeroCombatant(combat, heroId);
        if (heroCombatant is null)
        {
            errors.Add($"Hero '{heroId}' is not present in combat.");
        }
        else
        {
            if (!heroCombatant.IsFrontRow)
            {
                errors.Add($"Hero '{heroCombatant.DisplayName}' must be in the Front Row to use a Kith Art.");
            }

            if (!heroCombatant.IsAlive)
            {
                errors.Add($"Hero '{heroCombatant.DisplayName}' is KO'd and cannot use a Kith Art.");
            }

            if (heroCombatant.IsMerged)
            {
                errors.Add($"Hero '{heroCombatant.DisplayName}' is merged with Kael and cannot act independently.");
            }
        }

        SkillDefinition? skill = null;
        if (string.IsNullOrWhiteSpace(kithSkillId) || !db.Skills.TryGetValue(kithSkillId, out skill))
        {
            errors.Add($"Unknown Kith Art skill '{kithSkillId}'.");
        }
        else if (skill.Category != SkillCategory.KithArt && skill.StrainCost <= 0)
        {
            errors.Add($"Skill '{skill.Name}' is not a Kith Art or Strain-siphoning skill.");
        }

        HeroDefinition? heroDef = !string.IsNullOrWhiteSpace(heroId) && db.Heroes.TryGetValue(heroId, out HeroDefinition? resolvedHeroDef)
            ? resolvedHeroDef
            : null;
        if (heroDef is null)
        {
            errors.Add($"Unknown hero definition '{heroId}'.");
        }
        else if (skill is not null)
        {
            bool ownsSignatureKith = skill.Category == SkillCategory.KithArt
                && string.Equals(heroDef.KithArtId, skill.Id, StringComparison.Ordinal);
            bool hasEquippedCodexStrainSkill = skill.Category != SkillCategory.KithArt
                && skill.StrainCost > 0
                && (game?.Party.GetHero(heroDef.Id)?.EquippedCodexSkillIds.Contains(skill.Id) ?? true);

            if (!ownsSignatureKith && !hasEquippedCodexStrainSkill)
            {
                errors.Add($"Hero '{heroDef.Name}' cannot use Kith skill '{skill.Id}'.");
            }
        }

        if (heroCombatant is not null
            && skill is not null
            && heroCombatant.SkillCooldowns.TryGetValue(skill.Id, out int cooldown)
            && cooldown > 0)
        {
            errors.Add($"Skill '{skill.Name}' is on cooldown ({cooldown} turn(s) remaining).");
        }

        int requiredStrain = skill?.StrainCost ?? 0;
        if (checkStrainAvailability && skill is not null && !CanPayStrain(combat, game, requiredStrain))
        {
            errors.Add($"Insufficient available Strain ({availableStrain}/{requiredStrain}).");
        }

        IReadOnlyList<ElementType> fixedElements = skill is not null && heroDef is not null
            ? GetFixedSkillElements(db, heroDef.Id, skill)
            : [];

        return new KithArtValidationResult
        {
            IsValid = errors.Count == 0,
            Errors = errors,
            Skill = skill,
            ResolvedFixedElements = fixedElements,
            RequiredStrain = requiredStrain,
            AvailableStrain = availableStrain
        };
    }

    /// <summary>
    /// Returns the hero's Front-Row Kith Art(s), strictly preserving Fixed Character Elements
    /// (never overridden by Kael's active Dragon Affinity) (§6.2).
    /// </summary>
    public static IReadOnlyList<SkillDefinition> GetHeroKithArts(BalanceDatabase db, HeroRuntimeState hero)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(hero);

        if (!db.Heroes.TryGetValue(hero.HeroId, out HeroDefinition? def)
            || string.IsNullOrWhiteSpace(def.KithArtId)
            || !db.Skills.TryGetValue(def.KithArtId, out SkillDefinition? skill)
            || skill.Category != SkillCategory.KithArt)
        {
            return [];
        }

        return [EnsureFixedCharacterElements(def, skill)];
    }

    /// <summary>
    /// Returns the hero's Back-Row Reserve Vent(s), strictly preserving Fixed Character Elements
    /// (never overridden by Kael's active Dragon Affinity) (§6.2).
    /// </summary>
    public static IReadOnlyList<SkillDefinition> GetHeroReserveVents(BalanceDatabase db, HeroRuntimeState hero)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(hero);

        if (!db.Heroes.TryGetValue(hero.HeroId, out HeroDefinition? def)
            || string.IsNullOrWhiteSpace(def.ReserveVentId)
            || !db.Skills.TryGetValue(def.ReserveVentId, out SkillDefinition? skill)
            || skill.Category != SkillCategory.ReserveVent)
        {
            return [];
        }

        return [EnsureFixedCharacterElements(def, skill)];
    }

    /// <summary>
    /// Resolves a companion's Fixed Character Elements for Kith Arts, Reserve Vents, and Reserve Assists,
    /// guaranteeing Dragon Affinity never overrides companion element identity (§6.2).
    /// </summary>
    public static IReadOnlyList<ElementType> GetFixedSkillElements(
        BalanceDatabase db,
        string heroId,
        SkillDefinition skill)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(skill);

        if (skill.Category is SkillCategory.KithArt or SkillCategory.ReserveVent or SkillCategory.ReserveAssist
            && db.Heroes.TryGetValue(heroId, out HeroDefinition? def)
            && def.FixedElements.Count > 0)
        {
            return def.FixedElements;
        }

        return skill.Elements;
    }

    /// <summary>
    /// Computes the Kith Art potency multiplier from companion Bond Rank (&gt;= 2 gives +5%),
    /// Kael's Back-Row <c>assist_kael_ember_guard</c> (+10%), and <c>vent_kael_steady_hearth</c> (+10%) (§3.2, §6.2).
    /// </summary>
    public static double ComputeKithArtDamageMultiplier(
        GameState game,
        string casterHeroId,
        bool kaelAssistActive = false,
        bool steadyHearthActive = false)
    {
        ArgumentNullException.ThrowIfNull(game);

        double mult = 1.00;
        if (game.Bonds.GetBondRank(casterHeroId) >= 2)
        {
            mult += 0.05;
        }

        if (kaelAssistActive)
        {
            mult += 0.10;
        }

        if (steadyHearthActive)
        {
            mult += 0.10;
        }

        return mult;
    }

    private static SkillDefinition EnsureFixedCharacterElements(HeroDefinition heroDef, SkillDefinition skill)
    {
        if (heroDef.FixedElements.Count == 0)
        {
            return skill;
        }

        bool matches = skill.Elements.Count == heroDef.FixedElements.Count;
        if (matches)
        {
            for (int i = 0; i < heroDef.FixedElements.Count; i++)
            {
                if (skill.Elements[i] != heroDef.FixedElements[i])
                {
                    matches = false;
                    break;
                }
            }
        }

        return matches ? skill : skill with { Elements = [.. heroDef.FixedElements] };
    }
}
