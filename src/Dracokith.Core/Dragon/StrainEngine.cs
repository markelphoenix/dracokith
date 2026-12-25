using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Dracokith.Core.Rng;

namespace Dracokith.Core.Dragon;

/// <summary>
/// Categorizes the origin of a Strain increase so the exact Catalyst multiplier applies (§5.1).
/// </summary>
public enum StrainGainSource
{
    TransformEntry,
    DragonTurnStart,
    DragonSkill,
    StarvedUpkeep,
    HumanSkill,
    Raw
}

/// <summary>
/// Per-enemy damage outcome from the automatic 100% Overburn Shockwave (§5.1).
/// </summary>
public sealed record OverburnTargetHit(
    string EnemyId,
    string EnemyName,
    int Damage,
    int RemainingHp,
    bool WasDefeated,
    bool WasWardBlocked);

/// <summary>
/// Full outcome of hitting 100% Dragon Strain Overburn Backlash (or Ironbound Collapse) (§1.4, §5.1).
/// </summary>
public sealed record OverburnResult
{
    public bool Triggered { get; init; }
    public bool IsIronboundCollapse { get; init; }
    public int ShockwaveTotalDamage { get; init; }
    public IReadOnlyList<OverburnTargetHit> ShockwaveHits { get; init; } = [];
    public RevertResult? RevertResult { get; init; }
    public int ResultingBattleStrain { get; init; }
    public int ResultingDelveStrain { get; init; }
    public bool AppliedDrained { get; init; }
}

/// <summary>
/// Outcome of adding Strain to <see cref="CombatState.ActiveStrain"/> (§5.1).
/// </summary>
public sealed record StrainChangeResult
{
    public int StrainBefore { get; init; }
    public int StrainAfter { get; init; }
    public int RawBaseDelta { get; init; }
    public int ActualDelta { get; init; }
    public StrainBand BandBefore { get; init; }
    public StrainBand BandAfter { get; init; }
    public bool CappedByHumanForm { get; init; }
    public bool TriggeredOverburn { get; init; }
    public OverburnResult? OverburnResult { get; init; }
}

/// <summary>
/// Outcome of evaluating the 80–99% Feral Brink control check (§5.1).
/// </summary>
public sealed record FeralCheckResult
{
    public bool WasChecked { get; init; }
    public bool AutoPassed { get; init; }
    public string? AutoPassReason { get; init; }
    public double FeralProbability { get; init; }
    public double RollValue { get; init; }
    public bool WentFeral { get; init; }
    public string? ForcedSkillId { get; init; }
    public string? ForcedTargetEnemyId { get; init; }
    public int ForcedTargetEnemyIndex { get; init; } = -1;
}

/// <summary>
/// Outcome of Kael's Phase 2 individual Dragon turn-start hook (§4.1, §5.1):
/// AP upkeep / Starved Upkeep / 0 AP auto-Revert -&gt; Turn Strain -&gt; Overburn -&gt; Feral Check.
/// </summary>
public sealed record DragonTurnStartResult
{
    public bool WasDragonActive { get; init; }
    public bool IsStillDragon { get; init; }
    public int ApUpkeepPaid { get; init; }
    public bool StarvedUpkeep { get; init; }
    public bool AutoRevertedZeroAp { get; init; }
    public RevertResult? AutoRevertResult { get; init; }
    public StrainChangeResult? StarvedUpkeepStrainResult { get; init; }
    public StrainChangeResult? TurnStrainResult { get; init; }
    public bool TriggeredOverburn { get; init; }
    public OverburnResult? OverburnResult { get; init; }
    public FeralCheckResult? FeralCheckResult { get; init; }
    public bool CanActNormally { get; init; }
}

/// <summary>
/// Pure deterministic Per-Delve Recoverable Strain, Feral Brink, and Overburn Backlash engine
/// implementing §1.4, §3.2, §3.4, §4.1, and §5.1.
/// </summary>
public static class StrainEngine
{
    public const int OverburnThreshold = 100;
    public const int DefaultHumanStrainCap = 95;

    /// <summary>
    /// Maps a Strain value in <c>[0..100]</c> to its canonical <see cref="StrainBand"/> (§5.1).
    /// </summary>
    public static StrainBand GetBand(int strain, StrainRulesDefinition? rules = null)
    {
        int overdriveMin = rules?.OverdriveMin ?? 50;
        int feralMin = rules?.FeralMin ?? 80;

        if (strain >= OverburnThreshold)
        {
            return StrainBand.OverburnBacklash;
        }

        if (strain >= feralMin)
        {
            return StrainBand.FeralBrink;
        }

        if (strain >= overdriveMin)
        {
            return StrainBand.ResonantOverdrive;
        }

        return StrainBand.Harmonic;
    }

    /// <summary>
    /// Dragon offense multiplier by Strain band (§3.2, §5.1):
    /// Harmonic (0–49) = 1.00, Resonant Overdrive (50–79) = 1.20, Feral Brink (80–99) = 1.35.
    /// </summary>
    public static double GetDragonOffenseMultiplier(int strain, StrainRulesDefinition? rules = null)
    {
        return GetBand(strain, rules) switch
        {
            StrainBand.FeralBrink or StrainBand.OverburnBacklash => rules?.FeralDmgMult ?? 1.35,
            StrainBand.ResonantOverdrive => rules?.OverdriveDmgMult ?? 1.20,
            _ => 1.00
        };
    }

    /// <summary>
    /// Dragon incoming damage multiplier by Strain band (§3.2, §5.1):
    /// Harmonic (0–49) = 1.00, Resonant Overdrive / Feral Brink (50–99) = 1.15.
    /// </summary>
    public static double GetDragonIncomingDamageMultiplier(int strain, StrainRulesDefinition? rules = null)
    {
        return GetBand(strain, rules) switch
        {
            StrainBand.Harmonic => 1.00,
            _ => rules?.OverdriveIncomingMult ?? 1.15
        };
    }

    /// <summary>
    /// Dragon form ally healing efficacy multiplier (0.65) (§3.2, §5.1).
    /// </summary>
    public static double GetDragonHealEfficacy(StrainRulesDefinition? rules = null) =>
        rules?.DragonHealEfficacy ?? 0.65;

    /// <summary>
    /// Returns true if a Dragon attacker automatically pierces enemy Flat Barriers (80–99% Feral Brink) (§3.2, §5.1).
    /// </summary>
    public static bool DoesDragonPierceFlatBarrier(int strain, bool isDragon, StrainRulesDefinition? rules = null) =>
        isDragon && strain >= (rules?.FeralMin ?? 80);

    /// <summary>
    /// Computes Feral Check trigger probability in Feral Brink (§5.1):
    /// <c>0.35 + (strain - 80) * 0.02</c> (0.35 at 80 up to 0.73 at 99; 0.0 outside 80..99).
    /// </summary>
    public static double GetFeralCheckProbability(int strain, StrainRulesDefinition? rules = null)
    {
        int feralMin = rules?.FeralMin ?? 80;
        if (strain < feralMin || strain >= OverburnThreshold)
        {
            return 0.0;
        }

        double baseChance = rules?.FeralBaseChance ?? 0.35;
        double perPoint = rules?.FeralPerPointChance ?? 0.02;
        return Math.Clamp(baseChance + (strain - feralMin) * perPoint, 0.0, 1.0);
    }

    /// <summary>
    /// Computes the rounded Strain delta after Catalyst, Campfire Meal, Kael Equipment, and Difficulty multipliers (§5.1).
    /// Defaults all Catalyst multipliers to 1.0 when human or unslotted.
    /// </summary>
    public static int ComputeScaledStrainGain(
        BalanceDatabase db,
        GameState game,
        CombatState combat,
        int baseGain,
        StrainGainSource source,
        CatalystDefinition? catalystOverride = null,
        bool assumeDragonForm = false)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);

        if (baseGain <= 0)
        {
            return 0;
        }

        if (source == StrainGainSource.Raw)
        {
            return baseGain;
        }

        bool isDragon = assumeDragonForm || combat.Dragon.IsActive;
        CatalystDefinition? catalyst = isDragon
            ? (catalystOverride ?? AspectLoomEngine.GetActiveCatalyst(db, combat))
            : null;

        double catalystMult = (isDragon && catalyst is not null)
            ? source switch
            {
                StrainGainSource.TransformEntry => catalyst.EntryStrainMult,
                StrainGainSource.DragonTurnStart => catalyst.TurnStrainMult,
                StrainGainSource.DragonSkill => catalyst.SkillStrainMult,
                _ => 1.0
            }
            : 1.0;

        MealBuffSpec meal = HeroStatCalculator.GetActiveMealBuffs(db, game, combat);
        EquipmentStatSummary kaelEquip = HeroStatCalculator.ComputeEquipmentSummary(db, game.Party, HeroStatCalculator.KaelHeroId);
        DifficultyPresetDefinition preset = db.GetDifficultyPreset(combat.DifficultyPreset);

        double scaled = baseGain * catalystMult * meal.StrainGainMult * kaelEquip.StrainGainMult * preset.StrainGainMult;
        return Math.Max(0, (int)Math.Round(scaled, MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// Adds Strain to <see cref="CombatState.ActiveStrain"/> honoring human cap (95, never Overburns in human form),
    /// default 1.0 Catalyst multipliers when human/unslotted, Meal/Equipment/Difficulty multipliers, and
    /// immediate Dragon Overburn at 100 (§5.1).
    /// </summary>
    public static StrainChangeResult AddStrain(
        BalanceDatabase db,
        GameState game,
        CombatState combat,
        int baseGain,
        StrainGainSource source,
        IDeterministicRng rng)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);
        ArgumentNullException.ThrowIfNull(rng);

        int before = combat.ActiveStrain;
        StrainBand bandBefore = GetBand(before, db.StrainRules);

        if (baseGain <= 0)
        {
            return new StrainChangeResult
            {
                StrainBefore = before,
                StrainAfter = before,
                RawBaseDelta = baseGain,
                ActualDelta = 0,
                BandBefore = bandBefore,
                BandAfter = bandBefore
            };
        }

        int scaledGain = ComputeScaledStrainGain(db, game, combat, baseGain, source);
        bool isDragon = combat.Dragon.IsActive;

        int after;
        bool cappedByHuman = false;
        if (isDragon)
        {
            after = Math.Clamp(before + scaledGain, 0, OverburnThreshold);
        }
        else
        {
            int humanCap = db.StrainRules.MaxCarryover;
            if (before >= humanCap)
            {
                after = before;
                cappedByHuman = scaledGain > 0;
            }
            else
            {
                int uncapped = before + scaledGain;
                cappedByHuman = uncapped > humanCap;
                after = Math.Min(humanCap, uncapped);
            }
        }

        combat.ActiveStrain = after;
        int actualDelta = after - before;

        if (actualDelta != 0)
        {
            game.Telemetry.Record(new TelemetryEvent
            {
                RoundNumber = combat.RoundNumber,
                Phase = combat.Phase,
                EventType = TelemetryEventType.StrainChange,
                ActorId = HeroStatCalculator.KaelHeroId,
                Value = actualDelta,
                StrainBefore = before,
                StrainAfter = after,
                Summary = $"Battle Strain +{actualDelta} ({before}% -> {after}%, {source})."
            });
        }

        OverburnResult? overburnResult = null;
        if (isDragon && after >= OverburnThreshold)
        {
            overburnResult = TriggerOverburn(db, game, combat, rng);
        }

        int finalStrain = combat.ActiveStrain;
        return new StrainChangeResult
        {
            StrainBefore = before,
            StrainAfter = finalStrain,
            RawBaseDelta = baseGain,
            ActualDelta = actualDelta,
            BandBefore = bandBefore,
            BandAfter = GetBand(finalStrain, db.StrainRules),
            CappedByHumanForm = cappedByHuman,
            TriggeredOverburn = overburnResult?.Triggered == true,
            OverburnResult = overburnResult
        };
    }

    /// <summary>
    /// Executes Kael's individual Phase 2 Dragon turn-start lifecycle hook (strictly after Phase 1 Reserve Vent) (§4.1, §5.1):
    /// (1) AP upkeep / Starved Upkeep (+10 Strain) / 0 AP free voluntary Revert -&gt;
    /// (2) Turn Strain gain -&gt;
    /// (3) Immediate Overburn check (&gt;= 100) -&gt;
    /// (4) Feral Check (80–99 unless <c>catalyst_anchor</c> or <c>status_tethered</c>).
    /// </summary>
    public static DragonTurnStartResult ApplyDragonTurnStart(
        BalanceDatabase db,
        GameState game,
        CombatState combat,
        IDeterministicRng rng,
        bool forceAutoPassFeral = false)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);
        ArgumentNullException.ThrowIfNull(rng);

        CombatantState? kael = HeroStatCalculator.FindHeroCombatant(combat, HeroStatCalculator.KaelHeroId);
        if (!combat.Dragon.IsActive || kael is null || !kael.IsAlive)
        {
            return new DragonTurnStartResult
            {
                WasDragonActive = false,
                IsStillDragon = combat.Dragon.IsActive,
                CanActNormally = kael?.IsAlive == true
            };
        }

        combat.Dragon.TurnsActive++;

        // Step 1: AP upkeep / Starved Upkeep / 0 AP free voluntary Revert.
        int upkeepAp = AspectLoomEngine.ComputeTurnUpkeepAp(db, game, combat, combat.Dragon.SlotCount);
        int apPaid = 0;
        bool starvedUpkeep = false;
        StrainChangeResult? starvedStrainResult = null;

        if (kael.CurrentAp <= 0)
        {
            RevertResult autoRevert = AspectLoomEngine.Revert(db, game, combat, applyDefensiveStance: true);
            return new DragonTurnStartResult
            {
                WasDragonActive = true,
                IsStillDragon = false,
                ApUpkeepPaid = 0,
                AutoRevertedZeroAp = true,
                AutoRevertResult = autoRevert,
                CanActNormally = true
            };
        }

        if (kael.CurrentAp >= upkeepAp)
        {
            kael.CurrentAp -= upkeepAp;
            apPaid = upkeepAp;
        }
        else
        {
            apPaid = kael.CurrentAp;
            kael.CurrentAp = 0;
            starvedUpkeep = true;

            starvedStrainResult = AddStrain(
                db,
                game,
                combat,
                db.StrainRules.StarvedUpkeepGain,
                StrainGainSource.StarvedUpkeep,
                rng);

            if (starvedStrainResult.TriggeredOverburn)
            {
                return new DragonTurnStartResult
                {
                    WasDragonActive = true,
                    IsStillDragon = combat.Dragon.IsActive,
                    ApUpkeepPaid = apPaid,
                    StarvedUpkeep = true,
                    StarvedUpkeepStrainResult = starvedStrainResult,
                    TriggeredOverburn = true,
                    OverburnResult = starvedStrainResult.OverburnResult,
                    CanActNormally = false
                };
            }
        }

        // Step 2 & 3: Subsequent Dragon Turn Start Strain gain + Immediate Overburn check.
        CatalystDefinition? catalyst = AspectLoomEngine.GetActiveCatalyst(db, combat);
        int baseTurnGain = db.StrainRules.TurnGain + (catalyst?.TurnStrainDelta ?? 0);
        StrainChangeResult turnStrainResult = AddStrain(
            db,
            game,
            combat,
            baseTurnGain,
            StrainGainSource.DragonTurnStart,
            rng);

        if (turnStrainResult.TriggeredOverburn)
        {
            return new DragonTurnStartResult
            {
                WasDragonActive = true,
                IsStillDragon = combat.Dragon.IsActive,
                ApUpkeepPaid = apPaid,
                StarvedUpkeep = starvedUpkeep,
                StarvedUpkeepStrainResult = starvedStrainResult,
                TurnStrainResult = turnStrainResult,
                TriggeredOverburn = true,
                OverburnResult = turnStrainResult.OverburnResult,
                CanActNormally = false
            };
        }

        // Step 4: Feral Check if in Feral Brink (80..99).
        FeralCheckResult feralCheck = EvaluateFeralCheck(db, game, combat, rng, forceAutoPassFeral);

        return new DragonTurnStartResult
        {
            WasDragonActive = true,
            IsStillDragon = combat.Dragon.IsActive,
            ApUpkeepPaid = apPaid,
            StarvedUpkeep = starvedUpkeep,
            StarvedUpkeepStrainResult = starvedStrainResult,
            TurnStrainResult = turnStrainResult,
            TriggeredOverburn = false,
            FeralCheckResult = feralCheck,
            CanActNormally = !feralCheck.WentFeral
        };
    }

    /// <summary>
    /// Evaluates the Feral Brink control check (80–99% Strain) (§5.1).
    /// Auto-passes without consuming <c>status_tethered</c> when <c>catalyst_anchor</c>,
    /// <c>status_tethered</c>, or <paramref name="forceAutoPass"/> is active.
    /// On Feral trigger, selects Kael's highest-power Dragon skill and a random living enemy (never allies).
    /// </summary>
    public static FeralCheckResult EvaluateFeralCheck(
        BalanceDatabase db,
        GameState game,
        CombatState combat,
        IDeterministicRng rng,
        bool forceAutoPass = false)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);
        ArgumentNullException.ThrowIfNull(rng);

        if (!combat.Dragon.IsActive || GetBand(combat.ActiveStrain, db.StrainRules) != StrainBand.FeralBrink)
        {
            return new FeralCheckResult { WasChecked = false };
        }

        CombatantState? kael = HeroStatCalculator.FindHeroCombatant(combat, HeroStatCalculator.KaelHeroId);
        CatalystDefinition? catalyst = AspectLoomEngine.GetActiveCatalyst(db, combat);

        if (catalyst?.AutoPassFeral == true)
        {
            return RecordFeralCheck(game, combat, new FeralCheckResult
            {
                WasChecked = true,
                AutoPassed = true,
                AutoPassReason = catalyst.Id,
                FeralProbability = 0.0,
                WentFeral = false
            });
        }

        if (kael?.HasStatus(StatusId.StatusTethered) == true)
        {
            // §3.4: status_tethered is NOT consumed on check; expires at end of round.
            return RecordFeralCheck(game, combat, new FeralCheckResult
            {
                WasChecked = true,
                AutoPassed = true,
                AutoPassReason = CanonicalStatusIds.StatusTethered,
                FeralProbability = 0.0,
                WentFeral = false
            });
        }

        if (forceAutoPass)
        {
            return RecordFeralCheck(game, combat, new FeralCheckResult
            {
                WasChecked = true,
                AutoPassed = true,
                AutoPassReason = "patron_override",
                FeralProbability = 0.0,
                WentFeral = false
            });
        }

        double feralProb = GetFeralCheckProbability(combat.ActiveStrain, db.StrainRules);
        double roll = rng.NextDouble();
        bool wentFeral = roll < feralProb;

        string? forcedSkillId = null;
        string? forcedTargetEnemyId = null;
        int forcedTargetEnemyIndex = -1;

        if (wentFeral)
        {
            forcedSkillId = SelectHighestPowerDragonSkillId(db, combat);

            var aliveEnemyIndices = new List<int>();
            for (int i = 0; i < combat.Enemies.Count; i++)
            {
                if (combat.Enemies[i].IsAlive)
                {
                    aliveEnemyIndices.Add(i);
                }
            }

            if (aliveEnemyIndices.Count > 0)
            {
                int pick = aliveEnemyIndices[rng.NextInt(0, aliveEnemyIndices.Count)];
                forcedTargetEnemyIndex = pick;
                forcedTargetEnemyId = combat.Enemies[pick].Id;
            }
        }

        return RecordFeralCheck(game, combat, new FeralCheckResult
        {
            WasChecked = true,
            AutoPassed = false,
            FeralProbability = feralProb,
            RollValue = roll,
            WentFeral = wentFeral,
            ForcedSkillId = forcedSkillId,
            ForcedTargetEnemyId = forcedTargetEnemyId,
            ForcedTargetEnemyIndex = forcedTargetEnemyIndex
        });
    }

    /// <summary>
    /// Deterministically selects Kael's highest-power offensive Dragon skill for Feral auto-execution (§5.1).
    /// </summary>
    public static string? SelectHighestPowerDragonSkillId(BalanceDatabase db, CombatState combat)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(combat);

        CatalystDefinition? catalyst = AspectLoomEngine.GetActiveCatalyst(db, combat);
        double breathBonus = catalyst?.BreathCoeffBonus ?? 0.0;

        string? bestId = null;
        double bestScore = double.NegativeInfinity;
        int bestStrainGain = int.MinValue;

        for (int i = 0; i < combat.Dragon.ActiveDragonSkillIds.Count; i++)
        {
            string skillId = combat.Dragon.ActiveDragonSkillIds[i];
            if (!db.Skills.TryGetValue(skillId, out SkillDefinition? skill))
            {
                continue;
            }

            if (skill.DamageType is not (DamageCategory.Physical or DamageCategory.Magic or DamageCategory.Breath))
            {
                continue;
            }

            double score = skill.DamageType == DamageCategory.Breath
                ? (skill.BreathCoeff + breathBonus) * 4.0
                : skill.PowerMult;

            bool isBetter = bestId is null
                || score > bestScore + 1e-9
                || (Math.Abs(score - bestScore) <= 1e-9 && skill.StrainGain > bestStrainGain)
                || (Math.Abs(score - bestScore) <= 1e-9 && skill.StrainGain == bestStrainGain
                    && string.Compare(skill.Id, bestId, StringComparison.Ordinal) < 0);

            if (isBetter)
            {
                bestId = skill.Id;
                bestScore = score;
                bestStrainGain = skill.StrainGain;
            }
        }

        return bestId;
    }

    /// <summary>
    /// Triggers 100% Strain Overburn Backlash (§1.4, §5.1):
    /// fires the fixed <c>0.55</c> neutral barrier-piercing Overburn Shockwave against all living enemies,
    /// triggers Ironbound Collapse defeat under <c>difficulty_ironbound</c>, or forces Revert with
    /// <c>status_drained</c> (<c>-15%</c> EffectiveMaxHP, no re-transform) and sets 30% Lingering Strain floor.
    /// </summary>
    public static OverburnResult TriggerOverburn(
        BalanceDatabase db,
        GameState game,
        CombatState combat,
        IDeterministicRng rng)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);
        ArgumentNullException.ThrowIfNull(rng);

        DifficultyPresetDefinition preset = db.GetDifficultyPreset(combat.DifficultyPreset);
        CombatantState? kael = HeroStatCalculator.FindHeroCombatant(combat, HeroStatCalculator.KaelHeroId);
        HeroRuntimeState? kaelHero = game.Party.GetHero(HeroStatCalculator.KaelHeroId);

        int dragonMaxHp = combat.Dragon.DragonMaxHp > 0
            ? combat.Dragon.DragonMaxHp
            : Math.Max(1, kael?.EffectiveMaxHp ?? 1);
        int dragonCurrHp = kael is not null
            ? Math.Clamp(kael.CurrentHp, 0, dragonMaxHp)
            : Math.Clamp(combat.Dragon.DragonCurrentHp, 0, dragonMaxHp);

        double breathCoeff = db.StrainRules.OverburnBreathCoeff; // Fixed 0.55; unmodified by Ascend/Overdrive/Feral.
        var hits = new List<OverburnTargetHit>();
        int totalDamage = 0;

        for (int i = 0; i < combat.Enemies.Count; i++)
        {
            CombatantState enemy = combat.Enemies[i];
            if (!enemy.IsAlive)
            {
                continue;
            }

            double enemyEffMdef = Math.Max(1.0, enemy.Mdef * HeroStatCalculator.GetStatusMdefMultiplier(enemy));
            double rawCore = HeroStatCalculator.ComputeBreathRawCore(
                dragonMaxHp,
                dragonCurrHp,
                breathCoeff,
                breathCoeffBonus: 0.0,
                targetEffMdef: enemyEffMdef,
                isOverburnShockwave: true);

            double disruptedMult = enemy.HasStatus(StatusId.StatusDisrupted) ? 1.25 : 1.00;
            double guardMult = enemy.IsGuarding ? 0.50 : 1.00;
            double barrierPctMult = 1.0 - enemy.ActiveBarrierPct;
            double variance = 0.95 + 0.10 * rng.NextDouble();

            // §3.2 Step 3 & §5.1: Overburn Shockwave is neutral and pierces Flat Barriers,
            // while ActiveBarrierPct >= 1.0 (buff_ward_100) still blocks cleanly to exact 0.
            bool wardBlocked = enemy.ActiveBarrierPct >= 1.0;
            int damage = wardBlocked
                ? 0
                : Math.Max(1, (int)Math.Round(
                    rawCore * disruptedMult * guardMult * barrierPctMult * preset.PlayerDmgMult * variance,
                    MidpointRounding.AwayFromZero));

            enemy.CurrentHp = Math.Max(0, enemy.CurrentHp - damage);
            totalDamage += damage;

            hits.Add(new OverburnTargetHit(
                EnemyId: enemy.Id,
                EnemyName: enemy.DisplayName,
                Damage: damage,
                RemainingHp: enemy.CurrentHp,
                WasDefeated: !enemy.IsAlive,
                WasWardBlocked: wardBlocked));
        }

        if (preset.IronboundOverburnDefeat)
        {
            combat.ActiveStrain = OverburnThreshold;
            combat.Outcome = CombatOutcome.IronboundCollapse;
            combat.Phase = CombatPhase.BattleEnded;
            game.IronboundCollapses++;

            game.Telemetry.Record(new TelemetryEvent
            {
                RoundNumber = combat.RoundNumber,
                Phase = combat.Phase,
                EventType = TelemetryEventType.Overburn,
                ActorId = kael?.Id ?? HeroStatCalculator.KaelHeroId,
                SkillId = "skill_drg_overburn_shockwave",
                Value = totalDamage,
                StrainBefore = OverburnThreshold,
                StrainAfter = OverburnThreshold,
                Summary = $"IRONBOUND COLLAPSE! 100% Overburn Shockwave dealt {totalDamage} total damage; immediate defeat."
            });

            combat.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = combat.RoundNumber,
                Phase = combat.Phase,
                ActorId = kael?.Id ?? HeroStatCalculator.KaelHeroId,
                ActionName = "Ironbound Collapse",
                DamageOrHeal = totalDamage,
                StrainDelta = 0,
                Message = $"100% Dragon Strain triggered Ironbound Collapse (Overburn Shockwave: {totalDamage} total damage)."
            });

            return new OverburnResult
            {
                Triggered = true,
                IsIronboundCollapse = true,
                ShockwaveTotalDamage = totalDamage,
                ShockwaveHits = hits,
                RevertResult = null,
                ResultingBattleStrain = OverburnThreshold,
                ResultingDelveStrain = game.Party.DelveLingeringStrain,
                AppliedDrained = false
            };
        }

        // Story / Normal / Hard: Apply Drained BEFORE forced Revert so -15% MaxHP applies cleanly.
        combat.Dragon.IsDrained = true;
        if (kaelHero is not null)
        {
            kaelHero.HasDrained = true;
        }

        if (kael is not null)
        {
            ApplyPersistentDrainedStatus(kael);
        }

        RevertResult revertResult = AspectLoomEngine.Revert(db, game, combat, applyDefensiveStance: false);

        int lingeringFloor = db.StrainRules.OverburnLingering; // 30%
        combat.ActiveStrain = lingeringFloor;
        combat.ReservedStrain = Math.Min(combat.ReservedStrain, lingeringFloor);
        game.Party.DelveLingeringStrain = lingeringFloor;

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = combat.RoundNumber,
            Phase = combat.Phase,
            EventType = TelemetryEventType.Overburn,
            ActorId = kael?.Id ?? HeroStatCalculator.KaelHeroId,
            SkillId = "skill_drg_overburn_shockwave",
            Value = totalDamage,
            StrainBefore = OverburnThreshold,
            StrainAfter = lingeringFloor,
            Summary = $"Overburn Backlash! Shockwave dealt {totalDamage} total damage; Kael Drained (-15% MaxHP), Strain set to {lingeringFloor}%."
        });

        combat.RoundLog.Add(new CombatLogEntry
        {
            RoundNumber = combat.RoundNumber,
            Phase = combat.Phase,
            ActorId = kael?.Id ?? HeroStatCalculator.KaelHeroId,
            ActionName = "Overburn Shockwave",
            DamageOrHeal = totalDamage,
            StrainDelta = lingeringFloor - OverburnThreshold,
            Message = $"Overburn Backlash dealt {totalDamage} total damage! Kael forced to revert with Drained; Strain settled at {lingeringFloor}%."
        });

        return new OverburnResult
        {
            Triggered = true,
            IsIronboundCollapse = false,
            ShockwaveTotalDamage = totalDamage,
            ShockwaveHits = hits,
            RevertResult = revertResult,
            ResultingBattleStrain = lingeringFloor,
            ResultingDelveStrain = lingeringFloor,
            AppliedDrained = true
        };
    }

    /// <summary>
    /// Initializes <see cref="CombatState.ActiveStrain"/> at battle start from <see cref="PartyState.DelveLingeringStrain"/> (§5.1).
    /// </summary>
    public static int InitializeBattleStrain(
        GameState game,
        CombatState combat,
        int maxCarryover = DefaultHumanStrainCap)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);

        int clamped = Math.Clamp(game.Party.DelveLingeringStrain, 0, Math.Max(0, maxCarryover));
        combat.ActiveStrain = clamped;
        combat.ReservedStrain = 0;
        return clamped;
    }

    /// <summary>
    /// Commits <see cref="CombatState.ActiveStrain"/> to <see cref="PartyState.DelveLingeringStrain"/> capped at 95 (§5.1).
    /// </summary>
    public static int CommitPostBattleDelveStrain(
        GameState game,
        CombatState combat,
        int maxCarryover = DefaultHumanStrainCap)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);

        int committed = Math.Clamp(combat.ActiveStrain, 0, Math.Max(0, maxCarryover));
        game.Party.DelveLingeringStrain = committed;
        combat.ReservedStrain = 0;
        return committed;
    }

    /// <summary>
    /// Auto-reverts Kael out of Dragon Form if still active and commits lingering Delve Strain using database rules (§5.1).
    /// </summary>
    public static int CommitPostBattleDelveStrain(
        BalanceDatabase db,
        GameState game,
        CombatState combat)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(combat);

        if (combat.Dragon.IsActive)
        {
            AspectLoomEngine.Revert(db, game, combat, applyDefensiveStance: false);
        }

        return CommitPostBattleDelveStrain(game, combat, db.StrainRules.MaxCarryover);
    }

    /// <summary>
    /// Purges <see cref="PartyState.DelveLingeringStrain"/> cleanly to 0 (e.g., Campfire Grounding Ritual / Inn Rest) (§5.1).
    /// </summary>
    public static int PurgeDelveStrain(
        GameState game,
        CombatState? combat = null,
        bool clearDrained = false)
    {
        ArgumentNullException.ThrowIfNull(game);

        int previous = game.Party.DelveLingeringStrain;
        game.Party.DelveLingeringStrain = 0;

        if (combat is not null)
        {
            combat.ActiveStrain = 0;
            combat.ReservedStrain = 0;
        }

        if (clearDrained)
        {
            for (int i = 0; i < game.Party.Heroes.Count; i++)
            {
                game.Party.Heroes[i].HasDrained = false;
            }

            if (combat is not null)
            {
                combat.Dragon.IsDrained = false;
                for (int i = 0; i < combat.Heroes.Count; i++)
                {
                    combat.Heroes[i].Statuses.RemoveAll(s => s.StatusId == StatusId.StatusDrained);
                }
            }
        }

        return previous;
    }

    private static void ApplyPersistentDrainedStatus(CombatantState kael)
    {
        for (int i = 0; i < kael.Statuses.Count; i++)
        {
            if (kael.Statuses[i].StatusId == StatusId.StatusDrained)
            {
                kael.Statuses[i].RemainingTurns = -1;
                return;
            }
        }

        kael.Statuses.Add(new ActiveStatusInstance
        {
            StatusId = StatusId.StatusDrained,
            RemainingTurns = -1,
            SourceActorId = kael.Id,
            BarrierPct = 0.0
        });
    }

    private static FeralCheckResult RecordFeralCheck(
        GameState game,
        CombatState combat,
        FeralCheckResult result)
    {
        string summary = result.AutoPassed
            ? $"Feral Check auto-passed ({result.AutoPassReason})."
            : result.WentFeral
                ? $"Feral Brink triggered! ({result.RollValue:F2} < {result.FeralProbability:F2}) -> {result.ForcedSkillId} on {result.ForcedTargetEnemyId}."
                : $"Feral Check passed ({result.RollValue:F2} >= {result.FeralProbability:F2}).";

        game.Telemetry.Record(new TelemetryEvent
        {
            RoundNumber = combat.RoundNumber,
            Phase = combat.Phase,
            EventType = TelemetryEventType.FeralCheck,
            ActorId = HeroStatCalculator.KaelHeroId,
            TargetId = result.ForcedTargetEnemyId,
            SkillId = result.ForcedSkillId,
            Value = result.WentFeral ? 1 : 0,
            StrainBefore = combat.ActiveStrain,
            StrainAfter = combat.ActiveStrain,
            Summary = summary
        });

        if (result.WentFeral)
        {
            combat.RoundLog.Add(new CombatLogEntry
            {
                RoundNumber = combat.RoundNumber,
                Phase = combat.Phase,
                ActorId = HeroStatCalculator.KaelHeroId,
                TargetId = result.ForcedTargetEnemyId,
                ActionName = "Feral Brink",
                DamageOrHeal = 0,
                StrainDelta = 0,
                Message = summary
            });
        }

        return result;
    }
}
