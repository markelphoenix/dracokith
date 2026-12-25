using Dracokith.Core.Data;
using Dracokith.Core.Models;

namespace Dracokith.Core.Dragon;

/// <summary>
/// Aggregated stat and tactical bonuses from a hero's equipped weapon, armor, and accessory.
/// </summary>
public sealed record EquipmentStatSummary(
    StatBlock StatBonuses,
    int RawWeight,
    double BonusCrit,
    double BackRowCpBonus,
    double ComboDmgBonus,
    double StrainGainMult);

/// <summary>
/// Stat, heal, and counter multipliers granted by the active tactical formation for a hero slot (§2.3).
/// </summary>
public sealed record FormationStatMultipliers(
    double Pwr,
    double Def,
    double Int,
    double Mdef,
    double Agl,
    double Heal,
    double Counter)
{
    public static FormationStatMultipliers Identity { get; } = new(1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0);
}

/// <summary>
/// Complete deterministic stat breakdown for a hero in or out of combat (§2.1–§2.3, §3.2, §3.4, §5.1).
/// </summary>
public sealed record HeroCombatStatSnapshot
{
    public string HeroId { get; init; } = string.Empty;
    public StatBlock BaseStats { get; init; } = StatBlock.Zero;
    public StatBlock EquipmentBonuses { get; init; } = StatBlock.Zero;
    public int HumanEffectiveMaxHp { get; init; }
    public int EffectiveMaxHp { get; init; }
    public int EffectiveMaxAp { get; init; }
    public int EffectiveWeight { get; init; }
    public int WeightPenalty { get; init; }
    public double EffectivePwr { get; init; }
    public double EffectiveDef { get; init; }
    public double EffectiveInt { get; init; }
    public double EffectiveMdef { get; init; }
    public int EffectiveAgl { get; init; }
    public int EffectiveLck { get; init; }
    public StatBlock EffectiveStats { get; init; } = StatBlock.Zero;
    public double BaseCounterRate { get; init; }
    public double EffectiveCounterRate { get; init; }
    public double EffectiveBackRowCpRate { get; init; }
    public double EquipmentBonusCrit { get; init; }
    public double AccuracyBonus { get; init; }
    public double EquipmentComboDmgBonus { get; init; }
    public double EquipmentStrainGainMult { get; init; } = 1.0;
    public double MealAllStatsMult { get; init; } = 1.0;
    public double MealMaxHpMult { get; init; } = 1.0;
    public double MealStrainGainMult { get; init; } = 1.0;
    public bool IsDragonScaled { get; init; }
}

/// <summary>
/// Pure deterministic hero stat, weight, agility, counter-rate, Dragon MaxHP, and
/// blended Dragon Breath calculator implementing §1.3, §2.1–§2.3, §3.2, §3.4, and §5.1.
/// </summary>
public static class HeroStatCalculator
{
    public const string KaelHeroId = "hero_kael";
    public const int SureEyeForgeWeightDelta = -4;
    public const double SureEyeForgeAccuracyBonus = 0.15;
    public const double MaxBackRowCpRate = 0.35;

    /// <summary>
    /// Computes accumulated mentor growth deltas from <see cref="HeroRuntimeState.MentorHistory"/>,
    /// falling back to <see cref="MentorProgressState.CumulativeMentorGrowthDeltas"/> when history
    /// contains only unapprenticed entries.
    /// </summary>
    public static StatBlock ComputeAccumulatedMentorDelta(
        BalanceDatabase db,
        GameState? game,
        HeroRuntimeState hero)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(hero);

        bool hasMentoredHistorySegment = false;
        StatBlock fromHistory = StatBlock.Zero;

        for (int i = 0; i < hero.MentorHistory.Count; i++)
        {
            MentorLevelSegment segment = hero.MentorHistory[i];
            if (segment.Levels <= 0 || string.IsNullOrWhiteSpace(segment.MentorId))
            {
                continue;
            }

            hasMentoredHistorySegment = true;
            if (db.Mentors.TryGetValue(segment.MentorId, out MentorDefinition? mentor))
            {
                fromHistory += mentor.GrowthDeltas.Scale(segment.Levels);
            }
        }

        if (hasMentoredHistorySegment)
        {
            return fromHistory;
        }

        return game is not null
            ? game.Mentors.GetCumulativeDelta(hero.HeroId)
            : StatBlock.Zero;
    }

    /// <summary>
    /// Computes a hero's protected integer base stats at their current level (§1.3, §2.1):
    /// <c>Math.Max(StatFloor, BaseLv1 + (L - 1) * BaseGrowth + AccumulatedMentorDelta)</c>.
    /// </summary>
    public static StatBlock ComputeBaseStats(
        BalanceDatabase db,
        GameState? game,
        HeroRuntimeState hero)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(hero);

        HeroDefinition def = GetHeroDefinition(db, hero.HeroId);
        int level = Math.Clamp(hero.Level, 1, 99);
        StatBlock mentorDelta = ComputeAccumulatedMentorDelta(db, game, hero);
        StatBlock raw = def.BaseStatsLv1 + def.GrowthPerLevel.Scale(level - 1) + mentorDelta;
        return raw.WithHeroFloors();
    }

    /// <summary>
    /// Aggregates stat bonuses, raw weight, crit bonus, back-row CP bonus, combo damage bonus,
    /// and Strain gain multiplier across Weapon + Armor + Accessory (§2.1, §10.6).
    /// </summary>
    public static EquipmentStatSummary ComputeEquipmentSummary(
        BalanceDatabase db,
        PartyState party,
        string heroId)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(party);

        StatBlock bonuses = StatBlock.Zero;
        int rawWeight = 0;
        double bonusCrit = 0.0;
        double cpBonus = 0.0;
        double comboBonus = 0.0;
        double strainGainMult = 1.0;

        AccumulateItem(db, party.GetWeaponId(heroId), ref bonuses, ref rawWeight, ref bonusCrit, ref cpBonus, ref comboBonus, ref strainGainMult);
        AccumulateItem(db, party.GetArmorId(heroId), ref bonuses, ref rawWeight, ref bonusCrit, ref cpBonus, ref comboBonus, ref strainGainMult);
        AccumulateItem(db, party.GetAccessoryId(heroId), ref bonuses, ref rawWeight, ref bonusCrit, ref cpBonus, ref comboBonus, ref strainGainMult);

        return new EquipmentStatSummary(bonuses, rawWeight, bonusCrit, cpBonus, comboBonus, strainGainMult);
    }

    /// <summary>
    /// Resolves the active per-delve Campfire Meal buff specification (neutral if none active).
    /// </summary>
    public static MealBuffSpec GetActiveMealBuffs(
        BalanceDatabase db,
        GameState game,
        CombatState? combat = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);

        string? mealId = combat is not null ? combat.ActiveMealId : game.Party.ActiveMealId;
        if (!string.IsNullOrWhiteSpace(mealId) && db.Meals.TryGetValue(mealId, out MealDefinition? meal))
        {
            return meal.Buffs;
        }

        return MealBuffSpec.Neutral;
    }

    /// <summary>
    /// Checks whether a hero's currently assigned Mentor grants the specified passive Creed ID.
    /// </summary>
    public static bool HasMentorCreed(BalanceDatabase db, HeroRuntimeState hero, string creedId)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(hero);

        if (string.IsNullOrWhiteSpace(hero.ActiveMentorId) || string.IsNullOrWhiteSpace(creedId))
        {
            return false;
        }

        return db.Mentors.TryGetValue(hero.ActiveMentorId, out MentorDefinition? mentor)
            && string.Equals(mentor.CreedId, creedId, StringComparison.Ordinal);
    }

    /// <summary>
    /// Returns exact stat, heal, and counter multipliers for the given formation and slot (§2.3).
    /// Back-row heroes always receive <see cref="FormationStatMultipliers.Identity"/>.
    /// </summary>
    public static FormationStatMultipliers GetFormationMultipliers(
        FormationType formation,
        int slotIndex,
        bool isFrontRow)
    {
        if (!isFrontRow)
        {
            return FormationStatMultipliers.Identity;
        }

        return formation switch
        {
            FormationType.Vanguard when slotIndex == 0 =>
                new FormationStatMultipliers(Pwr: 1.40, Def: 0.85, Int: 1.00, Mdef: 1.00, Agl: 1.00, Heal: 1.00, Counter: 2.00),
            FormationType.Bulwark =>
                new FormationStatMultipliers(Pwr: 1.00, Def: 1.25, Int: 1.00, Mdef: 1.25, Agl: 0.80, Heal: 1.00, Counter: 1.00),
            FormationType.Relay =>
                new FormationStatMultipliers(Pwr: 1.00, Def: 0.60, Int: 1.00, Mdef: 0.60, Agl: 1.00, Heal: 1.00, Counter: 1.00),
            FormationType.Sanctum when slotIndex == 2 =>
                new FormationStatMultipliers(Pwr: 1.00, Def: 1.00, Int: 1.35, Mdef: 1.00, Agl: 1.00, Heal: 1.35, Counter: 1.00),
            _ => FormationStatMultipliers.Identity
        };
    }

    /// <summary>
    /// Computes multiplicative PWR modifier from active statuses (<c>buff_might</c>, <c>debuff_weaken</c>).
    /// </summary>
    public static double GetStatusPwrMultiplier(CombatantState? combatant)
    {
        if (combatant is null)
        {
            return 1.0;
        }

        double mult = 1.0;
        if (combatant.HasStatus(StatusId.BuffMight))
        {
            mult *= 1.25;
        }

        if (combatant.HasStatus(StatusId.DebuffWeaken))
        {
            mult *= 0.80;
        }

        return mult;
    }

    /// <summary>
    /// Computes multiplicative DEF modifier from active statuses (<c>buff_aegis</c>, <c>debuff_sunder</c>,
    /// <c>status_rattled</c>) and voluntary Dragon Revert defensive stance (<c>+25%</c>).
    /// </summary>
    public static double GetStatusDefMultiplier(CombatantState? combatant)
    {
        if (combatant is null)
        {
            return 1.0;
        }

        double mult = 1.0;
        if (combatant.HasStatus(StatusId.BuffAegis))
        {
            mult *= 1.25;
        }

        if (combatant.HasStatus(StatusId.DebuffSunder))
        {
            mult *= 0.80;
        }

        if (combatant.HasStatus(StatusId.StatusRattled))
        {
            mult *= 0.75;
        }

        if (combatant.HasRevertDefBonus)
        {
            mult *= 1.25;
        }

        return mult;
    }

    /// <summary>
    /// Computes multiplicative INT modifier from active statuses (<c>buff_focus</c>, <c>debuff_weaken</c>).
    /// </summary>
    public static double GetStatusIntMultiplier(CombatantState? combatant)
    {
        if (combatant is null)
        {
            return 1.0;
        }

        double mult = 1.0;
        if (combatant.HasStatus(StatusId.BuffFocus))
        {
            mult *= 1.25;
        }

        if (combatant.HasStatus(StatusId.DebuffWeaken))
        {
            mult *= 0.80;
        }

        return mult;
    }

    /// <summary>
    /// Computes multiplicative MDEF modifier from active statuses (<c>buff_aegis</c>, <c>debuff_sunder</c>)
    /// and voluntary Dragon Revert defensive stance (<c>+25%</c>).
    /// </summary>
    public static double GetStatusMdefMultiplier(CombatantState? combatant)
    {
        if (combatant is null)
        {
            return 1.0;
        }

        double mult = 1.0;
        if (combatant.HasStatus(StatusId.BuffAegis))
        {
            mult *= 1.25;
        }

        if (combatant.HasStatus(StatusId.DebuffSunder))
        {
            mult *= 0.80;
        }

        if (combatant.HasRevertDefBonus)
        {
            mult *= 1.25;
        }

        return mult;
    }

    /// <summary>
    /// Computes multiplicative AGL modifier from active statuses (<c>buff_haste</c>, <c>debuff_slow</c>,
    /// <c>status_rattled</c>).
    /// </summary>
    public static double GetStatusAglMultiplier(CombatantState? combatant)
    {
        if (combatant is null)
        {
            return 1.0;
        }

        double mult = 1.0;
        if (combatant.HasStatus(StatusId.BuffHaste))
        {
            mult *= 1.25;
        }

        if (combatant.HasStatus(StatusId.DebuffSlow))
        {
            mult *= 0.75;
        }

        if (combatant.HasStatus(StatusId.StatusRattled))
        {
            mult *= 0.75;
        }

        return mult;
    }

    /// <summary>
    /// Computes total equipment weight floored at 0, applying <c>creed_sure_eye_forge</c> (-4) when active (§2.1).
    /// </summary>
    public static int ComputeEffectiveWeight(
        BalanceDatabase db,
        GameState game,
        HeroRuntimeState hero)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(hero);

        EquipmentStatSummary equip = ComputeEquipmentSummary(db, game.Party, hero.HeroId);
        int creedDelta = HasMentorCreed(db, hero, CanonicalCreedIds.SureEyeForge) ? SureEyeForgeWeightDelta : 0;
        return Math.Max(0, equip.RawWeight + creedDelta);
    }

    /// <summary>
    /// Computes a hero's human EffectiveMaxHP (§2.1):
    /// <c>Floor((BaseMaxHP + EquipHpBonus) * MealMaxHpMult * MealAllStatsMult * (1 - 0.10 * Exhaustion) * (HasDrained ? 0.85 : 1.0))</c>.
    /// </summary>
    public static int ComputeHumanEffectiveMaxHp(
        BalanceDatabase db,
        GameState game,
        HeroRuntimeState hero,
        CombatState? combat = null,
        CombatantState? combatant = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(hero);

        StatBlock baseStats = ComputeBaseStats(db, game, hero);
        EquipmentStatSummary equip = ComputeEquipmentSummary(db, game.Party, hero.HeroId);
        MealBuffSpec meal = GetActiveMealBuffs(db, game, combat);

        CombatantState? resolvedCombatant = combatant ?? (combat is not null ? FindHeroCombatant(combat, hero.HeroId) : null);
        bool isKael = string.Equals(hero.HeroId, KaelHeroId, StringComparison.Ordinal);
        bool hasDrained = hero.HasDrained
            || (resolvedCombatant?.HasStatus(StatusId.StatusDrained) == true)
            || (isKael && combat?.Dragon.IsDrained == true);

        int exhaustion = Math.Clamp(hero.ExhaustionStacks, 0, 3);
        double rawMaxHp = (baseStats.Hp + equip.StatBonuses.Hp)
            * meal.MaxHpMult
            * meal.AllStatsMult
            * (1.0 - 0.10 * exhaustion)
            * (hasDrained ? 0.85 : 1.00);

        return Math.Max(1, (int)Math.Floor(rawMaxHp));
    }

    /// <summary>
    /// Computes Dragon MaxHP from Kael's human EffectiveMaxHP and resolved Dragon HP multiplier (§5.1).
    /// </summary>
    public static int ComputeDragonMaxHp(int humanEffectiveMaxHp, double dragonHpMult)
    {
        return Math.Max(1, (int)Math.Round(Math.Max(1, humanEffectiveMaxHp) * dragonHpMult, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Computes Dragon current HP on Transform Entry, preserving Kael's current HP percentage (§5.1).
    /// </summary>
    public static int ComputeDragonEntryCurrentHp(int humanCurrentHp, double dragonHpMult, int dragonMaxHp)
    {
        int clampedMax = Math.Max(1, dragonMaxHp);
        int scaled = (int)Math.Round(Math.Max(0, humanCurrentHp) * dragonHpMult, MidpointRounding.AwayFromZero);
        return Math.Clamp(scaled, 1, clampedMax);
    }

    /// <summary>
    /// Computes a hero's EffectiveMaxHP, applying Dragon HP scaling when Kael is transformed or
    /// when <paramref name="dragonMultOverride"/> is supplied (§2.1, §5.1).
    /// </summary>
    public static int ComputeEffectiveMaxHp(
        BalanceDatabase db,
        GameState game,
        HeroRuntimeState hero,
        CombatState? combat = null,
        CombatantState? combatant = null,
        DragonStatMultipliers? dragonMultOverride = null)
    {
        int humanMaxHp = ComputeHumanEffectiveMaxHp(db, game, hero, combat, combatant);
        DragonStatMultipliers? dragonMults = ResolveActiveDragonMultipliers(hero, combat, combatant, dragonMultOverride);
        return dragonMults is not null
            ? ComputeDragonMaxHp(humanMaxHp, dragonMults.Hp)
            : humanMaxHp;
    }

    /// <summary>
    /// Computes a hero's EffectiveMaxAP (§2.1, §9.2).
    /// </summary>
    public static int ComputeEffectiveMaxAp(
        BalanceDatabase db,
        GameState game,
        HeroRuntimeState hero,
        CombatState? combat = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(hero);

        StatBlock baseStats = ComputeBaseStats(db, game, hero);
        EquipmentStatSummary equip = ComputeEquipmentSummary(db, game.Party, hero.HeroId);
        MealBuffSpec meal = GetActiveMealBuffs(db, game, combat);

        return Math.Max(1, (int)Math.Floor((baseStats.Ap + equip.StatBonuses.Ap) * meal.AllStatsMult));
    }

    /// <summary>
    /// Computes a hero's weight-adjusted Effective Agility (<c>EffAGL &gt;= 1</c>) including Dragon,
    /// Meal, Formation (including <c>formation_relay</c> Slot-0 inheritance), and Status modifiers (§2.1, §2.3).
    /// </summary>
    public static int ComputeEffectiveAgl(
        BalanceDatabase db,
        GameState game,
        HeroRuntimeState hero,
        CombatState? combat = null,
        CombatantState? combatant = null,
        DragonStatMultipliers? dragonMultOverride = null,
        bool includeFormation = true,
        bool includeRelayInheritance = true)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(hero);

        HeroCombatStatSnapshot snapshot = ComputeCombatSnapshot(
            db,
            game,
            hero,
            combat,
            combatant,
            dragonMultOverride,
            includeFormation,
            includeRelayInheritance);
        return snapshot.EffectiveAgl;
    }

    /// <summary>
    /// Computes a hero's full effective integer <see cref="StatBlock"/> (HP, AP, PWR, DEF, INT, MDEF, AGL, LCK).
    /// </summary>
    public static StatBlock ComputeEffectiveStats(
        BalanceDatabase db,
        GameState game,
        HeroRuntimeState hero,
        CombatState? combat = null,
        CombatantState? combatant = null,
        DragonStatMultipliers? dragonMultOverride = null,
        bool includeFormation = true,
        bool includeRelayInheritance = true)
    {
        return ComputeCombatSnapshot(
            db,
            game,
            hero,
            combat,
            combatant,
            dragonMultOverride,
            includeFormation,
            includeRelayInheritance).EffectiveStats;
    }

    /// <summary>
    /// Computes the full exact combat stat snapshot (preserving <c>double</c> precision for §3.2 damage math
    /// alongside integer <see cref="StatBlock"/> fields).
    /// </summary>
    public static HeroCombatStatSnapshot ComputeCombatSnapshot(
        BalanceDatabase db,
        GameState game,
        HeroRuntimeState hero,
        CombatState? combat = null,
        CombatantState? combatant = null,
        DragonStatMultipliers? dragonMultOverride = null,
        bool includeFormation = true,
        bool includeRelayInheritance = true)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(hero);

        HeroDefinition def = GetHeroDefinition(db, hero.HeroId);
        StatBlock baseStats = ComputeBaseStats(db, game, hero);
        EquipmentStatSummary equip = ComputeEquipmentSummary(db, game.Party, hero.HeroId);
        MealBuffSpec meal = GetActiveMealBuffs(db, game, combat);
        CombatantState? resolvedCombatant = combatant ?? (combat is not null ? FindHeroCombatant(combat, hero.HeroId) : null);

        DragonStatMultipliers? dragonMults = ResolveActiveDragonMultipliers(hero, combat, resolvedCombatant, dragonMultOverride);
        bool isDragonScaled = dragonMults is not null;
        DragonStatMultipliers d = dragonMults ?? DragonStatMultipliers.Identity;

        (FormationType formation, int slotIndex, bool isFrontRow) = ResolveFormationSlot(game, hero, combat, resolvedCombatant);
        FormationStatMultipliers formMults = includeFormation
            ? GetFormationMultipliers(formation, slotIndex, isFrontRow)
            : FormationStatMultipliers.Identity;

        int humanMaxHp = ComputeHumanEffectiveMaxHp(db, game, hero, combat, resolvedCombatant);
        int effectiveMaxHp = isDragonScaled ? ComputeDragonMaxHp(humanMaxHp, d.Hp) : humanMaxHp;
        int effectiveMaxAp = Math.Max(1, (int)Math.Floor((baseStats.Ap + equip.StatBonuses.Ap) * meal.AllStatsMult));

        bool hasSureEyeForge = HasMentorCreed(db, hero, CanonicalCreedIds.SureEyeForge);
        int effectiveWeight = Math.Max(0, equip.RawWeight + (hasSureEyeForge ? SureEyeForgeWeightDelta : 0));
        int weightPenalty = (int)Math.Floor(effectiveWeight * 0.50);

        double statusPwr = GetStatusPwrMultiplier(resolvedCombatant);
        double statusDef = GetStatusDefMultiplier(resolvedCombatant);
        double statusInt = GetStatusIntMultiplier(resolvedCombatant);
        double statusMdef = GetStatusMdefMultiplier(resolvedCombatant);
        double statusAgl = GetStatusAglMultiplier(resolvedCombatant);

        double effPwr = Math.Max(1.0, (baseStats.Pwr + equip.StatBonuses.Pwr) * d.Pwr * meal.AllStatsMult * formMults.Pwr * statusPwr);
        double effDef = Math.Max(1.0, (baseStats.Def + equip.StatBonuses.Def) * d.Def * meal.AllStatsMult * formMults.Def * statusDef);
        double effInt = Math.Max(1.0, (baseStats.Int + equip.StatBonuses.Int) * d.Int * meal.AllStatsMult * formMults.Int * statusInt);
        double effMdef = Math.Max(1.0, (baseStats.Mdef + equip.StatBonuses.Mdef) * d.Mdef * meal.AllStatsMult * formMults.Mdef * statusMdef);

        double rawAgl = (baseStats.Agl + equip.StatBonuses.Agl - weightPenalty)
            * d.Agl
            * meal.AllStatsMult
            * formMults.Agl
            * statusAgl;
        int effAgl = Math.Max(1, (int)Math.Floor(rawAgl));

        if (includeFormation && includeRelayInheritance && isFrontRow && formation == FormationType.Relay && slotIndex is 1 or 2)
        {
            effAgl = ApplyRelaySlotZeroInheritance(db, game, combat, effAgl);
        }

        int effLck = Math.Max(1, (int)Math.Floor((baseStats.Lck + equip.StatBonuses.Lck) * meal.AllStatsMult));

        double hybridCounterMult = 1.0;
        if (isDragonScaled && combat is not null && combat.Dragon.IsActive && !string.IsNullOrWhiteSpace(combat.Dragon.BondPartnerId)
            && db.AllyHybridsByPartnerHeroId.TryGetValue(combat.Dragon.BondPartnerId, out AllyHybridDefinition? activeHybrid))
        {
            hybridCounterMult = activeHybrid.CounterRateMult;
        }

        double bastionBonus = resolvedCombatant?.HasStatus(StatusId.BuffBastionCounter) == true ? 1.0 : 0.0;
        double effectiveCounterRate = Math.Clamp(def.BaseCounterRate * formMults.Counter * hybridCounterMult + bastionBonus, 0.0, 1.0);
        double effectiveBackRowCpRate = Math.Min(MaxBackRowCpRate, def.BackRowCpRate + equip.BackRowCpBonus + meal.BackRowCpBonus);

        var statBlock = new StatBlock
        {
            Hp = effectiveMaxHp,
            Ap = effectiveMaxAp,
            Pwr = Math.Max(1, (int)Math.Round(effPwr, MidpointRounding.AwayFromZero)),
            Def = Math.Max(1, (int)Math.Round(effDef, MidpointRounding.AwayFromZero)),
            Int = Math.Max(1, (int)Math.Round(effInt, MidpointRounding.AwayFromZero)),
            Mdef = Math.Max(1, (int)Math.Round(effMdef, MidpointRounding.AwayFromZero)),
            Agl = effAgl,
            Lck = effLck
        };

        return new HeroCombatStatSnapshot
        {
            HeroId = hero.HeroId,
            BaseStats = baseStats,
            EquipmentBonuses = equip.StatBonuses,
            HumanEffectiveMaxHp = humanMaxHp,
            EffectiveMaxHp = effectiveMaxHp,
            EffectiveMaxAp = effectiveMaxAp,
            EffectiveWeight = effectiveWeight,
            WeightPenalty = weightPenalty,
            EffectivePwr = effPwr,
            EffectiveDef = effDef,
            EffectiveInt = effInt,
            EffectiveMdef = effMdef,
            EffectiveAgl = effAgl,
            EffectiveLck = effLck,
            EffectiveStats = statBlock,
            BaseCounterRate = def.BaseCounterRate,
            EffectiveCounterRate = effectiveCounterRate,
            EffectiveBackRowCpRate = effectiveBackRowCpRate,
            EquipmentBonusCrit = equip.BonusCrit,
            AccuracyBonus = hasSureEyeForge ? SureEyeForgeAccuracyBonus : 0.0,
            EquipmentComboDmgBonus = equip.ComboDmgBonus,
            EquipmentStrainGainMult = equip.StrainGainMult,
            MealAllStatsMult = meal.AllStatsMult,
            MealMaxHpMult = meal.MaxHpMult,
            MealStrainGainMult = meal.StrainGainMult,
            IsDragonScaled = isDragonScaled
        };
    }

    /// <summary>
    /// Returns the hero's immutable base physical Counter Attack rate from <c>data/heroes.json</c> (§6.1).
    /// </summary>
    public static double ComputeBaseCounterRate(BalanceDatabase db, string heroId)
    {
        ArgumentNullException.ThrowIfNull(db);
        return GetHeroDefinition(db, heroId).BaseCounterRate;
    }

    /// <summary>
    /// Computes a hero's effective physical Counter Attack rate clamped to <c>[0.0, 1.0]</c> (§2.3):
    /// <c>Clamp(BaseCounterRate * formCounterMult * hybridCounterMult + (HasBastionCounter ? 1.0 : 0.0), 0.0, 1.0)</c>.
    /// </summary>
    public static double ComputeEffectiveCounterRate(
        BalanceDatabase db,
        GameState game,
        HeroRuntimeState hero,
        CombatState? combat = null,
        CombatantState? combatant = null)
    {
        return ComputeCombatSnapshot(db, game, hero, combat, combatant).EffectiveCounterRate;
    }

    /// <summary>
    /// Computes a hero's effective Back-Row Concentration (<c>CP</c>) AP regen rate capped at <c>0.35</c> (§2.2).
    /// </summary>
    public static double ComputeEffectiveBackRowCpRate(
        BalanceDatabase db,
        GameState game,
        HeroRuntimeState hero,
        CombatState? combat = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(hero);

        HeroDefinition def = GetHeroDefinition(db, hero.HeroId);
        EquipmentStatSummary equip = ComputeEquipmentSummary(db, game.Party, hero.HeroId);
        MealBuffSpec meal = GetActiveMealBuffs(db, game, combat);
        return Math.Min(MaxBackRowCpRate, def.BackRowCpRate + equip.BackRowCpBonus + meal.BackRowCpBonus);
    }

    /// <summary>
    /// Computes the locked blended Dragon Breath factor (§3.2): <c>0.60 * maxHp + 0.40 * currHp</c>.
    /// </summary>
    public static double ComputeBreathFactor(int maxHp, int currHp)
    {
        return 0.60 * Math.Max(0, maxHp) + 0.40 * Math.Max(0, currHp);
    }

    /// <summary>
    /// Computes the effective Dragon Breath coefficient (§3.2):
    /// <c>skillBreathCoeff + (isOverburnShockwave ? 0.0 : breathCoeffBonus)</c>.
    /// </summary>
    public static double ComputeEffectiveBreathCoeff(
        double skillBreathCoeff,
        double breathCoeffBonus = 0.0,
        bool isOverburnShockwave = false)
    {
        return skillBreathCoeff + (isOverburnShockwave ? 0.0 : breathCoeffBonus);
    }

    /// <summary>
    /// Computes raw blended Dragon Breath core damage before combat multipliers (§3.2):
    /// <c>Max(breathFactor * effBreathCoeff * 0.40, breathFactor * effBreathCoeff - Max(1.0, targetEffMdef) * 0.45)</c>.
    /// </summary>
    public static double ComputeBreathRawCore(
        int maxHp,
        int currHp,
        double skillBreathCoeff,
        double breathCoeffBonus,
        double targetEffMdef,
        bool isOverburnShockwave = false)
    {
        double breathFactor = ComputeBreathFactor(maxHp, currHp);
        double effBreathCoeff = ComputeEffectiveBreathCoeff(skillBreathCoeff, breathCoeffBonus, isOverburnShockwave);
        double scaled = breathFactor * effBreathCoeff;
        double effMdef = Math.Max(1.0, targetEffMdef);
        return Math.Max(scaled * 0.40, scaled - effMdef * 0.45);
    }

    /// <summary>
    /// Builds a hero's baseline human elemental affinity dictionary (incorporating any active Campfire Meal resistance).
    /// </summary>
    public static Dictionary<ElementType, ElementAffinity> BuildHumanElementAffinities(
        BalanceDatabase db,
        GameState game,
        CombatState? combat = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);

        var affinities = new Dictionary<ElementType, ElementAffinity>();
        MealBuffSpec meal = GetActiveMealBuffs(db, game, combat);
        if (meal.ResistElement.HasValue)
        {
            affinities[meal.ResistElement.Value] = ElementAffinity.Resist;
        }

        return affinities;
    }

    /// <summary>
    /// Finds a hero's live <see cref="CombatantState"/> within <see cref="CombatState.Heroes"/> by ID or DefinitionId.
    /// </summary>
    public static CombatantState? FindHeroCombatant(CombatState combat, string heroId)
    {
        ArgumentNullException.ThrowIfNull(combat);

        if (string.IsNullOrWhiteSpace(heroId))
        {
            return null;
        }

        for (int i = 0; i < combat.Heroes.Count; i++)
        {
            CombatantState c = combat.Heroes[i];
            if (c.IsPlayer && (string.Equals(c.Id, heroId, StringComparison.Ordinal)
                || string.Equals(c.DefinitionId, heroId, StringComparison.Ordinal)))
            {
                return c;
            }
        }

        return null;
    }

    private static HeroDefinition GetHeroDefinition(BalanceDatabase db, string heroId)
    {
        if (db.Heroes.TryGetValue(heroId, out HeroDefinition? def))
        {
            return def;
        }

        throw new KeyNotFoundException($"Hero definition '{heroId}' was not found in BalanceDatabase.");
    }

    private static void AccumulateItem(
        BalanceDatabase db,
        string? itemId,
        ref StatBlock bonuses,
        ref int rawWeight,
        ref double bonusCrit,
        ref double cpBonus,
        ref double comboBonus,
        ref double strainGainMult)
    {
        if (string.IsNullOrWhiteSpace(itemId) || !db.Equipment.TryGetValue(itemId, out EquipmentDefinition? eq))
        {
            return;
        }

        bonuses += eq.StatBonuses;
        rawWeight += eq.Weight;
        bonusCrit += eq.BonusCrit;
        cpBonus += eq.BackRowCpBonus;
        comboBonus += eq.ComboDmgBonus;
        strainGainMult *= eq.StrainGainMult;
    }

    private static DragonStatMultipliers? ResolveActiveDragonMultipliers(
        HeroRuntimeState hero,
        CombatState? combat,
        CombatantState? combatant,
        DragonStatMultipliers? dragonMultOverride)
    {
        if (dragonMultOverride is not null)
        {
            return dragonMultOverride;
        }

        if (combat is null || !combat.Dragon.IsActive)
        {
            return null;
        }

        bool isDragonCombatant = combatant?.IsDragon == true
            || string.Equals(hero.HeroId, KaelHeroId, StringComparison.Ordinal);
        return isDragonCombatant ? combat.Dragon.ResolvedMultipliers : null;
    }

    private static (FormationType Formation, int SlotIndex, bool IsFrontRow) ResolveFormationSlot(
        GameState game,
        HeroRuntimeState hero,
        CombatState? combat,
        CombatantState? combatant)
    {
        if (combat is not null && combatant is not null)
        {
            return (combat.ActiveFormation, combatant.SlotIndex, combatant.IsFrontRow);
        }

        FormationType formation = combat?.ActiveFormation ?? game.Party.ActiveFormation;
        int heroIdx = -1;
        for (int i = 0; i < game.Party.Heroes.Count; i++)
        {
            if (string.Equals(game.Party.Heroes[i].HeroId, hero.HeroId, StringComparison.Ordinal))
            {
                heroIdx = i;
                break;
            }
        }

        if (heroIdx >= 0)
        {
            for (int slot = 0; slot < game.Party.FrontIndices.Length; slot++)
            {
                if (game.Party.FrontIndices[slot] == heroIdx)
                {
                    return (formation, slot, true);
                }
            }

            for (int backSlot = 0; backSlot < game.Party.BackIndices.Length; backSlot++)
            {
                if (game.Party.BackIndices[backSlot] == heroIdx)
                {
                    return (formation, 3 + backSlot, false);
                }
            }
        }

        return (formation, 0, false);
    }

    private static int ApplyRelaySlotZeroInheritance(
        BalanceDatabase db,
        GameState game,
        CombatState? combat,
        int ownEffAgl)
    {
        if (combat is not null)
        {
            CombatantState? slotZero = null;
            for (int i = 0; i < combat.Heroes.Count; i++)
            {
                CombatantState c = combat.Heroes[i];
                if (c.IsPlayer && c.SlotIndex == 0)
                {
                    slotZero = c;
                    break;
                }
            }

            if (slotZero is null || !slotZero.IsAlive || slotZero.IsMerged)
            {
                return ownEffAgl;
            }

            HeroRuntimeState? s0Hero = game.Party.GetHero(slotZero.DefinitionId) ?? game.Party.GetHero(slotZero.Id);
            if (s0Hero is null)
            {
                return ownEffAgl;
            }

            int s0EffAgl = ComputeCombatSnapshot(
                db,
                game,
                s0Hero,
                combat,
                slotZero,
                dragonMultOverride: null,
                includeFormation: true,
                includeRelayInheritance: false).EffectiveAgl;
            return Math.Max(ownEffAgl, s0EffAgl);
        }

        if (game.Party.FrontIndices.Length > 0)
        {
            int s0Index = game.Party.FrontIndices[0];
            if (s0Index >= 0 && s0Index < game.Party.Heroes.Count)
            {
                HeroRuntimeState s0Hero = game.Party.Heroes[s0Index];
                if (s0Hero.CurrentHp > 0)
                {
                    int s0EffAgl = ComputeCombatSnapshot(
                        db,
                        game,
                        s0Hero,
                        combat: null,
                        combatant: null,
                        dragonMultOverride: null,
                        includeFormation: true,
                        includeRelayInheritance: false).EffectiveAgl;
                    return Math.Max(ownEffAgl, s0EffAgl);
                }
            }
        }

        return ownEffAgl;
    }
}
