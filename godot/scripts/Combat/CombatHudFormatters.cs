using Dracokith.App;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Godot;

namespace Dracokith.Combat;

/// <summary>
/// Pure player-facing string & color formatters shared across the modular Combat HUD widgets.
/// Keeps internal debug jargon (<c>PHASE 0</c>, <c>EffAGL</c>, <c>RESV</c>) out of main combat chrome.
/// </summary>
internal static class CombatHudFormatters
{
    public static string FormatShortOrder(CombatOrder order, BalanceDatabase db) => order.ActionType switch
    {
        CombatActionType.Attack => "Attack",
        CombatActionType.Guard => "Guard",
        CombatActionType.Transform => FormatTransformShortName(order, db),
        CombatActionType.Revert => "Revert",
        CombatActionType.Flee => "Flee",
        CombatActionType.Item => !string.IsNullOrWhiteSpace(order.ItemId)
            ? Truncate(ResolveItemDisplayName(db, order.ItemId), 13)
            : "Item",
        CombatActionType.KithArt or CombatActionType.Skill => !string.IsNullOrWhiteSpace(order.SkillId) &&
            db.Skills.TryGetValue(order.SkillId, out SkillDefinition? sk)
            ? Truncate(sk.Name, 14)
            : order.ActionType.ToString(),
        _ => order.ActionType.ToString()
    };

    public static string FormatTransformShortName(CombatOrder order, BalanceDatabase db)
    {
        if (!string.IsNullOrWhiteSpace(order.BondPartnerHeroId) &&
            db.AllyHybridsByPartnerHeroId.TryGetValue(order.BondPartnerHeroId, out AllyHybridDefinition? hyb))
        {
            return Truncate(hyb.Name, 14);
        }

        if (!string.IsNullOrWhiteSpace(order.ChassisId) &&
            db.Chassis.TryGetValue(order.ChassisId, out ChassisDefinition? ch))
        {
            return $"Dragon: {Truncate(ch.Name, 9)}";
        }

        return "Dragon";
    }

    public static string FormatBracketPreviewTag(ComboBracketPreview bracket)
    {
        string name = bracket.OutputDisplayName ?? bracket.HighestResolutionType.ToString();
        return bracket.HighestResolutionType switch
        {
            ComboResolutionType.Catastrophe => $"☄ {Truncate(name, 16)} [PIERCE]",
            ComboResolutionType.SignatureFinisher => $"★ {Truncate(name, 18)}",
            ComboResolutionType.DirectionalFusion => $"⚡ {Truncate(name, 18)}",
            ComboResolutionType.ResonanceAmp => $"✦ {Truncate(name, 18)}",
            ComboResolutionType.BuffBroadcast => FormatBroadcastPreview(bracket, name),
            ComboResolutionType.PhysicalChain => $"⚔ {Truncate(name, 18)}",
            _ => Truncate(name, 18)
        };
    }

    public static string FormatBroadcastPreview(ComboBracketPreview bracket, string fallbackName)
    {
        ComboStepResolution? step = bracket.StepResolutions.LastOrDefault(s => s.BroadcastBuffs.Count > 0);
        if (step is null || step.BroadcastBuffs.Count == 0)
        {
            return $"◈ {Truncate(fallbackName, 16)}";
        }

        var parts = step.BroadcastBuffs.Select(b => ShortStatusTag(b.BroadcastStatusId));
        return $"◈ Front +{string.Join("/", parts)}";
    }

    public static Color GetComboResolutionColor(ComboResolutionType type) => type switch
    {
        ComboResolutionType.Catastrophe => UiThemeFactory.StrainOverburn,
        ComboResolutionType.SignatureFinisher => UiThemeFactory.AntiqueGoldBright,
        ComboResolutionType.DirectionalFusion => UiThemeFactory.StrainOverdrive,
        ComboResolutionType.ResonanceAmp => UiThemeFactory.DraconicAzure,
        ComboResolutionType.BuffBroadcast => UiThemeFactory.HpGreen,
        ComboResolutionType.PhysicalChain => UiThemeFactory.ParchmentLight,
        _ => UiThemeFactory.AntiqueGold
    };

    public static string BuildSkillTags(SkillDefinition skill)
    {
        var tags = new List<string>();
        if (skill.TargetScope == TargetScope.AllEnemies) tags.Add("All Foes");
        else if (skill.TargetScope == TargetScope.FrontAllies) tags.Add("Front");
        else if (skill.TargetScope == TargetScope.AllAllies) tags.Add("Party");
        if (skill.PiercesFlatBarrier) tags.Add("Pierce");
        if (skill.IsBuffBroadcaster) tags.Add("Broadcast");
        if (skill.Broadcastable) tags.Add("Shareable");
        if (skill.DisruptBuildup > 0) tags.Add($"+{skill.DisruptBuildup} Stagger");
        if (skill.PriorityOffset > 0) tags.Add("Fast");
        else if (skill.PriorityOffset < 0) tags.Add("Heavy");
        return tags.Count > 0 ? $" • {string.Join(", ", tags)}" : string.Empty;
    }

    public static string FormatEnemyAffinities(IReadOnlyDictionary<ElementType, ElementAffinity> affinities)
    {
        var weak = new List<string>();
        var resist = new List<string>();
        var immune = new List<string>();
        var absorb = new List<string>();

        foreach (var kvp in affinities)
        {
            switch (kvp.Value)
            {
                case ElementAffinity.Weak: weak.Add(kvp.Key.ToString()); break;
                case ElementAffinity.Resist: resist.Add(kvp.Key.ToString()); break;
                case ElementAffinity.Immune: immune.Add(kvp.Key.ToString()); break;
                case ElementAffinity.Absorb: absorb.Add(kvp.Key.ToString()); break;
            }
        }

        var parts = new List<string>();
        if (weak.Count > 0) parts.Add($"Weak: {string.Join(", ", weak)}");
        if (resist.Count > 0) parts.Add($"Resist: {string.Join(", ", resist)}");
        if (immune.Count > 0) parts.Add($"Immune: {string.Join(", ", immune)}");
        if (absorb.Count > 0) parts.Add($"Absorb: {string.Join(", ", absorb)}");
        return parts.Count > 0 ? string.Join("  |  ", parts) : "Neutral to all elements";
    }

    public static string FormatCompactEnemyWeakResist(CombatantState enemy)
    {
        var weak = new List<string>();
        var resist = new List<string>();
        foreach (var kvp in enemy.ElementAffinities)
        {
            if (kvp.Value == ElementAffinity.Weak) weak.Add(kvp.Key.ToString());
            else if (kvp.Value is ElementAffinity.Resist or ElementAffinity.Immune or ElementAffinity.Absorb)
            {
                resist.Add(kvp.Key.ToString());
            }
        }

        var parts = new List<string>();
        if (weak.Count > 0) parts.Add($"Weak: {string.Join("/", weak)}");
        if (resist.Count > 0) parts.Add($"Res: {string.Join("/", resist)}");
        return string.Join(" • ", parts);
    }

    public static string BuildCompactStatusString(CombatantState combatant)
    {
        var tags = new List<string>();
        if (combatant.IsGuarding)
        {
            tags.Add("GRD");
        }

        for (int i = 0; i < combatant.Statuses.Count; i++)
        {
            ActiveStatusInstance s = combatant.Statuses[i];
            if (s.RemainingTurns == 0)
            {
                continue;
            }

            string t = ShortStatusTag(s.StatusId);
            tags.Add(s.RemainingTurns > 0 ? $"{t}({s.RemainingTurns})" : t);
        }

        return string.Join(" ", tags);
    }

    public static string ShortStatusTag(StatusId id) => id switch
    {
        StatusId.BuffMight => "MGT",
        StatusId.BuffAegis => "AEG",
        StatusId.BuffHaste => "HST",
        StatusId.BuffFocus => "FOC",
        StatusId.BuffWard100 => "WARD",
        StatusId.BuffBarrier50 => "BAR50",
        StatusId.BuffBarrier35 => "BAR35",
        StatusId.BuffTaunt => "TAUNT",
        StatusId.BuffBastionCounter => "CNTR",
        StatusId.StatusTethered => "TETH",
        StatusId.StatusRattled => "RATL",
        StatusId.StatusDrained => "DRN",
        StatusId.StatusDisrupted => "STAG",
        StatusId.DebuffWeaken => "WKN",
        StatusId.DebuffSunder => "SND",
        StatusId.DebuffSlow => "SLW",
        StatusId.DebuffBlind => "BLD",
        StatusId.DotBurn => "BRN",
        StatusId.DotPoison => "PSN",
        _ => id.ToString()
    };

    public static string GetFormationSummary(FormationType formation) => formation switch
    {
        FormationType.Standard => "Balanced stats and even threat across the Front Row.",
        FormationType.Vanguard => "1st slot gains +40% Power & 2x Counter (-15% DEF, high threat).",
        FormationType.Bulwark => "All Front heroes gain +25% DEF & MDEF (-20% Speed).",
        FormationType.Relay => "2nd & 3rd slots match 1st slot's Speed (-40% DEF/MDEF).",
        FormationType.Sanctum => "3rd slot gains +35% Magic & Healing with low threat.",
        _ => formation.ToString()
    };

    public static string FormatItemEffect(string effectType, int amount) => effectType switch
    {
        "heal_hp" => $"+{amount} HP",
        "restore_ap" => $"+{amount} AP",
        "reduce_strain" => $"-{amount}% Strain",
        "heal_hp_and_ap" => $"+{amount} HP & AP",
        _ => $"{effectType} ({amount})"
    };

    public static string ResolveItemDisplayName(BalanceDatabase db, string itemId)
    {
        if (db.Consumables.TryGetValue(itemId, out ConsumableDefinition? c)) return c.Name;
        if (db.Reagents.TryGetValue(itemId, out ReagentDefinition? r)) return r.Name;
        if (db.Equipment.TryGetValue(itemId, out EquipmentDefinition? e)) return e.Name;
        if (db.FishSpecies.TryGetValue(itemId, out FishSpeciesDefinition? f)) return f.Name;
        if (db.FishingLures.TryGetValue(itemId, out FishingLureDefinition? l)) return l.Name;
        if (db.FishingRods.TryGetValue(itemId, out FishingRodDefinition? rod)) return rod.Name;
        return itemId;
    }

    public static string ResolveActorName(CombatState combat, string? actorId)
    {
        if (string.IsNullOrWhiteSpace(actorId))
        {
            return string.Empty;
        }

        for (int i = 0; i < combat.Heroes.Count; i++)
        {
            CombatantState h = combat.Heroes[i];
            if (string.Equals(h.Id, actorId, StringComparison.Ordinal) ||
                string.Equals(h.DefinitionId, actorId, StringComparison.Ordinal))
            {
                return h.DisplayName;
            }
        }

        for (int i = 0; i < combat.Enemies.Count; i++)
        {
            CombatantState e = combat.Enemies[i];
            if (string.Equals(e.Id, actorId, StringComparison.Ordinal) ||
                string.Equals(e.DefinitionId, actorId, StringComparison.Ordinal))
            {
                return e.DisplayName;
            }
        }

        return actorId;
    }

    public static string FormatExecutionBanner(CombatLogEntry log, CombatState combat, BalanceDatabase db)
    {
        string actorName = ResolveActorName(combat, log.ActorId);

        if (log.Phase == CombatPhase.ReserveVent)
        {
            string strainPart = log.StrainDelta != 0 ? $" ({log.StrainDelta}% Strain)" : string.Empty;
            return $"✦ Reserve Vent: {actorName} — {log.ActionName}{strainPart}";
        }

        if (log.ActionName.StartsWith("Transform:", StringComparison.Ordinal))
        {
            return $"✦ {actorName} — {log.ActionName}";
        }

        if (string.Equals(log.ActionName, "Revert", StringComparison.Ordinal))
        {
            return $"{actorName} reverts to Human Form (+25% DEF)";
        }

        if (log.ActionName.Contains("Overburn", StringComparison.OrdinalIgnoreCase))
        {
            return "100% Overburn Shockwave!";
        }

        if (!string.IsNullOrWhiteSpace(log.ComboName))
        {
            return $"{actorName} — {log.ActionName}  →  {log.ComboName}!";
        }

        if (!string.IsNullOrWhiteSpace(actorName) && !string.IsNullOrWhiteSpace(log.ActionName))
        {
            return $"{actorName} — {log.ActionName}";
        }

        return Truncate(log.Message, 64);
    }

    public static string FormatPartyExpLine(BattleEndSummary summary, GameState game, BalanceDatabase db)
    {
        string effTag = summary.EarnedEfficiencyBonus
            ? " [color=#F7D47A](Par Efficiency Bonus!)[/color]"
            : string.Empty;

        int partyCount = Math.Max(1, game.Party.Heroes.Count);
        if (partyCount == 1)
        {
            string heroId = game.Party.Heroes[0].HeroId;
            string heroName = db.Heroes.TryGetValue(heroId, out HeroDefinition? hd) ? hd.Name : "Kael";
            return $"[b]Battle EXP:[/b] +{summary.BaseExpPerHero} EXP ({heroName}){effTag}";
        }

        return $"[b]Party EXP:[/b] +{summary.BaseExpPerHero} EXP to all {partyCount} heroes{effTag}";
    }

    public static string FormatOrdinalSlot(int frontSlot) => frontSlot switch
    {
        0 => "1st",
        1 => "2nd",
        2 => "3rd",
        _ => string.Empty
    };

    public static string FormatFirstName(string displayName, int maxLen = 10)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return string.Empty;
        }

        ReadOnlySpan<char> trimmed = displayName.AsSpan().Trim();
        int spaceIdx = trimmed.IndexOf(' ');
        string first = spaceIdx > 0 ? trimmed.Slice(0, spaceIdx).ToString() : trimmed.ToString();
        return Truncate(first, maxLen);
    }

    public static string Truncate(string s, int maxLen) =>
        s.Length <= maxLen ? s : string.Concat(s.AsSpan(0, Math.Max(1, maxLen - 1)), "…");

    public static string EscapeBbCode(string text) =>
        text.Replace("[", "[lb]", StringComparison.Ordinal);
}
