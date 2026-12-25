using Dracokith.Core.Models;

namespace Dracokith.Core.Combat;

/// <summary>
/// Detailed Speed EX Turn eligibility evaluation for a living Front-Row hero (§2.4).
/// </summary>
public sealed record ExTurnEvaluation
{
    public string HeroId { get; init; } = string.Empty;
    public int HeroSlotIndex { get; init; }
    public int HeroEffAgl { get; init; }
    public double AvgEnemyAgl { get; init; }
    public int MaxEnemyAgl { get; init; }
    public double RequiredAvgThreshold { get; init; }
    public bool MeetsSpeedThreshold { get; init; }
    public bool OnCooldown { get; init; }
    public bool EarnsExTurn { get; init; }
}

/// <summary>
/// Field-Strike encounter initiation evaluation (§2.4):
/// Instant Field-Clear when <c>PartyAvgLevel - PackLevel &gt;= 8</c>, otherwise Non-Bankable Opening Ambush EX Turn.
/// </summary>
public sealed record FieldStrikeEvaluation
{
    public int PartyAvgLevel { get; init; }
    public int PackLevel { get; init; }
    public int LevelDifference { get; init; }
    public bool IsInstantFieldClear { get; init; }
    public bool GrantsOpeningAmbushEx { get; init; }
}

/// <summary>
/// Deterministic weight-adjusted <c>EffAGL</c>, Speed EX Turn, Stagger/Disrupt Break EX Turn,
/// 1-round per-unit EX Cooldown, Field-Strike Opening EX Turn, and Instant Field-Clear calculator (§2.1, §2.4).
/// </summary>
public static class ExTurnCalculator
{
    public const double SpeedExAvgMultiplier = 1.75;
    public const int InstantFieldClearLevelGap = 8;
    public const double InstantFieldClearExpRate = 0.50;

    /// <summary>
    /// Computes equipment weight penalty: <c>Floor(Max(0, totalWeight) * 0.50)</c> (§2.1).
    /// </summary>
    public static int ComputeWeightPenalty(int totalEquipmentWeight)
    {
        int clampedWeight = Math.Max(0, totalEquipmentWeight);
        return (int)Math.Floor(clampedWeight * 0.50);
    }

    /// <summary>
    /// Exact §2.1 weight-adjusted Effective Agility formula:
    /// <c>Max(1, Floor((BaseAGL + EquipAglBonus - WeightPenalty) * DragonAglMult * MealAllStatsMult * FormationAglMult * BuffAglMult * StatusAglMult))</c>.
    /// </summary>
    public static int ComputeEffectiveAgl(
        int baseAgl,
        int equipAglBonus,
        int totalEquipmentWeight,
        double dragonAglMult = 1.0,
        double mealAllStatsMult = 1.0,
        double formationAglMult = 1.0,
        double buffAglMult = 1.0,
        double statusAglMult = 1.0)
    {
        int weightPenalty = ComputeWeightPenalty(totalEquipmentWeight);
        double rawAgl = (baseAgl + equipAglBonus - weightPenalty)
                        * dragonAglMult
                        * mealAllStatsMult
                        * formationAglMult
                        * buffAglMult
                        * statusAglMult;
        return Math.Max(1, (int)Math.Floor(rawAgl));
    }

    /// <summary>
    /// Computes own weight-adjusted <c>EffAGL</c> directly from a live <see cref="CombatantState"/>,
    /// where <see cref="CombatantState.Agl"/> stores <c>BaseAGL + EquipAglBonus</c> and
    /// <see cref="CombatantState.EquipmentWeight"/> stores <c>Max(0, Weapon + Armor + Accessory + CreedWeightDelta)</c>.
    /// </summary>
    public static int ComputeOwnEffectiveAgl(
        CombatantState combatant,
        FormationType formation,
        double dragonAglMult = 1.0,
        double mealAllStatsMult = 1.0)
    {
        ArgumentNullException.ThrowIfNull(combatant);

        StatusStatMultipliers statusMults = StatusEngine.GetStatMultipliers(combatant);
        double formAglMult = combatant.IsPlayer
            ? FormationRules.GetSlotModifiers(formation, combatant).AglMult
            : 1.0;

        double effectiveDragonMult = combatant.IsDragon ? dragonAglMult : 1.0;
        double effectiveMealMult = combatant.IsPlayer ? mealAllStatsMult : 1.0;

        return ComputeEffectiveAgl(
            baseAgl: combatant.Agl,
            equipAglBonus: 0,
            totalEquipmentWeight: combatant.IsPlayer ? combatant.EquipmentWeight : 0,
            dragonAglMult: effectiveDragonMult,
            mealAllStatsMult: effectiveMealMult,
            formationAglMult: formAglMult,
            buffAglMult: statusMults.BuffAglMult,
            statusAglMult: statusMults.StatusAglMult);
    }

    /// <summary>
    /// Computes final <c>EffAGL</c> for a hero including <c>formation_relay</c> Slot 0 inheritance
    /// strictly while <c>S0.HP &gt; 0 &amp;&amp; !S0.IsMerged</c> (§2.3).
    /// </summary>
    public static int ComputeCombatEffectiveAgl(
        CombatantState combatant,
        CombatState state,
        double mealAllStatsMult = 1.0)
    {
        ArgumentNullException.ThrowIfNull(combatant);
        ArgumentNullException.ThrowIfNull(state);

        double dragonAglMult = (combatant.IsDragon && state.Dragon.IsActive)
            ? state.Dragon.ResolvedMultipliers.Agl
            : 1.0;

        int ownAgl = ComputeOwnEffectiveAgl(combatant, state.ActiveFormation, dragonAglMult, mealAllStatsMult);
        if (!combatant.IsPlayer || !combatant.IsFrontRow || state.ActiveFormation != FormationType.Relay)
        {
            return ownAgl;
        }

        if (combatant.SlotIndex is not (1 or 2))
        {
            return ownAgl;
        }

        CombatantState? slot0 = FormationRules.GetHeroAtSlot(state, 0);
        if (slot0 is null || slot0.CurrentHp <= 0 || slot0.IsMerged)
        {
            return ownAgl;
        }

        double slot0DragonAgl = (slot0.IsDragon && state.Dragon.IsActive)
            ? state.Dragon.ResolvedMultipliers.Agl
            : 1.0;
        int slot0EffAgl = ComputeOwnEffectiveAgl(slot0, state.ActiveFormation, slot0DragonAgl, mealAllStatsMult);

        return FormationRules.ResolveRelayEffectiveAgl(
            state.ActiveFormation,
            combatant.SlotIndex,
            combatant.IsFrontRow,
            ownAgl,
            slot0,
            slot0EffAgl);
    }

    /// <summary>
    /// Evaluates Phase-3 Speed EX Turn eligibility (§2.4):
    /// <c>hero.EffAGL &gt;= 1.75 * Avg(AliveEnemyEffAGL) &amp;&amp; hero.EffAGL &gt;= Max(AliveEnemyEffAGL) &amp;&amp; ExCooldownRounds == 0</c>.
    /// </summary>
    public static ExTurnEvaluation EvaluateSpeedExTurn(
        CombatantState hero,
        int heroEffAgl,
        IReadOnlyList<int> aliveEnemyEffAgls)
    {
        ArgumentNullException.ThrowIfNull(hero);
        ArgumentNullException.ThrowIfNull(aliveEnemyEffAgls);

        int clampedHeroAgl = Math.Max(1, heroEffAgl);

        if (!hero.IsPlayer || !hero.IsFrontRow || !hero.IsAlive || hero.IsMerged || aliveEnemyEffAgls.Count == 0)
        {
            return new ExTurnEvaluation
            {
                HeroId = hero.Id,
                HeroSlotIndex = hero.SlotIndex,
                HeroEffAgl = clampedHeroAgl,
                AvgEnemyAgl = 0.0,
                MaxEnemyAgl = 0,
                RequiredAvgThreshold = 0.0,
                MeetsSpeedThreshold = false,
                OnCooldown = hero.ExCooldownRounds > 0,
                EarnsExTurn = false
            };
        }

        double sum = 0.0;
        int max = 1;
        for (int i = 0; i < aliveEnemyEffAgls.Count; i++)
        {
            int agl = Math.Max(1, aliveEnemyEffAgls[i]);
            sum += agl;
            if (agl > max)
            {
                max = agl;
            }
        }

        double avg = Math.Max(1.0, sum / aliveEnemyEffAgls.Count);
        double requiredAvgThreshold = SpeedExAvgMultiplier * avg;
        bool meetsThreshold = clampedHeroAgl >= requiredAvgThreshold && clampedHeroAgl >= max;
        bool onCooldown = hero.ExCooldownRounds > 0;

        return new ExTurnEvaluation
        {
            HeroId = hero.Id,
            HeroSlotIndex = hero.SlotIndex,
            HeroEffAgl = clampedHeroAgl,
            AvgEnemyAgl = avg,
            MaxEnemyAgl = max,
            RequiredAvgThreshold = requiredAvgThreshold,
            MeetsSpeedThreshold = meetsThreshold,
            OnCooldown = onCooldown,
            EarnsExTurn = meetsThreshold && !onCooldown
        };
    }

    /// <summary>
    /// Evaluates Phase-3 Speed EX Turns for all living, unmerged Front-Row heroes in slot order (0..2).
    /// </summary>
    public static IReadOnlyList<ExTurnEvaluation> EvaluateFrontRowSpeedExTurns(
        CombatState state,
        double mealAllStatsMult = 1.0)
    {
        ArgumentNullException.ThrowIfNull(state);

        List<int> aliveEnemyAgls = [];
        for (int i = 0; i < state.Enemies.Count; i++)
        {
            CombatantState enemy = state.Enemies[i];
            if (enemy.IsAlive)
            {
                aliveEnemyAgls.Add(ComputeCombatEffectiveAgl(enemy, state, mealAllStatsMult));
            }
        }

        var results = new List<ExTurnEvaluation>(3);
        for (int slot = 0; slot < 3; slot++)
        {
            CombatantState? hero = FormationRules.GetHeroAtSlot(state, slot);
            if (hero is null)
            {
                continue;
            }

            int heroAgl = ComputeCombatEffectiveAgl(hero, state, mealAllStatsMult);
            results.Add(EvaluateSpeedExTurn(hero, heroAgl, aliveEnemyAgls));
        }

        return results;
    }

    /// <summary>
    /// Checks whether <paramref name="actingHero"/> is eligible for an immediate Stagger/Disrupt Break EX Turn (§2.4, §3.3).
    /// </summary>
    public static bool CanEarnStaggerBreakExTurn(CombatantState actingHero)
    {
        ArgumentNullException.ThrowIfNull(actingHero);
        return actingHero.IsPlayer &&
               actingHero.IsFrontRow &&
               actingHero.IsAlive &&
               !actingHero.IsMerged &&
               actingHero.ExCooldownRounds == 0;
    }

    /// <summary>
    /// Records the 1-round per-unit EX Cooldown after executing a Speed or Stagger-Break EX Turn (§2.4).
    /// Note: Field-Strike Opening Ambush EX Turns do NOT invoke this method.
    /// </summary>
    public static void ApplyExCooldown(CombatantState hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        hero.ExCooldownRounds = 1;
    }

    /// <summary>
    /// Evaluates a field-map strike against a roaming encounter pack (§2.4):
    /// Instant Field-Clear if <c>partyAvgLevel - packLevel &gt;= 8</c>; otherwise Opening Ambush EX Turn.
    /// </summary>
    public static FieldStrikeEvaluation EvaluateFieldStrike(int partyAvgLevel, int packLevel)
    {
        int diff = partyAvgLevel - packLevel;
        bool instantClear = diff >= InstantFieldClearLevelGap;
        return new FieldStrikeEvaluation
        {
            PartyAvgLevel = partyAvgLevel,
            PackLevel = packLevel,
            LevelDifference = diff,
            IsInstantFieldClear = instantClear,
            GrantsOpeningAmbushEx = !instantClear
        };
    }

    /// <summary>
    /// Returns Instant Field-Clear EXP per hero: <c>Ceiling(BaseExp * 0.50)</c> (§2.4).
    /// </summary>
    public static int ComputeInstantFieldClearExp(int baseExp)
    {
        if (baseExp <= 0)
        {
            return 0;
        }

        return (int)Math.Ceiling(baseExp * InstantFieldClearExpRate);
    }

    /// <summary>
    /// Returns living Front-Row heroes eligible for the non-bankable Round-1 Field-Strike Opening EX Turn (§2.4).
    /// </summary>
    public static IReadOnlyList<CombatantState> GetOpeningAmbushExActors(CombatState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (!state.IsAmbushEx || state.RoundNumber != 1)
        {
            return [];
        }

        var actors = new List<CombatantState>(3);
        for (int slot = 0; slot < 3; slot++)
        {
            CombatantState? hero = FormationRules.GetHeroAtSlot(state, slot);
            if (hero is not null && hero.IsAlive && !hero.IsMerged)
            {
                actors.Add(hero);
            }
        }

        return actors;
    }
}
