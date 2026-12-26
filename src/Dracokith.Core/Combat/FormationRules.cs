using Dracokith.Core.Models;
using Dracokith.Core.Rng;

namespace Dracokith.Core.Combat;

/// <summary>
/// Per-slot multiplicative stat, healing, counter-rate, and aggro modifiers for a formation (§2.3).
/// </summary>
public sealed record FormationSlotModifiers
{
    public double PwrMult { get; init; } = 1.0;
    public double DefMult { get; init; } = 1.0;
    public double IntMult { get; init; } = 1.0;
    public double MdefMult { get; init; } = 1.0;
    public double AglMult { get; init; } = 1.0;
    public double HealPowerMult { get; init; } = 1.0;
    public double CounterRateMult { get; init; } = 1.0;
    public int BaseAggroWeight { get; init; } = 33;

    public static FormationSlotModifiers Neutral { get; } = new()
    {
        BaseAggroWeight = 0
    };
}

/// <summary>
/// Resolved targeting probability for a living Front-Row hero under active formation &amp; taunt rules.
/// </summary>
public sealed record AggroTargetWeight(CombatantState Target, int SlotIndex, double Probability);

/// <summary>
/// Deterministic rules for the 5 free-swap formations, 3 Front / 3 Back lane swaps,
/// Emergency Back-Row Vault, proportional aggro retargeting (with safe <c>buff_taunt</c> 75%/25% override),
/// <c>formation_relay</c> AGL inheritance, <c>formation_sanctum</c> healing scaling, and counter rates (§2.2–§2.3).
/// </summary>
public static class FormationRules
{
    private static readonly FormationSlotModifiers VanguardSlot0 = new()
    {
        PwrMult = 1.40,
        DefMult = 0.85,
        CounterRateMult = 2.00,
        BaseAggroWeight = 55
    };

    private static readonly FormationSlotModifiers VanguardSlot1 = new()
    {
        BaseAggroWeight = 25
    };

    private static readonly FormationSlotModifiers VanguardSlot2 = new()
    {
        BaseAggroWeight = 20
    };

    private static readonly FormationSlotModifiers BulwarkFront = new()
    {
        DefMult = 1.25,
        MdefMult = 1.25,
        AglMult = 0.80,
        BaseAggroWeight = 33
    };

    private static readonly FormationSlotModifiers RelayFront = new()
    {
        DefMult = 0.60,
        MdefMult = 0.60,
        BaseAggroWeight = 33
    };

    private static readonly FormationSlotModifiers SanctumSlot0 = new()
    {
        BaseAggroWeight = 45
    };

    private static readonly FormationSlotModifiers SanctumSlot1 = new()
    {
        BaseAggroWeight = 40
    };

    private static readonly FormationSlotModifiers SanctumSlot2 = new()
    {
        IntMult = 1.35,
        HealPowerMult = 1.35,
        BaseAggroWeight = 15
    };

    private static readonly FormationSlotModifiers StandardFront = new()
    {
        BaseAggroWeight = 33
    };

    public static string GetDisplayName(FormationType formation) => formation switch
    {
        FormationType.Standard => "Standard",
        FormationType.Vanguard => "Vanguard",
        FormationType.Bulwark => "Bulwark",
        FormationType.Relay => "Relay",
        FormationType.Sanctum => "Sanctum",
        _ => throw new ArgumentOutOfRangeException(nameof(formation), formation, null)
    };

    public static (int Slot0, int Slot1, int Slot2) GetAggroWeights(FormationType formation) => formation switch
    {
        FormationType.Standard => (33, 33, 33),
        FormationType.Vanguard => (55, 25, 20),
        FormationType.Bulwark => (33, 33, 33),
        FormationType.Relay => (33, 33, 33),
        FormationType.Sanctum => (45, 40, 15),
        _ => throw new ArgumentOutOfRangeException(nameof(formation), formation, null)
    };

    public static int GetAggroWeight(FormationType formation, int frontSlotIndex)
    {
        (int s0, int s1, int s2) = GetAggroWeights(formation);
        return frontSlotIndex switch
        {
            0 => s0,
            1 => s1,
            2 => s2,
            _ => 0
        };
    }

    /// <summary>
    /// Returns the exact formation modifiers for a given slot. Back-Row slots (3..5) and enemies
    /// always receive neutral <c>1.00x</c> modifiers.
    /// </summary>
    public static FormationSlotModifiers GetSlotModifiers(FormationType formation, int slotIndex, bool isFrontRow)
    {
        if (!isFrontRow || slotIndex is < 0 or > 2)
        {
            return FormationSlotModifiers.Neutral;
        }

        return formation switch
        {
            FormationType.Standard => StandardFront,
            FormationType.Vanguard => slotIndex switch
            {
                0 => VanguardSlot0,
                1 => VanguardSlot1,
                2 => VanguardSlot2,
                _ => FormationSlotModifiers.Neutral
            },
            FormationType.Bulwark => BulwarkFront,
            FormationType.Relay => RelayFront,
            FormationType.Sanctum => slotIndex switch
            {
                0 => SanctumSlot0,
                1 => SanctumSlot1,
                2 => SanctumSlot2,
                _ => FormationSlotModifiers.Neutral
            },
            _ => StandardFront
        };
    }

    public static FormationSlotModifiers GetSlotModifiers(FormationType formation, CombatantState combatant)
    {
        ArgumentNullException.ThrowIfNull(combatant);
        return GetSlotModifiers(formation, combatant.SlotIndex, combatant.IsFrontRow);
    }

    /// <summary>
    /// Returns the healing multiplier for a caster (§2.3, §3.2 Step 5):
    /// <c>1.35</c> exclusively for Front Slot 2 under <c>formation_sanctum</c>, and <c>1.00</c>
    /// for all other slots and for all Back-Row Reserve Vents / Reserve Assists.
    /// </summary>
    public static double GetHealPowerMultiplier(
        FormationType formation,
        CombatantState caster,
        bool isReserveVentOrAssist = false)
    {
        ArgumentNullException.ThrowIfNull(caster);
        return GetHealPowerMultiplier(formation, caster.SlotIndex, caster.IsFrontRow, isReserveVentOrAssist);
    }

    public static double GetHealPowerMultiplier(
        FormationType formation,
        int slotIndex,
        bool isFrontRow,
        bool isReserveVentOrAssist = false)
    {
        if (isReserveVentOrAssist || !isFrontRow)
        {
            return 1.00;
        }

        return (formation == FormationType.Sanctum && slotIndex == 2) ? 1.35 : 1.00;
    }

    /// <summary>
    /// Applies <c>formation_relay</c> Front Slot 1 &amp; 2 AGL inheritance (§2.3):
    /// S1 &amp; S2 inherit <c>Math.Max(OwnEffAGL, S0.EffAGL)</c> strictly while <c>S0.HP &gt; 0 &amp;&amp; !S0.IsMerged</c>.
    /// </summary>
    public static int ResolveRelayEffectiveAgl(
        FormationType formation,
        int slotIndex,
        bool isFrontRow,
        int ownEffAgl,
        CombatantState? frontSlot0,
        int frontSlot0EffAgl)
    {
        int clampedOwn = Math.Max(1, ownEffAgl);
        if (formation == FormationType.Relay &&
            isFrontRow &&
            slotIndex is 1 or 2 &&
            frontSlot0 is not null &&
            frontSlot0.IsPlayer &&
            frontSlot0.IsFrontRow &&
            frontSlot0.SlotIndex == 0 &&
            frontSlot0.CurrentHp > 0 &&
            !frontSlot0.IsMerged)
        {
            return Math.Max(clampedOwn, Math.Max(1, frontSlot0EffAgl));
        }

        return clampedOwn;
    }

    /// <summary>
    /// Computes deterministic proportional aggro probabilities across living, unmerged Front-Row heroes,
    /// strictly excluding Back-Row slots (banning Slot-4 mage punish) and safely applying
    /// <c>buff_taunt</c> 75%/25% override (§2.3).
    /// </summary>
    public static IReadOnlyList<AggroTargetWeight> GetAggroProbabilities(
        FormationType formation,
        IEnumerable<CombatantState> heroes)
    {
        ArgumentNullException.ThrowIfNull(heroes);

        List<CombatantState> livingFront = heroes
            .Where(h => h is not null && h.IsPlayer && h.IsFrontRow && h.CurrentHp > 0 && !h.IsMerged)
            .OrderBy(h => h.SlotIndex)
            .ToList();

        if (livingFront.Count == 0)
        {
            return [];
        }

        if (livingFront.Count == 1)
        {
            CombatantState sole = livingFront[0];
            return [new AggroTargetWeight(sole, sole.SlotIndex, 1.0)];
        }

        List<CombatantState> taunters = [];
        List<CombatantState> others = [];
        for (int i = 0; i < livingFront.Count; i++)
        {
            CombatantState hero = livingFront[i];
            if (hero.HasStatus(StatusId.BuffTaunt))
            {
                taunters.Add(hero);
            }
            else
            {
                others.Add(hero);
            }
        }

        var result = new List<AggroTargetWeight>(livingFront.Count);

        if (taunters.Count == 0 || others.Count == 0)
        {
            int totalWeight = 0;
            for (int i = 0; i < livingFront.Count; i++)
            {
                totalWeight += Math.Max(1, GetAggroWeight(formation, livingFront[i].SlotIndex));
            }

            double denom = Math.Max(1, totalWeight);
            for (int i = 0; i < livingFront.Count; i++)
            {
                CombatantState hero = livingFront[i];
                double weight = Math.Max(1, GetAggroWeight(formation, hero.SlotIndex));
                result.Add(new AggroTargetWeight(hero, hero.SlotIndex, weight / denom));
            }

            return result;
        }

        double taunterProb = 0.75 / taunters.Count;
        int othersTotalWeight = 0;
        for (int i = 0; i < others.Count; i++)
        {
            othersTotalWeight += Math.Max(1, GetAggroWeight(formation, others[i].SlotIndex));
        }

        double othersDenom = Math.Max(1, othersTotalWeight);
        for (int i = 0; i < livingFront.Count; i++)
        {
            CombatantState hero = livingFront[i];
            double prob = hero.HasStatus(StatusId.BuffTaunt)
                ? taunterProb
                : 0.25 * (Math.Max(1, GetAggroWeight(formation, hero.SlotIndex)) / othersDenom);
            result.Add(new AggroTargetWeight(hero, hero.SlotIndex, prob));
        }

        return result;
    }

    /// <summary>
    /// Deterministically selects a living Front-Row target using formation &amp; taunt aggro weights (§2.3).
    /// </summary>
    public static CombatantState? SelectFrontTarget(
        FormationType formation,
        IEnumerable<CombatantState> heroes,
        IDeterministicRng rng)
    {
        ArgumentNullException.ThrowIfNull(rng);

        IReadOnlyList<AggroTargetWeight> weights = GetAggroProbabilities(formation, heroes);
        if (weights.Count == 0)
        {
            return null;
        }

        if (weights.Count == 1)
        {
            return weights[0].Target;
        }

        double roll = rng.NextDouble();
        double cumulative = 0.0;
        for (int i = 0; i < weights.Count; i++)
        {
            cumulative += weights[i].Probability;
            if (roll < cumulative)
            {
                return weights[i].Target;
            }
        }

        return weights[^1].Target;
    }

    /// <summary>
    /// Preserves <paramref name="queuedTarget"/> if still a living, unmerged Front-Row hero;
    /// otherwise deterministically retargets across remaining living Front-Row heroes (§2.3).
    /// </summary>
    public static CombatantState? RetargetFrontTargetIfInvalid(
        FormationType formation,
        CombatantState? queuedTarget,
        IEnumerable<CombatantState> heroes,
        IDeterministicRng rng)
    {
        if (queuedTarget is not null &&
            queuedTarget.IsPlayer &&
            queuedTarget.IsFrontRow &&
            queuedTarget.CurrentHp > 0 &&
            !queuedTarget.IsMerged)
        {
            return queuedTarget;
        }

        return SelectFrontTarget(formation, heroes, rng);
    }

    /// <summary>
    /// Computes effective Counter Attack probability clamped to [0.0, 1.0] (§2.3):
    /// <c>BaseCounterRate * formCounterMult * hybridCounterMult + (Has(buff_bastion_counter) ? 1.0 : 0.0)</c>.
    /// </summary>
    public static double ComputeEffectiveCounterRate(
        CombatantState hero,
        FormationType formation,
        double hybridCounterRateMult = 1.0)
    {
        ArgumentNullException.ThrowIfNull(hero);

        if (!hero.IsPlayer || !hero.IsFrontRow || !hero.IsAlive || hero.IsMerged)
        {
            return 0.0;
        }

        double formCounterMult = GetSlotModifiers(formation, hero).CounterRateMult;
        double bastionBonus = hero.HasStatus(StatusId.BuffBastionCounter) ? 1.0 : 0.0;
        double rate = hero.BaseCounterRate * formCounterMult * Math.Max(0.0, hybridCounterRateMult) + bastionBonus;
        return Math.Clamp(rate, 0.0, 1.0);
    }

    /// <summary>
    /// Validates a free Phase-0 slot swap between any two slots [0..5], supporting variable party sizes (1..6)
    /// and hero-to-empty swaps while forbidding empty-to-empty swaps, swapping a <c>Merged</c> Bond-Hybrid partner,
    /// touching Back-Row slots before <c>feature_reserve_lanes</c> unlocks, or leaving 0 living unmerged Front heroes (§2.2).
    /// </summary>
    public static bool CanSwapSlots(CombatState state, int slotA, int slotB)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (state.Phase != CombatPhase.CommandInput || state.Outcome != CombatOutcome.Ongoing)
        {
            return false;
        }

        if (slotA == slotB || slotA is < 0 or > 5 || slotB is < 0 or > 5)
        {
            return false;
        }

        if ((slotA >= 3 || slotB >= 3) && !state.IsReserveLanesAllowed)
        {
            return false;
        }

        CombatantState? heroA = GetHeroAtSlot(state, slotA);
        CombatantState? heroB = GetHeroAtSlot(state, slotB);
        if (heroA is null && heroB is null)
        {
            return false;
        }

        if (heroA?.IsMerged == true || heroB?.IsMerged == true)
        {
            return false;
        }

        if ((heroA?.IsDragon == true && slotB >= 3) || (heroB?.IsDragon == true && slotA >= 3))
        {
            return false;
        }

        int livingUnmergedFrontAfter = 0;
        for (int s = 0; s < 3; s++)
        {
            CombatantState? occupantAfter = s == slotA
                ? heroB
                : s == slotB
                    ? heroA
                    : GetHeroAtSlot(state, s);

            if (occupantAfter is not null && occupantAfter.IsAlive && !occupantAfter.IsMerged)
            {
                livingUnmergedFrontAfter++;
            }
        }

        return livingUnmergedFrontAfter >= 1;
    }

    /// <summary>
    /// Executes a zero-cost Phase-0 slot swap between <paramref name="slotA"/> and <paramref name="slotB"/>,
    /// supporting hero-to-empty moves and keeping <c>FrontIndices</c>, <c>BackIndices</c>, each hero's
    /// <c>SlotIndex</c>, queued orders, stale Bond-Transform orders, and reserved Strain synchronized (§2.2).
    /// </summary>
    public static bool TrySwapSlots(CombatState state, int slotA, int slotB)
    {
        if (!CanSwapSlots(state, slotA, slotB))
        {
            return false;
        }

        EnsureCombatSlotArraysLength3(state);

        int heroCount = state.Heroes?.Count ?? 0;
        int rawIdxA = GetHeroListIndexAtSlot(state, slotA);
        int rawIdxB = GetHeroListIndexAtSlot(state, slotB);
        bool hasA = state.Heroes is not null && rawIdxA >= 0 && rawIdxA < heroCount && state.Heroes[rawIdxA] is not null;
        bool hasB = state.Heroes is not null && rawIdxB >= 0 && rawIdxB < heroCount && state.Heroes[rawIdxB] is not null;
        int normIdxA = hasA ? rawIdxA : PartyState.EmptySlot;
        int normIdxB = hasB ? rawIdxB : PartyState.EmptySlot;

        SetHeroListIndexAtSlot(state, slotA, normIdxB);
        SetHeroListIndexAtSlot(state, slotB, normIdxA);

        if (hasA)
        {
            state.Heroes![normIdxA].SlotIndex = slotB;
        }

        if (hasB)
        {
            state.Heroes![normIdxB].SlotIndex = slotA;
        }

        // Clear any queued order referencing swapped Front/Back positions so Phase 0 stays consistent.
        if (slotA <= 2)
        {
            ClearQueuedFrontOrder(state, slotA);
        }

        if (slotB <= 2)
        {
            ClearQueuedFrontOrder(state, slotB);
        }

        // Clear any stale queued Bond-Hybrid Transform if its partner moved from Front Row to Back Row.
        string? movedToBackHeroId = null;
        if (slotA <= 2 && slotB >= 3 && hasA)
        {
            movedToBackHeroId = state.Heroes![normIdxA].DefinitionId;
        }
        else if (slotB <= 2 && slotA >= 3 && hasB)
        {
            movedToBackHeroId = state.Heroes![normIdxB].DefinitionId;
        }

        if (!string.IsNullOrWhiteSpace(movedToBackHeroId) && state.QueuedFrontOrders is not null)
        {
            int frontOrderSlots = Math.Min(PartyState.SlotsPerRow, state.QueuedFrontOrders.Length);
            for (int s = 0; s < frontOrderSlots; s++)
            {
                CombatOrder? queued = state.QueuedFrontOrders[s];
                if (queued is { ActionType: CombatActionType.Transform } &&
                    string.Equals(queued.BondPartnerHeroId, movedToBackHeroId, StringComparison.Ordinal))
                {
                    ClearQueuedFrontOrder(state, s);
                }
            }
        }

        if ((slotA >= 3 || slotB >= 3) && state.QueuedReserveVent is not null)
        {
            if (state.QueuedReserveVent.ActorSlotIndex == slotA || state.QueuedReserveVent.ActorSlotIndex == slotB)
            {
                state.ReservedStrain = Math.Max(0, state.ReservedStrain - state.QueuedReserveVent.ReservedStrainCost);
                state.QueuedReserveVent = null;
            }
        }

        return true;
    }

    /// <summary>
    /// Returns true if all 3 Front-Row slots are KO'd (0 HP) and at least 1 Back-Row hero is alive (§2.2).
    /// </summary>
    public static bool ShouldTriggerEmergencyVault(CombatState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (state.Outcome != CombatOutcome.Ongoing || state.Heroes is null || state.Heroes.Count == 0)
        {
            return false;
        }

        bool anyFrontAlive = false;
        for (int s = 0; s < 3; s++)
        {
            CombatantState? front = GetHeroAtSlot(state, s);
            if (front is not null && front.CurrentHp > 0 && !front.IsMerged)
            {
                anyFrontAlive = true;
                break;
            }
        }

        if (anyFrontAlive)
        {
            return false;
        }

        for (int s = 3; s < 6; s++)
        {
            CombatantState? back = GetHeroAtSlot(state, s);
            if (back is not null && back.CurrentHp > 0 && !back.IsMerged)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Executes Emergency Back-Row Vault on Front-Row Collapse (§2.2):
    /// swaps (3&lt;-&gt;0, 4&lt;-&gt;1, 5&lt;-&gt;2) across length-3 arrays (safely handling vacant <c>-1</c> slots)
    /// and applies <c>status_rattled</c> (1 round) to every living unmerged vaulted hero.
    /// Returns an empty list if <see cref="ShouldTriggerEmergencyVault"/> is false.
    /// </summary>
    public static IReadOnlyList<CombatantState> ExecuteEmergencyVault(CombatState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        EnsureCombatSlotArraysLength3(state);
        if (!ShouldTriggerEmergencyVault(state) || state.Heroes is null)
        {
            return [];
        }

        int heroCount = state.Heroes.Count;
        for (int i = 0; i < 3; i++)
        {
            int rawFrontIdx = state.FrontIndices[i];
            int rawBackIdx = state.BackIndices[i];
            int frontHeroIdx = rawFrontIdx >= 0 && rawFrontIdx < heroCount && state.Heroes[rawFrontIdx] is not null
                ? rawFrontIdx
                : PartyState.EmptySlot;
            int backHeroIdx = rawBackIdx >= 0 && rawBackIdx < heroCount && state.Heroes[rawBackIdx] is not null
                ? rawBackIdx
                : PartyState.EmptySlot;

            state.FrontIndices[i] = backHeroIdx;
            state.BackIndices[i] = frontHeroIdx;

            if (backHeroIdx >= 0)
            {
                state.Heroes[backHeroIdx].SlotIndex = i;
            }

            if (frontHeroIdx >= 0)
            {
                state.Heroes[frontHeroIdx].SlotIndex = i + 3;
            }
        }

        state.IsFrontCollapsed = true;

        var vaultedLiving = new List<CombatantState>(3);
        for (int s = 0; s < 3; s++)
        {
            CombatantState? hero = GetHeroAtSlot(state, s);
            if (hero is not null && hero.IsAlive && !hero.IsMerged)
            {
                StatusEngine.ApplyStatus(hero, StatusId.StatusRattled, duration: 1, sourceActorId: "emergency_vault");
                vaultedLiving.Add(hero);
            }
        }

        return vaultedLiving;
    }

    public static CombatantState? GetHeroAtSlot(CombatState state, int slotIndex)
    {
        ArgumentNullException.ThrowIfNull(state);

        int listIndex = GetHeroListIndexAtSlot(state, slotIndex);
        if (state.Heroes is null || listIndex < 0 || listIndex >= state.Heroes.Count)
        {
            return null;
        }

        return state.Heroes[listIndex];
    }

    public static int GetHeroListIndexAtSlot(CombatState state, int slotIndex)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (slotIndex is >= 0 and <= 2 && state.FrontIndices is not null && slotIndex < state.FrontIndices.Length)
        {
            return state.FrontIndices[slotIndex];
        }

        if (slotIndex is >= 3 and <= 5 && state.BackIndices is not null && (slotIndex - 3) < state.BackIndices.Length)
        {
            return state.BackIndices[slotIndex - 3];
        }

        return PartyState.EmptySlot;
    }

    private static void SetHeroListIndexAtSlot(CombatState state, int slotIndex, int heroListIndex)
    {
        if (slotIndex is >= 0 and <= 2 && state.FrontIndices is not null && slotIndex < state.FrontIndices.Length)
        {
            state.FrontIndices[slotIndex] = heroListIndex;
        }
        else if (slotIndex is >= 3 and <= 5 && state.BackIndices is not null && (slotIndex - 3) < state.BackIndices.Length)
        {
            state.BackIndices[slotIndex - 3] = heroListIndex;
        }
    }

    private static void EnsureCombatSlotArraysLength3(CombatState state)
    {
        int heroCount = state.Heroes?.Count ?? 0;

        if (state.FrontIndices is null || state.FrontIndices.Length != PartyState.SlotsPerRow)
        {
            int[] normalized = [PartyState.EmptySlot, PartyState.EmptySlot, PartyState.EmptySlot];
            if (state.FrontIndices is not null)
            {
                int copyLen = Math.Min(PartyState.SlotsPerRow, state.FrontIndices.Length);
                for (int s = 0; s < copyLen; s++)
                {
                    int idx = state.FrontIndices[s];
                    normalized[s] = idx >= 0 && idx < heroCount ? idx : PartyState.EmptySlot;
                }
            }

            state.FrontIndices = normalized;
        }

        if (state.BackIndices is null || state.BackIndices.Length != PartyState.SlotsPerRow)
        {
            int[] normalized = [PartyState.EmptySlot, PartyState.EmptySlot, PartyState.EmptySlot];
            if (state.BackIndices is not null)
            {
                int copyLen = Math.Min(PartyState.SlotsPerRow, state.BackIndices.Length);
                for (int b = 0; b < copyLen; b++)
                {
                    int idx = state.BackIndices[b];
                    normalized[b] = idx >= 0 && idx < heroCount ? idx : PartyState.EmptySlot;
                }
            }

            state.BackIndices = normalized;
        }
    }

    private static void ClearQueuedFrontOrder(CombatState state, int frontSlot)
    {
        if (state.QueuedFrontOrders is null || frontSlot < 0 || frontSlot >= state.QueuedFrontOrders.Length)
        {
            return;
        }

        CombatOrder? existing = state.QueuedFrontOrders[frontSlot];
        if (existing is not null)
        {
            state.ReservedStrain = Math.Max(0, state.ReservedStrain - existing.ReservedStrainCost);
            state.QueuedFrontOrders[frontSlot] = null;
        }
    }
}
