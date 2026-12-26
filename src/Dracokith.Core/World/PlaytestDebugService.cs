using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.MetaLoops;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;

namespace Dracokith.Core.World;

/// <summary>
/// Pure .NET backend for the <c>F1</c> Rapid-Playtest Overlay (§5 of Cast &amp; Slice Spec):
/// 1-click zone/landmark warps, active &amp; lingering Strain controls, full Aspect/Mentor/Skill/Meal/Haven
/// unlocks, difficulty &amp; combat speed toggles, <c>IsNgPlus</c> toggle, instant JSON save/load snapshots,
/// and non-throwing <see cref="BalanceDatabase"/> hot-reload.
/// </summary>
public sealed class PlaytestDebugService
{
    private readonly Dictionary<string, string> _namedSnapshots = new(StringComparer.Ordinal);

    private static readonly Dictionary<string, (string ZoneId, Vec3 Position)> LandmarkWarps =
        new(StringComparer.Ordinal)
        {
            ["zone_pastoral_valley"] = ("zone_pastoral_valley", new Vec3(0f, 0f, 0f)),
            ["camp_alder_hearth"] = ("zone_pastoral_valley", new Vec3(12f, 0f, 8f)),
            ["grove_alder_glade"] = ("zone_pastoral_valley", new Vec3(-24f, 0f, 18f)),
            ["fish_hole_alder_bend"] = ("zone_pastoral_valley", new Vec3(36f, 0f, -14f)),
            ["shrine_stone_bastion"] = ("zone_pastoral_valley", new Vec3(48f, 2f, 30f)),
            ["zone_ancient_ruins"] = ("zone_ancient_ruins", new Vec3(0f, 0f, 0f)),
            ["choice_reliquary_seal"] = ("zone_ancient_ruins", new Vec3(0f, 0f, -72f)),
            ["vault_solvayne_echo_01"] = ("zone_ancient_ruins", new Vec3(10f, 0f, -76f)),
            ["zone_frontier_haven"] = ("zone_frontier_haven", new Vec3(0f, 0f, 0f)),
            ["plot_forge"] = ("zone_frontier_haven", new Vec3(-14f, 0f, -6f)),
            ["plot_fieldcraft"] = ("zone_frontier_haven", new Vec3(14f, 0f, -6f)),
            ["plot_arena"] = ("zone_frontier_haven", new Vec3(0f, 0f, -24f)),
            ["plot_respec_shrine"] = ("zone_frontier_haven", new Vec3(0f, 0f, 16f))
        };

    public PlaytestDebugService(BalanceDatabase? initialDatabase = null)
    {
        CurrentDatabase = initialDatabase;
    }

    /// <summary>
    /// Latest successfully loaded <see cref="BalanceDatabase"/> managed by this debug service instance.
    /// </summary>
    public BalanceDatabase? CurrentDatabase { get; private set; }

    /// <summary>
    /// Warps the party directly to any zone ID and optional 3D coordinate.
    /// </summary>
    public static ZoneTravelResult WarpToZone(
        GameState game,
        BalanceDatabase db,
        string zoneId,
        Vec3? position = null)
    {
        return MicroContinentEngine.TravelToZone(
            game,
            db,
            zoneId,
            viaFastTravelMap: true,
            arrivalPosition: position,
            bypassProgressionGate: true);
    }

    /// <summary>
    /// Warps the party directly to any canonical zone, hub, landmark, shrine, or Haven plot ID.
    /// </summary>
    public static ZoneTravelResult WarpToPoint(
        GameState game,
        BalanceDatabase db,
        string zoneOrLandmarkId,
        Vec3? positionOverride = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (LandmarkWarps.TryGetValue(zoneOrLandmarkId, out (string ZoneId, Vec3 Position) landmark))
        {
            return MicroContinentEngine.TravelToZone(
                game,
                db,
                landmark.ZoneId,
                viaFastTravelMap: true,
                arrivalPosition: positionOverride ?? landmark.Position,
                bypassProgressionGate: true);
        }

        if (db.Zones.ContainsKey(zoneOrLandmarkId))
        {
            return MicroContinentEngine.TravelToZone(
                game,
                db,
                zoneOrLandmarkId,
                viaFastTravelMap: true,
                arrivalPosition: positionOverride ?? Vec3.Zero,
                bypassProgressionGate: true);
        }

        foreach (ZoneDefinition zone in db.Zones.Values)
        {
            if (zone.HubIds.Contains(zoneOrLandmarkId, StringComparer.Ordinal))
            {
                return MicroContinentEngine.TravelToZone(
                    game,
                    db,
                    zone.Id,
                    viaFastTravelMap: true,
                    arrivalPosition: positionOverride ?? Vec3.Zero,
                    bypassProgressionGate: true);
            }
        }

        return new ZoneTravelResult(false, game.ActiveZoneId, game.ActiveZoneId, game.PlayerPosition, 0, $"Unknown zone or landmark '{zoneOrLandmarkId}'.");
    }

    /// <summary>
    /// Sets out-of-combat lingering delve Strain percentage, clamped to [0..100].
    /// </summary>
    public static int SetLingeringStrain(GameState game, int strainPercent)
    {
        ArgumentNullException.ThrowIfNull(game);
        int clamped = Math.Clamp(strainPercent, 0, 100);
        game.Party.DelveLingeringStrain = clamped;
        return clamped;
    }

    /// <summary>
    /// Sets live in-combat active Strain percentage, clamped to [0..100], and reconciles
    /// queued Strain-spending orders and <see cref="CombatState.ReservedStrain"/> so
    /// <see cref="CombatState.ReservedStrain"/> never exceeds <see cref="CombatState.ActiveStrain"/>.
    /// </summary>
    public static int SetActiveStrain(CombatState combat, int strainPercent)
    {
        ArgumentNullException.ThrowIfNull(combat);
        int clamped = Math.Clamp(strainPercent, 0, 100);
        combat.ActiveStrain = clamped;

        if (combat.ReservedStrain > combat.ActiveStrain)
        {
            if (combat.QueuedReserveVent is { ReservedStrainCost: > 0 } queuedVent)
            {
                combat.ReservedStrain = Math.Max(0, combat.ReservedStrain - queuedVent.ReservedStrainCost);
                combat.QueuedReserveVent = null;
            }

            if (combat.QueuedFrontOrders is not null)
            {
                for (int s = combat.QueuedFrontOrders.Length - 1;
                     s >= 0 && combat.ReservedStrain > combat.ActiveStrain;
                     s--)
                {
                    if (combat.QueuedFrontOrders[s] is { ReservedStrainCost: > 0 } order)
                    {
                        combat.ReservedStrain = Math.Max(0, combat.ReservedStrain - order.ReservedStrainCost);
                        combat.QueuedFrontOrders[s] = null;
                    }
                }
            }

            combat.ReservedStrain = Math.Clamp(combat.ReservedStrain, 0, combat.ActiveStrain);
        }

        return clamped;
    }

    /// <summary>
    /// Restores 100% HP/AP across all 6 heroes, clears <c>status_drained</c>, and optionally clears
    /// KO Exhaustion stacks and lingering delve Strain.
    /// </summary>
    public static void FullRestoreParty(
        GameState game,
        BalanceDatabase db,
        bool clearExhaustion = true,
        bool clearDelveStrain = false)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (clearDelveStrain)
        {
            game.Party.DelveLingeringStrain = 0;
        }

        for (int i = 0; i < game.Party.Heroes.Count; i++)
        {
            HeroRuntimeState hero = game.Party.Heroes[i];
            hero.HasDrained = false;
            if (clearExhaustion)
            {
                hero.ExhaustionStacks = 0;
            }

            hero.CurrentHp = MentorEngine.ComputeEffectiveMaxHp(game, db, hero);
            hero.CurrentAp = MentorEngine.ComputeEffectiveMaxAp(game, db, hero);
        }
    }

    /// <summary>
    /// Unlocks every Aspect Loom Chassis, Affinity, and Catalyst defined in <paramref name="db"/>.
    /// </summary>
    public static int UnlockAllAspects(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int added = 0;
        foreach (string aspectId in db.AllAspectIds)
        {
            if (game.Party.UnlockedAspectIds.Add(aspectId))
            {
                added++;
            }
        }

        return added;
    }

    /// <summary>
    /// Unlocks all 3 vertical-slice Task-Based Mentors (<c>mentor_vess</c>, <c>mentor_osric</c>, <c>mentor_halda</c>).
    /// </summary>
    public static int UnlockAllMentors(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int added = 0;
        foreach (string mentorId in db.Mentors.Keys)
        {
            if (MentorEngine.UnlockMentor(game, db, mentorId))
            {
                added++;
            }
        }

        return added;
    }

    /// <summary>
    /// Unlocks every Enemy Codex and Mentor Codex skill into the open Party Skill Codex.
    /// </summary>
    public static int UnlockAllCodexSkills(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int added = 0;
        foreach (SkillDefinition skill in db.Skills.Values)
        {
            if (skill.Category is SkillCategory.CodexEnemy or SkillCategory.CodexMentor || skill.AzureRune)
            {
                SkillInsightResult res = SkillCodexEngine.UnlockCodexSkill(game, db, skill.Id);
                if (res.NewlyLearned)
                {
                    added++;
                }
            }
        }

        foreach (MentorDefinition mentor in db.Mentors.Values)
        {
            for (int i = 0; i < mentor.Feats.Count; i++)
            {
                MentorFeatDefinition feat = mentor.Feats[i];
                game.Mentors.CompletedFeatIds.Add(feat.FeatId);
                game.Mentors.UnlockedMentorSkillIds.Add(feat.UnlockSkillId);
                if (game.Party.LearnedCodexSkillIds.Add(feat.UnlockSkillId))
                {
                    added++;
                }
            }
        }

        return added;
    }

    /// <summary>
    /// Grants all cooking reagents, caught fish species, fishing lures, and unlocks all fishing rods
    /// so every Campfire Meal and Fishing stratum can be playtested immediately.
    /// </summary>
    public static void GrantAllMealsAndFishingSupplies(
        GameState game,
        BalanceDatabase db,
        int quantityEach = 5)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int qty = Math.Max(1, quantityEach);

        foreach (string reagentId in db.Reagents.Keys)
        {
            int missing = qty - game.Party.GetItemCount(reagentId);
            if (missing > 0)
            {
                game.Party.AddItem(reagentId, missing);
            }
        }

        foreach (string fishId in db.FishSpecies.Keys)
        {
            int missing = qty - game.Party.GetItemCount(fishId);
            if (missing > 0)
            {
                game.Party.AddItem(fishId, missing);
            }
        }

        foreach (string lureId in db.FishingLures.Keys)
        {
            if (game.Party.GetItemCount(lureId) < 1)
            {
                game.Party.AddItem(lureId, 1);
            }
        }

        foreach (string rodId in db.FishingRods.Keys)
        {
            game.Fishing.UnlockedRodIds.Add(rodId);
            if (game.Party.GetItemCount(rodId) < 1)
            {
                game.Party.AddItem(rodId, 1);
            }
        }
    }

    /// <summary>
    /// Immediately upgrades every Haven plot in <paramref name="db"/> to its maximum tier and syncs Haven Mentor feats.
    /// </summary>
    public static int UpgradeAllHavenPlotsToMax(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int upgraded = 0;
        foreach (HavenPlotDefinition plot in db.HavenPlots.Values)
        {
            if (game.Haven.GetPlotLevel(plot.Id) < plot.MaxTier)
            {
                upgraded++;
            }

            game.Haven.PlotLevels[plot.Id] = plot.MaxTier;
            game.Haven.PlotUpgradeInProgress[plot.Id] = false;
            game.Haven.PlotUpgradeTicksRemaining[plot.Id] = 0;
        }

        int tier2Count = HavenEngine.CountPlotsAtTierOrHigher(game, db, 2);
        MentorEngine.SetFeatMetricValue(game, db, CanonicalFeatMetrics.HavenPlotsTier2, tier2Count);

        return upgraded;
    }

    /// <summary>
    /// Adds deterministic Haven battle ticks directly for rapid construction testing.
    /// </summary>
    public static HavenTickResult AddHavenTicks(GameState game, BalanceDatabase db, int ticks) =>
        HavenEngine.AdvanceBattleTicks(game, db, ticks);

    /// <summary>
    /// Adds (or removes) Zenny cleanly with a zero floor.
    /// </summary>
    public static int AddZenny(GameState game, int delta)
    {
        ArgumentNullException.ThrowIfNull(game);
        game.Zenny = Math.Max(0, game.Zenny + delta);
        return game.Zenny;
    }

    /// <summary>
    /// Sets all 6 heroes to <paramref name="targetLevel"/> [1..99], cleanly reconciling
    /// <see cref="HeroRuntimeState.MentorHistory"/>, cumulative mentor deltas, and HP/AP.
    /// </summary>
    public static void SetPartyLevel(GameState game, BalanceDatabase db, int targetLevel)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int clampedLevel = Math.Clamp(targetLevel, 1, MentorEngine.MaxHeroLevel);
        int totalLevelUps = clampedLevel - 1;

        for (int i = 0; i < game.Party.Heroes.Count; i++)
        {
            HeroRuntimeState hero = game.Party.Heroes[i];
            hero.Level = clampedLevel;
            hero.Exp = 0;
            hero.MentorHistory = totalLevelUps > 0
                ? [new MentorLevelSegment { MentorId = hero.ActiveMentorId, Levels = totalLevelUps }]
                : [];

            game.Mentors.CumulativeMentorGrowthDeltas[hero.HeroId] =
                MentorEngine.ComputeAccumulatedMentorDelta(hero, db);

            hero.CurrentHp = MentorEngine.ComputeEffectiveMaxHp(game, db, hero);
            hero.CurrentAp = MentorEngine.ComputeEffectiveMaxAp(game, db, hero);
        }
    }

    /// <summary>
    /// Raises all bondable companions (Lyra, Brenna, Juno, Nyssa, and Torin) to at least Bond Rank 2
    /// (<c>&gt;= 25</c> affinity XP) to preview harmonious pro-harem and bro-bond bonuses immediately.
    /// </summary>
    public static void MaxSliceBonds(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        foreach (HeroDefinition hero in db.Heroes.Values)
        {
            if (!game.Party.HasHero(hero.Id) || (!hero.Romanceable && !hero.BroBond))
            {
                continue;
            }

            int currentScore = game.Bonds.GetAffinityScore(hero.Id);
            int needed = Math.Max(0, BondState.BondRank2XpThreshold - currentScore);
            if (needed > 0)
            {
                BondEngine.AddAffinity(game, db, hero.Id, needed);
            }
        }
    }

    /// <summary>
    /// Idempotently recruits any missing playable heroes in canonical <c>StartingSlot</c> order.
    /// Returns the number of newly recruited heroes.
    /// </summary>
    public static int RecruitAllHeroes(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int recruited = 0;
        List<HeroDefinition> orderedHeroes = db.Heroes.Values
            .OrderBy(h => h.StartingSlot)
            .ThenBy(h => h.Id, StringComparer.Ordinal)
            .ToList();

        for (int i = 0; i < orderedHeroes.Count; i++)
        {
            HeroRecruitResult result = StoryProgressionEngine.RecruitHero(game, db, orderedHeroes[i].Id);
            if (result.Success && !result.AlreadyRecruited)
            {
                recruited++;
            }
        }

        return recruited;
    }

    /// <summary>
    /// Idempotently unlocks all 13 canonical progression feature flags and all world zones.
    /// Returns the number of newly unlocked feature flags.
    /// </summary>
    public static int UnlockAllFeatures(GameState game, BalanceDatabase db)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        int unlocked = 0;
        for (int i = 0; i < CanonicalFeatureFlags.AllList.Count; i++)
        {
            if (game.Progression.UnlockedFeatureFlags.Add(CanonicalFeatureFlags.AllList[i]))
            {
                unlocked++;
            }
        }

        foreach (string zoneId in db.Zones.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            game.Progression.UnlockedZoneIds.Add(zoneId);
        }

        return unlocked;
    }

    /// <summary>
    /// Idempotently advances campaign progression to <paramref name="targetStageIndex"/> [0..5]
    /// and returns the resulting <see cref="ProgressionState.CurrentStoryStage"/>.
    /// </summary>
    public static int AdvanceToStoryStage(GameState game, BalanceDatabase db, int targetStageIndex)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        StoryProgressionEngine.AdvanceToStoryStage(game, db, targetStageIndex);
        return game.Progression.CurrentStoryStage;
    }

    /// <summary>
    /// Convenience one-click idempotent unlock of full campaign progression (all 6 heroes, beats, features, zones),
    /// plus all Aspects, Mentors, Codex Skills, Meals/Fishing supplies, and max-tier Haven plots.
    /// Preserves <see cref="GameState.Zenny"/> and <see cref="HavenState.TotalBattleTicks"/>.
    /// </summary>
    public static void UnlockAllVerticalSliceContent(GameState game, BalanceDatabase db)
    {
        StoryProgressionEngine.UnlockAllCampaignProgression(game, db);
        UnlockAllAspects(game, db);
        UnlockAllMentors(game, db);
        UnlockAllCodexSkills(game, db);
        GrantAllMealsAndFishingSupplies(game, db);
        UpgradeAllHavenPlotsToMax(game, db);
    }

    /// <summary>
    /// Sets the active difficulty preset (<c>Story</c> / <c>Normal</c> / <c>Hard</c> / <c>Ironbound</c>).
    /// </summary>
    public static DifficultyPreset SetDifficulty(GameState game, DifficultyPreset preset)
    {
        ArgumentNullException.ThrowIfNull(game);
        game.DifficultyPreset = preset;
        return preset;
    }

    /// <summary>
    /// Cycles difficulty: <c>Story -&gt; Normal -&gt; Hard -&gt; Ironbound -&gt; Story</c>.
    /// </summary>
    public static DifficultyPreset CycleDifficulty(GameState game)
    {
        ArgumentNullException.ThrowIfNull(game);
        DifficultyPreset next = game.DifficultyPreset switch
        {
            DifficultyPreset.Story => DifficultyPreset.Normal,
            DifficultyPreset.Normal => DifficultyPreset.Hard,
            DifficultyPreset.Hard => DifficultyPreset.Ironbound,
            DifficultyPreset.Ironbound => DifficultyPreset.Story,
            _ => DifficultyPreset.Normal
        };

        game.DifficultyPreset = next;
        return next;
    }

    /// <summary>
    /// Sets combat playback speed multiplier (strictly normalized to <c>1</c>, <c>2</c>, or <c>4</c>).
    /// </summary>
    public static int SetCombatSpeed(GameState game, int speedMultiplier)
    {
        ArgumentNullException.ThrowIfNull(game);
        int normalized = speedMultiplier switch
        {
            <= 1 => 1,
            2 => 2,
            >= 4 => 4,
            _ => 2
        };

        game.WorldSlice.CombatSpeedMultiplier = normalized;
        return normalized;
    }

    /// <summary>
    /// Cycles combat speed: <c>1x -&gt; 2x -&gt; 4x -&gt; 1x</c>.
    /// </summary>
    public static int CycleCombatSpeed(GameState game)
    {
        ArgumentNullException.ThrowIfNull(game);
        int next = game.WorldSlice.CombatSpeedMultiplier switch
        {
            1 => 2,
            2 => 4,
            _ => 1
        };

        game.WorldSlice.CombatSpeedMultiplier = next;
        return next;
    }

    /// <summary>
    /// Sets <see cref="GameState.IsNgPlus"/> and synchronizes <see cref="WorldSliceState.NgPlusVaultUnlocked"/>.
    /// </summary>
    public static bool SetNgPlus(GameState game, bool isNgPlus)
    {
        ArgumentNullException.ThrowIfNull(game);
        game.IsNgPlus = isNgPlus;
        game.WorldSlice.NgPlusVaultUnlocked = isNgPlus;
        return isNgPlus;
    }

    /// <summary>
    /// Toggles <see cref="GameState.IsNgPlus"/> and <see cref="WorldSliceState.NgPlusVaultUnlocked"/>.
    /// </summary>
    public static bool ToggleNgPlus(GameState game)
    {
        ArgumentNullException.ThrowIfNull(game);
        return SetNgPlus(game, !game.IsNgPlus);
    }

    /// <summary>
    /// Toggles the F1 Neutral RNG (0.5) deterministic lock.
    /// </summary>
    public static bool SetNeutralRng(GameState game, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(game);
        game.UseNeutralRng = enabled;
        return enabled;
    }

    /// <summary>
    /// Toggles verbose exact combat formula logging in telemetry.
    /// </summary>
    public static bool SetShowExactMathLog(GameState game, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(game);
        game.ShowExactMathLog = enabled;
        return enabled;
    }

    /// <summary>
    /// Resets a moral choice node (default <c>choice_reliquary_seal</c>) and clears its ending flags
    /// so both moral branches can be playtested rapidly.
    /// </summary>
    public static bool ResetMoralChoice(
        GameState game,
        BalanceDatabase db,
        string choiceId = "choice_reliquary_seal")
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (!db.MoralChoices.TryGetValue(choiceId, out MoralChoiceDefinition? choice))
        {
            return false;
        }

        game.WorldSlice.EnsureCollectionsNormalized();
        game.WorldSlice.MoralChoicesByNode.Remove(choice.Id);
        game.WorldSlice.ClaimedMoralChoiceBondNodeIds.Remove(choice.Id);
        game.WorldSlice.ClaimedMoralChoiceRewardsByNode.Remove(choice.Id);
        for (int i = 0; i < choice.Options.Count; i++)
        {
            MoralChoiceOptionDefinition option = choice.Options[i];
            game.WorldSlice.EndingFlags.Remove(option.EndingFlag);
            if (string.Equals(game.WorldSlice.SelectedMoralChoiceId, option.Id, StringComparison.Ordinal))
            {
                game.WorldSlice.SelectedMoralChoiceId = null;
            }
        }

        return true;
    }

    /// <summary>
    /// Synchronizes an active <see cref="CombatState"/> difficulty preset with <see cref="GameState.DifficultyPreset"/>
    /// so mid-combat F1 difficulty switches immediately take effect (including Ironbound Collapse).
    /// </summary>
    public static void SyncActiveCombatDifficulty(GameState game, CombatState? combat)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (combat is null)
        {
            return;
        }

        combat.DifficultyPreset = game.DifficultyPreset;
    }

    /// <summary>
    /// Synchronizes an active <see cref="CombatState"/> after <see cref="FullRestoreParty"/>: clears
    /// <see cref="DragonTransformState.IsDrained"/> and <see cref="StatusId.StatusDrained"/>, recomputes
    /// hero EffectiveMaxHP/MaxAP (preserving active Dragon scaling), restores full HP/AP, and clears
    /// active/reserved Strain (plus Strain-costing queued orders) when <paramref name="clearDelveStrain"/> is true.
    /// </summary>
    public static void SyncActiveCombatFullRestore(
        GameState game,
        BalanceDatabase db,
        CombatState? combat,
        bool clearDelveStrain = false)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (combat is null)
        {
            return;
        }

        combat.Dragon.IsDrained = false;

        for (int i = 0; i < combat.Heroes.Count; i++)
        {
            CombatantState c = combat.Heroes[i];
            c.Statuses.RemoveAll(s => s.StatusId == StatusId.StatusDrained);

            HeroRuntimeState? runtime = game.Party.GetHero(c.DefinitionId);
            if (runtime is not null)
            {
                HeroCombatStatSnapshot snap = HeroStatCalculator.ComputeCombatSnapshot(
                    db, game, runtime, combat, combatant: c, includeFormation: false, includeRelayInheritance: false);

                c.MaxHp = snap.BaseStats.Hp + snap.EquipmentBonuses.Hp;
                if (c.IsDragon && combat.Dragon.IsActive)
                {
                    combat.Dragon.HumanSavedMaxHp = snap.HumanEffectiveMaxHp;
                    combat.Dragon.DragonMaxHp = snap.EffectiveMaxHp;
                    c.EffectiveMaxHp = snap.EffectiveMaxHp;
                    c.CurrentHp = c.EffectiveMaxHp;
                    combat.Dragon.DragonCurrentHp = c.CurrentHp;
                }
                else
                {
                    c.EffectiveMaxHp = snap.HumanEffectiveMaxHp;
                    c.CurrentHp = c.EffectiveMaxHp;
                }

                c.MaxAp = snap.EffectiveMaxAp;
                c.CurrentAp = c.MaxAp;
            }
            else
            {
                c.CurrentHp = c.EffectiveMaxHp;
                c.CurrentAp = c.MaxAp;
            }
        }

        if (combat.Dragon.IsActive && !string.IsNullOrWhiteSpace(combat.Dragon.BondPartnerId))
        {
            combat.Dragon.BondPartnerSavedHpPct = 1.0;
        }

        if (clearDelveStrain)
        {
            combat.ActiveStrain = 0;
            combat.ReservedStrain = 0;
            combat.QueuedReserveVent = null;
            if (combat.QueuedFrontOrders is not null)
            {
                for (int s = 0; s < combat.QueuedFrontOrders.Length; s++)
                {
                    if (combat.QueuedFrontOrders[s]?.ReservedStrainCost > 0)
                    {
                        combat.QueuedFrontOrders[s] = null;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Recomputes in-combat hero stats, MaxHP, EffectiveMaxHP (preserving Dragon scaling), and MaxAP
    /// from <see cref="GameState.Party"/> (e.g., after mid-combat F1 <see cref="SetPartyLevel"/>).
    /// </summary>
    public static void SyncActiveCombatPartyStats(
        GameState game,
        BalanceDatabase db,
        CombatState? combat,
        bool restoreFullHpAp = true)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (combat is null)
        {
            return;
        }

        for (int i = 0; i < combat.Heroes.Count; i++)
        {
            CombatantState c = combat.Heroes[i];
            HeroRuntimeState? runtime = game.Party.GetHero(c.DefinitionId);
            if (runtime is null)
            {
                continue;
            }

            HeroCombatStatSnapshot snap = HeroStatCalculator.ComputeCombatSnapshot(
                db, game, runtime, combat, combatant: c, includeFormation: false, includeRelayInheritance: false);

            c.Level = runtime.Level;
            c.MaxHp = snap.BaseStats.Hp + snap.EquipmentBonuses.Hp;
            c.MaxAp = snap.EffectiveMaxAp;
            c.Pwr = snap.BaseStats.Pwr + snap.EquipmentBonuses.Pwr;
            c.Def = snap.BaseStats.Def + snap.EquipmentBonuses.Def;
            c.Int = snap.BaseStats.Int + snap.EquipmentBonuses.Int;
            c.Mdef = snap.BaseStats.Mdef + snap.EquipmentBonuses.Mdef;
            c.Agl = snap.BaseStats.Agl + snap.EquipmentBonuses.Agl;
            c.Lck = snap.BaseStats.Lck + snap.EquipmentBonuses.Lck;
            c.EquipmentWeight = snap.EffectiveWeight;
            c.BackRowCpRate = snap.EffectiveBackRowCpRate;

            if (c.IsDragon && combat.Dragon.IsActive)
            {
                combat.Dragon.HumanSavedMaxHp = snap.HumanEffectiveMaxHp;
                combat.Dragon.DragonMaxHp = snap.EffectiveMaxHp;
                c.EffectiveMaxHp = snap.EffectiveMaxHp;
                c.CurrentHp = restoreFullHpAp ? c.EffectiveMaxHp : Math.Clamp(c.CurrentHp, 0, c.EffectiveMaxHp);
                combat.Dragon.DragonCurrentHp = c.CurrentHp;
            }
            else
            {
                c.EffectiveMaxHp = snap.HumanEffectiveMaxHp;
                c.CurrentHp = restoreFullHpAp ? c.EffectiveMaxHp : Math.Clamp(c.CurrentHp, 0, c.EffectiveMaxHp);
            }

            c.CurrentAp = restoreFullHpAp ? c.MaxAp : Math.Clamp(c.CurrentAp, 0, c.MaxAp);
        }

        if (restoreFullHpAp && combat.Dragon.IsActive && !string.IsNullOrWhiteSpace(combat.Dragon.BondPartnerId))
        {
            combat.Dragon.BondPartnerSavedHpPct = 1.0;
        }
    }

    /// <summary>
    /// Synchronizes an active <see cref="CombatState"/> progression flags, difficulty, and any newly
    /// recruited party heroes missing from <see cref="CombatState.Heroes"/> (preserving existing combat slots).
    /// </summary>
    public static int SyncActiveCombatPartyRosterAndProgression(
        GameState game,
        BalanceDatabase db,
        CombatState? combat)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(db);

        if (combat is null)
        {
            return 0;
        }

        combat.BoundProgression = game.Progression;
        combat.AllowReserveLanes = game.Progression.HasFeature(CanonicalFeatureFlags.ReserveLanes);
        combat.AllowElementalCombos = game.Progression.HasFeature(CanonicalFeatureFlags.ElementalCombos);
        combat.AllowKithResonance = game.Progression.HasFeature(CanonicalFeatureFlags.KithResonance);
        combat.DifficultyPreset = game.DifficultyPreset;

        game.Party.EnsureSlotArraysNormalized();

        if (combat.FrontIndices is null || combat.FrontIndices.Length != PartyState.SlotsPerRow)
        {
            int[] resized = [PartyState.EmptySlot, PartyState.EmptySlot, PartyState.EmptySlot];
            if (combat.FrontIndices is not null)
            {
                for (int s = 0; s < Math.Min(PartyState.SlotsPerRow, combat.FrontIndices.Length); s++)
                {
                    resized[s] = combat.FrontIndices[s];
                }
            }

            combat.FrontIndices = resized;
        }

        if (combat.BackIndices is null || combat.BackIndices.Length != PartyState.SlotsPerRow)
        {
            int[] resized = [PartyState.EmptySlot, PartyState.EmptySlot, PartyState.EmptySlot];
            if (combat.BackIndices is not null)
            {
                for (int b = 0; b < Math.Min(PartyState.SlotsPerRow, combat.BackIndices.Length); b++)
                {
                    resized[b] = combat.BackIndices[b];
                }
            }

            combat.BackIndices = resized;
        }

        var existingHeroIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < combat.Heroes.Count; i++)
        {
            existingHeroIds.Add(combat.Heroes[i].DefinitionId);
        }

        int added = 0;
        for (int i = 0; i < game.Party.Heroes.Count; i++)
        {
            HeroRuntimeState heroRuntime = game.Party.Heroes[i];
            if (existingHeroIds.Contains(heroRuntime.HeroId) ||
                !db.Heroes.TryGetValue(heroRuntime.HeroId, out HeroDefinition? heroDef))
            {
                continue;
            }

            int assignedSlot = FindFirstOpenCombatSlot(combat);
            if (assignedSlot == PartyState.EmptySlot)
            {
                break;
            }

            HeroCombatStatSnapshot snap = HeroStatCalculator.ComputeCombatSnapshot(
                db, game, heroRuntime, combat, combatant: null, includeFormation: false, includeRelayInheritance: false);

            var combatant = new CombatantState
            {
                Id = heroDef.Id,
                DefinitionId = heroDef.Id,
                DisplayName = heroDef.Name,
                IsPlayer = true,
                IsBoss = false,
                SlotIndex = assignedSlot,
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
                ElementAffinities = HeroStatCalculator.BuildHumanElementAffinities(db, game, combat)
            };

            if (heroRuntime.HasDrained)
            {
                StatusEngine.ApplyStatus(combatant, StatusId.StatusDrained, duration: -1, sourceActorId: "delve_carryover");
                if (string.Equals(heroDef.Id, HeroStatCalculator.KaelHeroId, StringComparison.Ordinal))
                {
                    combat.Dragon.IsDrained = true;
                }
            }

            int heroListIdx = combat.Heroes.Count;
            combat.Heroes.Add(combatant);
            existingHeroIds.Add(heroRuntime.HeroId);

            if (assignedSlot < PartyState.SlotsPerRow)
            {
                combat.FrontIndices[assignedSlot] = heroListIdx;
            }
            else
            {
                combat.BackIndices[assignedSlot - PartyState.SlotsPerRow] = heroListIdx;
            }

            added++;
        }

        return added;
    }

    private static int FindFirstOpenCombatSlot(CombatState combat)
    {
        for (int s = 0; s < PartyState.SlotsPerRow; s++)
        {
            int idx = combat.FrontIndices[s];
            if (idx < 0 || idx >= combat.Heroes.Count)
            {
                return s;
            }
        }

        for (int b = 0; b < PartyState.SlotsPerRow; b++)
        {
            int idx = combat.BackIndices[b];
            if (idx < 0 || idx >= combat.Heroes.Count)
            {
                return b + PartyState.SlotsPerRow;
            }
        }

        return PartyState.EmptySlot;
    }

    /// <summary>
    /// Serializes a complete deterministic JSON snapshot of <paramref name="game"/>.
    /// </summary>
    public static string SaveSnapshot(GameState game)
    {
        ArgumentNullException.ThrowIfNull(game);
        return game.ToJson(indented: false);
    }

    /// <summary>
    /// Restores a complete <see cref="GameState"/> from a serialized JSON snapshot.
    /// </summary>
    public static GameState LoadSnapshot(string snapshotJson)
    {
        return GameState.FromJson(snapshotJson);
    }

    /// <summary>
    /// Saves a named in-memory JSON snapshot slot on this debug service instance and returns the JSON payload.
    /// </summary>
    public string SaveNamedSnapshot(string slotName, GameState game)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(slotName);
        ArgumentNullException.ThrowIfNull(game);

        string json = SaveSnapshot(game);
        _namedSnapshots[slotName] = json;
        return json;
    }

    /// <summary>
    /// Loads a previously saved named snapshot slot as a fresh <see cref="GameState"/> clone,
    /// or returns <c>null</c> if the slot does not exist.
    /// </summary>
    public GameState? LoadNamedSnapshot(string slotName)
    {
        if (string.IsNullOrWhiteSpace(slotName) || !_namedSnapshots.TryGetValue(slotName, out string? json))
        {
            return null;
        }

        return LoadSnapshot(json);
    }

    /// <summary>
    /// Lists all currently stored named snapshot slot identifiers.
    /// </summary>
    public IReadOnlyList<string> GetNamedSnapshotSlots() =>
        _namedSnapshots.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Removes a named snapshot slot.
    /// </summary>
    public bool DeleteNamedSnapshot(string slotName) =>
        !string.IsNullOrWhiteSpace(slotName) && _namedSnapshots.Remove(slotName);

    /// <summary>
    /// Hot-reloads all 8 <c>data/*.json</c> balance tables from <paramref name="dataDirectory"/> without throwing.
    /// </summary>
    public static BalanceReloadResult ReloadBalanceDatabase(string dataDirectory) =>
        BalanceDataLoader.ReloadFromDirectory(dataDirectory);

    /// <summary>
    /// Hot-reloads <see cref="CurrentDatabase"/> from <paramref name="dataDirectory"/> (defaulting to
    /// <c>CurrentDatabase.SourceDirectory</c>), preserving the previous valid database on any JSON/validation error.
    /// </summary>
    public BalanceReloadResult HotReloadCurrentDatabase(string? dataDirectory = null)
    {
        string? dir = !string.IsNullOrWhiteSpace(dataDirectory)
            ? dataDirectory
            : CurrentDatabase?.SourceDirectory;

        if (string.IsNullOrWhiteSpace(dir))
        {
            return BalanceReloadResult.Fail(["No data directory provided and CurrentDatabase has not been initialized."]);
        }

        BalanceReloadResult result = BalanceDataLoader.ReloadFromDirectory(dir);
        if (result.Success && result.Database is not null)
        {
            CurrentDatabase = result.Database;
        }

        return result;
    }
}
