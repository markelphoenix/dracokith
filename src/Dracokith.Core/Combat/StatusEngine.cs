using Dracokith.Core.Models;

namespace Dracokith.Core.Combat;

/// <summary>
/// Aggregate stat and combat multipliers derived from all active statuses on a combatant (§3.4).
/// Opposing buffs and debuffs multiply cleanly (e.g. <c>buff_might 1.25 * debuff_weaken 0.80 = 1.00</c>).
/// </summary>
public sealed record StatusStatMultipliers
{
    public double PwrMult { get; init; } = 1.0;
    public double IntMult { get; init; } = 1.0;
    public double BuffDefMult { get; init; } = 1.0;
    public double RattledDefMult { get; init; } = 1.0;
    public double RevertDefMult { get; init; } = 1.0;
    public double BuffMdefMult { get; init; } = 1.0;
    public double BuffAglMult { get; init; } = 1.0;
    public double StatusAglMult { get; init; } = 1.0;
    public double IncomingDamageMult { get; init; } = 1.0;
    public double AccuracyDelta { get; init; }
    public double ActiveBarrierPct { get; init; }
    public bool IsWardImmune => ActiveBarrierPct >= 1.0;
    public bool SuppressesFeralCheck { get; init; }
    public bool BlocksTransform { get; init; }
    public bool HasBastionCounter { get; init; }

    public double TotalDefMult => BuffDefMult * RattledDefMult * RevertDefMult;
    public double TotalMdefMult => BuffMdefMult * RevertDefMult;
    public double TotalAglMult => BuffAglMult * StatusAglMult;
}

/// <summary>
/// Result of attempting to apply a status or DoT buildup to a combatant.
/// </summary>
public sealed record StatusApplicationResult
{
    public StatusId StatusId { get; init; }
    public bool Applied { get; init; }
    public bool Refreshed { get; init; }
    public bool ProccedFromBuildup { get; init; }
    public int BuildupAfter { get; init; }
    public int ResultingDuration { get; init; }
}

/// <summary>
/// Result of ticking a single active DoT (<c>dot_burn</c> or <c>dot_poison</c>) in Phase 3 (§3.3–§3.4).
/// </summary>
public sealed record DotTickResult(
    string TargetId,
    StatusId StatusId,
    ElementType Element,
    int DamageDealt,
    bool TargetDefeated);

/// <summary>
/// Result of adding Boss Disrupt Meter buildup (§3.3).
/// </summary>
public sealed record DisruptResult
{
    public bool Triggered { get; init; }
    public bool CancelledCharge { get; init; }
    public string? CancelledSkillId { get; init; }
    public int DisruptBefore { get; init; }
    public int DisruptAfter { get; init; }
    public int ThresholdBefore { get; init; }
    public int ThresholdAfter { get; init; }
}

/// <summary>
/// Canonical status, barrier, DoT buildup, cleanse, and Boss Disrupt Meter engine covering all 19 statuses (§3.3–§3.4).
/// Zero blanket boss status immunity; strictly deterministic with zero Godot dependencies.
/// </summary>
public static class StatusEngine
{
    public const int DotBuildupProcThreshold = 100;
    public const int BossDotDamageCap = 120;
    public const int BossDebuffDuration = 2;
    public const int NormalDebuffDuration = 3;
    public const int MaxDisruptThreshold = 150;
    public const int DisruptThresholdIncrement = 25;
    public const int WeakHitDisruptBuildup = 15;

    /// <summary>
    /// Default turn duration for each of the 19 canonical statuses (§3.4).
    /// <c>-1</c> indicates a battle-long penalty cleared only at Campfire/Inn rest (<c>status_drained</c>).
    /// </summary>
    public static int GetDefaultDuration(StatusId statusId, bool targetIsBoss = false) => statusId switch
    {
        StatusId.BuffMight => 3,
        StatusId.BuffAegis => 3,
        StatusId.BuffHaste => 3,
        StatusId.BuffFocus => 3,
        StatusId.BuffWard100 => 1,
        StatusId.BuffBarrier50 => 1,
        StatusId.BuffBarrier35 => 1,
        StatusId.BuffTaunt => 2,
        StatusId.BuffBastionCounter => 2,
        StatusId.StatusTethered => 1,
        StatusId.StatusRattled => 1,
        StatusId.StatusDrained => -1,
        StatusId.StatusDisrupted => 1,
        StatusId.DebuffWeaken => targetIsBoss ? BossDebuffDuration : NormalDebuffDuration,
        StatusId.DebuffSunder => targetIsBoss ? BossDebuffDuration : NormalDebuffDuration,
        StatusId.DebuffSlow => targetIsBoss ? BossDebuffDuration : NormalDebuffDuration,
        StatusId.DebuffBlind => targetIsBoss ? BossDebuffDuration : NormalDebuffDuration,
        StatusId.DotBurn => 3,
        StatusId.DotPoison => 3,
        _ => 1
    };

    public static bool IsStatDebuff(StatusId statusId) => statusId is
        StatusId.DebuffWeaken or
        StatusId.DebuffSunder or
        StatusId.DebuffSlow or
        StatusId.DebuffBlind;

    public static bool IsDoT(StatusId statusId) => statusId is
        StatusId.DotBurn or
        StatusId.DotPoison;

    public static bool IsBarrier(StatusId statusId) => statusId is
        StatusId.BuffWard100 or
        StatusId.BuffBarrier50 or
        StatusId.BuffBarrier35;

    /// <summary>
    /// Resolves effective duration respecting Boss 2-turn stat debuff rule (§3.3),
    /// battle-long <c>status_drained</c>, and Vessira's <c>creed_chain_conductor</c> (+1t on Might/Focus).
    /// </summary>
    public static int ResolveEffectiveDuration(
        StatusId statusId,
        int requestedDuration,
        bool targetIsBoss,
        bool targetIsPlayer,
        bool hasChainConductorCreed = false)
    {
        if (statusId == StatusId.StatusDrained)
        {
            return -1;
        }

        int duration = requestedDuration > 0
            ? requestedDuration
            : GetDefaultDuration(statusId, targetIsBoss);

        if (targetIsBoss && IsStatDebuff(statusId))
        {
            duration = Math.Min(duration, BossDebuffDuration);
        }

        if (hasChainConductorCreed &&
            targetIsPlayer &&
            statusId is StatusId.BuffMight or StatusId.BuffFocus)
        {
            duration += 1;
        }

        return Math.Max(1, duration);
    }

    /// <summary>
    /// Applies a canonical status directly (without DoT buildup gating) using exact §3.4 refresh rules:
    /// identical status IDs never stack multiplicatively; re-applying sets <c>Max(existing, new)</c>.
    /// </summary>
    public static StatusApplicationResult ApplyStatus(
        CombatantState target,
        StatusId statusId,
        int duration = 0,
        string? sourceActorId = null,
        bool hasChainConductorCreed = false)
    {
        ArgumentNullException.ThrowIfNull(target);

        int resolvedDuration = ResolveEffectiveDuration(
            statusId,
            duration,
            target.IsBoss,
            target.IsPlayer,
            hasChainConductorCreed);

        double barrierPct = CanonicalStatusIds.GetBarrierPct(statusId);

        for (int i = 0; i < target.Statuses.Count; i++)
        {
            ActiveStatusInstance existing = target.Statuses[i];
            if (existing.StatusId != statusId)
            {
                continue;
            }

            if (existing.RemainingTurns < 0 || resolvedDuration < 0)
            {
                existing.RemainingTurns = -1;
            }
            else
            {
                existing.RemainingTurns = Math.Max(existing.RemainingTurns, resolvedDuration);
            }

            existing.BarrierPct = Math.Max(existing.BarrierPct, barrierPct);
            if (!string.IsNullOrWhiteSpace(sourceActorId))
            {
                existing.SourceActorId = sourceActorId;
            }

            return new StatusApplicationResult
            {
                StatusId = statusId,
                Applied = true,
                Refreshed = true,
                ProccedFromBuildup = false,
                BuildupAfter = 0,
                ResultingDuration = existing.RemainingTurns
            };
        }

        target.Statuses.Add(new ActiveStatusInstance
        {
            StatusId = statusId,
            RemainingTurns = resolvedDuration,
            SourceActorId = sourceActorId,
            BarrierPct = barrierPct
        });

        return new StatusApplicationResult
        {
            StatusId = statusId,
            Applied = true,
            Refreshed = false,
            ProccedFromBuildup = false,
            BuildupAfter = 0,
            ResultingDuration = resolvedDuration
        };
    }

    /// <summary>
    /// Applies a skill <see cref="StatusEffectSpec"/>, routing <c>dot_burn</c> and <c>dot_poison</c>
    /// through the 0..100 buildup gauge (§3.3) while applying all other statuses immediately.
    /// Zero blanket boss status immunity.
    /// </summary>
    public static StatusApplicationResult ApplySkillStatusEffect(
        CombatantState target,
        StatusEffectSpec spec,
        string? sourceActorId = null,
        bool hasChainConductorCreed = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(spec);

        if (!CanonicalStatusIds.TryParse(spec.StatusId, out StatusId parsed))
        {
            throw new ArgumentException($"Unknown canonical status ID '{spec.StatusId}'.", nameof(spec));
        }

        return ApplyStatusWithBuildup(
            target,
            parsed,
            spec.Duration,
            spec.Buildup,
            sourceActorId,
            hasChainConductorCreed);
    }

    /// <summary>
    /// Applies a status with DoT buildup handling for <c>dot_burn</c> / <c>dot_poison</c> (§3.3).
    /// When buildup reaches &gt;= 100, resets buildup to 0 and applies/refreshes the DoT for 3 turns.
    /// </summary>
    public static StatusApplicationResult ApplyStatusWithBuildup(
        CombatantState target,
        StatusId statusId,
        int duration,
        int buildup = DotBuildupProcThreshold,
        string? sourceActorId = null,
        bool hasChainConductorCreed = false)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (IsDoT(statusId))
        {
            string key = CanonicalStatusIds.ToId(statusId);
            int current = target.StatusBuildups.TryGetValue(key, out int existing) ? existing : 0;
            int added = Math.Max(0, buildup);
            int total = current + added;

            if (total >= DotBuildupProcThreshold)
            {
                target.StatusBuildups[key] = 0;
                StatusApplicationResult applied = ApplyStatus(
                    target,
                    statusId,
                    duration > 0 ? duration : 3,
                    sourceActorId,
                    hasChainConductorCreed: false);

                return applied with
                {
                    ProccedFromBuildup = true,
                    BuildupAfter = 0
                };
            }

            target.StatusBuildups[key] = total;
            return new StatusApplicationResult
            {
                StatusId = statusId,
                Applied = false,
                Refreshed = false,
                ProccedFromBuildup = false,
                BuildupAfter = total,
                ResultingDuration = 0
            };
        }

        return ApplyStatus(target, statusId, duration, sourceActorId, hasChainConductorCreed);
    }

    /// <summary>
    /// Removes a specific status from <paramref name="target"/> if present.
    /// </summary>
    public static bool RemoveStatus(CombatantState target, StatusId statusId)
    {
        ArgumentNullException.ThrowIfNull(target);

        for (int i = target.Statuses.Count - 1; i >= 0; i--)
        {
            if (target.Statuses[i].StatusId == statusId)
            {
                target.Statuses.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Cleanses up to <paramref name="count"/> cleansable debuffs or DoTs in deterministic order (§3.4).
    /// Never removes <c>status_drained</c> or <c>status_rattled</c> (non-cleansable penalties).
    /// </summary>
    public static IReadOnlyList<StatusId> Cleanse(CombatantState target, int count)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (count <= 0 || target.Statuses.Count == 0)
        {
            return [];
        }

        var cleansed = new List<StatusId>(Math.Min(count, target.Statuses.Count));
        for (int i = 0; i < target.Statuses.Count && cleansed.Count < count;)
        {
            StatusId id = target.Statuses[i].StatusId;
            if (CanonicalStatusIds.IsCleansableDebuffOrDot(id))
            {
                cleansed.Add(id);
                target.Statuses.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }

        return cleansed;
    }

    /// <summary>
    /// Reduces duration of all cleansable debuffs and DoTs on <paramref name="target"/> by <paramref name="amount"/>
    /// (used by <c>assist_nyssa_spore_mend</c> in Phase 3, §6.2).
    /// </summary>
    public static int ReduceDebuffDurations(CombatantState target, int amount = 1)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (amount <= 0)
        {
            return 0;
        }

        int affected = 0;
        for (int i = target.Statuses.Count - 1; i >= 0; i--)
        {
            ActiveStatusInstance inst = target.Statuses[i];
            if (!CanonicalStatusIds.IsCleansableDebuffOrDot(inst.StatusId) || inst.RemainingTurns <= 0)
            {
                continue;
            }

            affected++;
            inst.RemainingTurns -= amount;
            if (inst.RemainingTurns <= 0)
            {
                target.Statuses.RemoveAt(i);
            }
        }

        return affected;
    }

    /// <summary>
    /// Returns true if the target currently has any cleansable debuff or DoT.
    /// </summary>
    public static bool HasAnyCleansableDebuffOrDot(CombatantState target)
    {
        ArgumentNullException.ThrowIfNull(target);

        for (int i = 0; i < target.Statuses.Count; i++)
        {
            ActiveStatusInstance inst = target.Statuses[i];
            if (inst.RemainingTurns != 0 && CanonicalStatusIds.IsCleansableDebuffOrDot(inst.StatusId))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Checks whether <c>status_tethered</c> is active on <paramref name="target"/>.
    /// Strictly non-consuming: <c>status_tethered</c> remains active for the entire round (§3.4).
    /// </summary>
    public static bool IsTethered(CombatantState target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.HasStatus(StatusId.StatusTethered);
    }

    /// <summary>
    /// Resolves all stat, accuracy, barrier, and state modifiers from active statuses on <paramref name="target"/> (§3.4).
    /// </summary>
    public static StatusStatMultipliers GetStatMultipliers(CombatantState target)
    {
        ArgumentNullException.ThrowIfNull(target);

        double pwr = 1.0;
        double intl = 1.0;
        double buffDef = 1.0;
        double rattledDef = 1.0;
        double buffMdef = 1.0;
        double buffAgl = 1.0;
        double statusAgl = 1.0;
        double incoming = 1.0;
        double accDelta = 0.0;
        bool tethered = false;
        bool drained = false;
        bool bastionCounter = false;

        if (target.HasStatus(StatusId.BuffMight))
        {
            pwr *= 1.25;
        }

        if (target.HasStatus(StatusId.DebuffWeaken))
        {
            pwr *= 0.80;
            intl *= 0.80;
        }

        if (target.HasStatus(StatusId.BuffFocus))
        {
            intl *= 1.25;
        }

        if (target.HasStatus(StatusId.BuffAegis))
        {
            buffDef *= 1.25;
            buffMdef *= 1.25;
        }

        if (target.HasStatus(StatusId.DebuffSunder))
        {
            buffDef *= 0.80;
            buffMdef *= 0.80;
        }

        if (target.HasStatus(StatusId.StatusRattled))
        {
            rattledDef *= 0.75;
            statusAgl *= 0.75;
        }

        if (target.HasStatus(StatusId.BuffHaste))
        {
            buffAgl *= 1.25;
        }

        if (target.HasStatus(StatusId.DebuffSlow))
        {
            buffAgl *= 0.75;
        }

        if (target.HasStatus(StatusId.StatusDisrupted))
        {
            incoming *= 1.25;
        }

        if (target.HasStatus(StatusId.DebuffBlind))
        {
            accDelta -= 0.25;
        }

        if (target.HasStatus(StatusId.StatusTethered))
        {
            tethered = true;
        }

        if (target.HasStatus(StatusId.StatusDrained))
        {
            drained = true;
        }

        if (target.HasStatus(StatusId.BuffBastionCounter))
        {
            bastionCounter = true;
        }

        return new StatusStatMultipliers
        {
            PwrMult = pwr,
            IntMult = intl,
            BuffDefMult = buffDef,
            RattledDefMult = rattledDef,
            RevertDefMult = target.HasRevertDefBonus ? 1.25 : 1.0,
            BuffMdefMult = buffMdef,
            BuffAglMult = buffAgl,
            StatusAglMult = statusAgl,
            IncomingDamageMult = incoming,
            AccuracyDelta = accDelta,
            ActiveBarrierPct = target.ActiveBarrierPct,
            SuppressesFeralCheck = tethered,
            BlocksTransform = drained,
            HasBastionCounter = bastionCounter
        };
    }

    /// <summary>
    /// Resolves final damage after <c>PreBarrierDmg</c> with strict §3.2 Step 3 &amp; #52 branch order:
    /// Immune (0) -&gt; Absorb (heal) -&gt; <c>buff_ward_100</c> (<c>ActiveBarrierPct &gt;= 1.0 =&gt; exact 0</c>) -&gt;
    /// Flat Barrier threshold check -&gt; <c>Math.Max(1, Round(PreBarrierDmg))</c>.
    /// </summary>
    public static (int FinalDamage, int AbsorbHeal, bool WardBlocked, bool BarrierBlocked) ResolvePostBarrierDamage(
        CombatantState target,
        double elemMult,
        double preBarrierDamage,
        bool piercesFlatBarrier)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (elemMult == 0.0)
        {
            return (0, 0, false, false);
        }

        if (elemMult < 0.0)
        {
            int heal = Math.Max(1, (int)Math.Round(Math.Abs(preBarrierDamage), MidpointRounding.AwayFromZero));
            return (0, heal, false, false);
        }

        if (target.ActiveBarrierPct >= 1.0)
        {
            return (0, 0, true, false);
        }

        if (target.FlatBarrierValue > 0 && !piercesFlatBarrier && preBarrierDamage < target.FlatBarrierValue)
        {
            return (0, 0, false, true);
        }

        int finalDmg = Math.Max(1, (int)Math.Round(preBarrierDamage, MidpointRounding.AwayFromZero));
        return (finalDmg, 0, false, false);
    }

    /// <summary>
    /// Adds Boss Disrupt Meter buildup (§3.3). When <c>DisruptMeter &gt;= DisruptThreshold</c>:
    /// cancels any active telegraphed Charge/Ultimate, applies <c>status_disrupted</c> (1 round),
    /// resets <c>DisruptMeter = 0</c>, and raises <c>DisruptThreshold = Math.Min(150, DisruptThreshold + 25)</c>.
    /// </summary>
    public static DisruptResult AddDisruptBuildup(CombatantState target, int amount, string? sourceActorId = null)
    {
        ArgumentNullException.ThrowIfNull(target);

        int before = target.DisruptMeter;
        int thresholdBefore = Math.Max(1, target.DisruptThreshold);

        if (target.IsPlayer || !target.IsAlive || amount <= 0)
        {
            return new DisruptResult
            {
                Triggered = false,
                DisruptBefore = before,
                DisruptAfter = before,
                ThresholdBefore = thresholdBefore,
                ThresholdAfter = thresholdBefore
            };
        }

        target.DisruptMeter = before + amount;
        if (target.DisruptMeter < thresholdBefore)
        {
            return new DisruptResult
            {
                Triggered = false,
                DisruptBefore = before,
                DisruptAfter = target.DisruptMeter,
                ThresholdBefore = thresholdBefore,
                ThresholdAfter = thresholdBefore
            };
        }

        bool cancelledCharge = target.IsChargingUltimate;
        string? cancelledSkill = target.TelegraphedSkillId;
        target.IsChargingUltimate = false;
        target.TelegraphedSkillId = null;

        ApplyStatus(target, StatusId.StatusDisrupted, duration: 1, sourceActorId: sourceActorId);

        target.DisruptMeter = 0;
        target.DisruptThreshold = Math.Min(MaxDisruptThreshold, thresholdBefore + DisruptThresholdIncrement);

        return new DisruptResult
        {
            Triggered = true,
            CancelledCharge = cancelledCharge,
            CancelledSkillId = cancelledSkill,
            DisruptBefore = before,
            DisruptAfter = 0,
            ThresholdBefore = thresholdBefore,
            ThresholdAfter = target.DisruptThreshold
        };
    }

    /// <summary>
    /// Executes Phase 3 DoT ticks (<c>dot_burn</c> Fire, <c>dot_poison</c> Water) on <paramref name="target"/> (§3.3–§3.4):
    /// 5% MaxHP/turn on normal combatants; 3% MaxHP/turn capped at 120 dmg on bosses.
    /// </summary>
    public static IReadOnlyList<DotTickResult> TickDoTs(CombatantState target)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (!target.IsAlive || target.IsMerged)
        {
            return [];
        }

        var ticks = new List<DotTickResult>(2);
        int maxHp = Math.Max(1, target.EffectiveMaxHp > 0 ? target.EffectiveMaxHp : target.MaxHp);

        for (int i = 0; i < target.Statuses.Count; i++)
        {
            ActiveStatusInstance inst = target.Statuses[i];
            if (inst.RemainingTurns == 0 || !IsDoT(inst.StatusId) || !target.IsAlive)
            {
                continue;
            }

            int rawDmg = target.IsBoss
                ? Math.Min(BossDotDamageCap, Math.Max(1, (int)Math.Round(maxHp * 0.03, MidpointRounding.AwayFromZero)))
                : Math.Max(1, (int)Math.Round(maxHp * 0.05, MidpointRounding.AwayFromZero));

            target.CurrentHp = Math.Max(0, target.CurrentHp - rawDmg);

            ElementType elem = inst.StatusId == StatusId.DotBurn ? ElementType.Fire : ElementType.Water;
            ticks.Add(new DotTickResult(target.Id, inst.StatusId, elem, rawDmg, !target.IsAlive));
        }

        return ticks;
    }

    /// <summary>
    /// Decrements timed status durations, clears single-round transient flags, and decrements
    /// cooldowns at the end of Phase 3 (§3.4, §4.1).
    /// Pass <paramref name="skipExCooldownDecrement"/> = true if the actor earned an EX Turn during this round
    /// so the 1-round EX cooldown lasts through the full next round (§2.4).
    /// Pass <paramref name="skipRattledDecrement"/> = true if the actor vaulted forward via Emergency Back-Row Vault
    /// during this round so <c>status_rattled</c> persists through their full first Front-Row round (§2.2).
    /// Pass <paramref name="skillsPutOnCooldownThisRound"/> to avoid decrementing skill cooldowns set on this same round.
    /// </summary>
    public static void DecrementRoundEndDurations(
        CombatantState target,
        bool skipExCooldownDecrement = false,
        bool skipReserveAssistCooldownDecrement = false,
        IReadOnlySet<string>? skillsPutOnCooldownThisRound = null,
        bool skipRattledDecrement = false)
    {
        ArgumentNullException.ThrowIfNull(target);

        for (int i = target.Statuses.Count - 1; i >= 0; i--)
        {
            ActiveStatusInstance inst = target.Statuses[i];
            if (inst.RemainingTurns < 0)
            {
                // Battle-long status (e.g., status_drained) persists until rest.
                continue;
            }

            if (skipRattledDecrement && inst.StatusId == StatusId.StatusRattled)
            {
                continue;
            }

            inst.RemainingTurns--;
            if (inst.RemainingTurns <= 0)
            {
                target.Statuses.RemoveAt(i);
            }
        }

        target.IsGuarding = false;
        target.HasRevertDefBonus = false;
        target.RoundPriorityBonus = 0;
        target.ReserveAssistUsedThisRound = false;

        if (!skipExCooldownDecrement && target.ExCooldownRounds > 0)
        {
            target.ExCooldownRounds = Math.Max(0, target.ExCooldownRounds - 1);
        }

        if (!skipReserveAssistCooldownDecrement && target.ReserveAssistCooldownRounds > 0)
        {
            target.ReserveAssistCooldownRounds = Math.Max(0, target.ReserveAssistCooldownRounds - 1);
        }

        if (target.SkillCooldowns.Count > 0)
        {
            List<string> keys = [.. target.SkillCooldowns.Keys];
            for (int i = 0; i < keys.Count; i++)
            {
                string skillId = keys[i];
                if (skillsPutOnCooldownThisRound is not null && skillsPutOnCooldownThisRound.Contains(skillId))
                {
                    continue;
                }

                int next = target.SkillCooldowns[skillId] - 1;
                if (next <= 0)
                {
                    target.SkillCooldowns.Remove(skillId);
                }
                else
                {
                    target.SkillCooldowns[skillId] = next;
                }
            }
        }
    }
}
