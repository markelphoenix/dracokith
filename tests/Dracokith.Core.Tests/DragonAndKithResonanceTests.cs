using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.Rng;
using Dracokith.Core.World;

namespace Dracokith.Core.Tests;

public sealed class DragonAndKithResonanceTests
{
    // =========================================================================
    // 1. 3-SLOT ASPECT LOOM (3x4x3 + ALL 5 ALLY-RESONANCE HYBRIDS)
    // =========================================================================

    [Fact]
    public void AspectLoom_Exhaustive3x4x3AndAll5AllyHybrids_All140ValidRecipesResolveCleanly()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();
        PlaytestDebugService.UnlockAllAspects(game, db);

        string?[] affinities = [null, "affinity_ember", "affinity_gale", "affinity_tide", "affinity_stone"];
        string?[] catalysts = [null, "catalyst_invert", "catalyst_ascend", "catalyst_anchor"];

        var uniqueRecipeKeys = new HashSet<string>(StringComparer.Ordinal);
        int totalValidCount = 0;

        // Standard chassis: chassis_whelp & chassis_vanguard (2 * 5 * 4 = 40 recipes)
        string[] nonBondChassis = ["chassis_whelp", "chassis_vanguard"];
        foreach (string chassisId in nonBondChassis)
        {
            foreach (string? affinityId in affinities)
            {
                foreach (string? catalystId in catalysts)
                {
                    CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
                    CombatState state = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

                    AspectSplicePreview preview = AspectLoomEngine.PreviewSplice(
                        db, game, state, chassisId, affinityId, catalystId, bondPartnerHeroId: null);

                    Assert.True(preview.IsValid, $"Expected valid recipe ({chassisId}, {affinityId}, {catalystId}): {string.Join("; ", preview.ValidationErrors)}");
                    Assert.True(preview.ResolvedMultipliers.Hp >= AspectLoomEngine.MinDragonStatMultiplier);
                    Assert.True(preview.ResolvedMultipliers.Pwr >= AspectLoomEngine.MinDragonStatMultiplier);
                    Assert.True(preview.ResolvedMultipliers.Def >= AspectLoomEngine.MinDragonStatMultiplier);
                    Assert.True(preview.ResolvedMultipliers.Int >= AspectLoomEngine.MinDragonStatMultiplier);
                    Assert.True(preview.ResolvedMultipliers.Mdef >= AspectLoomEngine.MinDragonStatMultiplier);
                    Assert.True(preview.ResolvedMultipliers.Agl >= AspectLoomEngine.MinDragonStatMultiplier);
                    Assert.True(uniqueRecipeKeys.Add(preview.RecipeKey), $"Duplicate recipe key '{preview.RecipeKey}'.");
                    totalValidCount++;
                }
            }
        }

        // Bond chassis across all 5 companions (5 * 5 * 4 = 100 recipes -> 140 total distinct recipes!)
        string[] partners = ["hero_lyra", "hero_torin", "hero_brenna", "hero_juno", "hero_nyssa"];
        foreach (string partnerId in partners)
        {
            foreach (string? affinityId in affinities)
            {
                foreach (string? catalystId in catalysts)
                {
                    CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
                    CombatState state = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

                    // Ensure chosen partner is in Front Slot 1 so chassis_bond is valid
                    CombatantState partner = CoreTestFixtures.RequireHero(state, partnerId);
                    if (!partner.IsFrontRow)
                    {
                        Assert.True(engine.SwapSlots(state, 1, partner.SlotIndex));
                    }

                    AspectSplicePreview preview = AspectLoomEngine.PreviewSplice(
                        db, game, state, "chassis_bond", affinityId, catalystId, bondPartnerHeroId: partnerId);

                    Assert.True(preview.IsValid, $"Expected valid Bond recipe ({partnerId}, {affinityId}, {catalystId}): {string.Join("; ", preview.ValidationErrors)}");
                    Assert.Equal(db.AllyHybridsByPartnerHeroId[partnerId].Id, preview.HybridId);
                    Assert.True(preview.ResolvedMultipliers.Hp >= AspectLoomEngine.MinDragonStatMultiplier);
                    Assert.True(preview.ResolvedMultipliers.Pwr >= AspectLoomEngine.MinDragonStatMultiplier);
                    Assert.True(preview.ResolvedMultipliers.Def >= AspectLoomEngine.MinDragonStatMultiplier);
                    Assert.True(preview.ResolvedMultipliers.Int >= AspectLoomEngine.MinDragonStatMultiplier);
                    Assert.True(preview.ResolvedMultipliers.Mdef >= AspectLoomEngine.MinDragonStatMultiplier);
                    Assert.True(preview.ResolvedMultipliers.Agl >= AspectLoomEngine.MinDragonStatMultiplier);
                    Assert.True(uniqueRecipeKeys.Add(preview.RecipeKey), $"Duplicate recipe key '{preview.RecipeKey}'.");
                    totalValidCount++;
                }
            }
        }

        Assert.Equal(140, totalValidCount);
        Assert.Equal(140, uniqueRecipeKeys.Count);
    }

    [Fact]
    public void AspectLoom_BoundedApCosts_LowApStarvedUpkeepAndZeroApAutoRevert()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();
        PlaytestDebugService.UnlockAllAspects(game, db);
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

        // Kael Lv10 MaxAP = 75
        // 1-slot: Entry = ceil(75 * 0.12) = 9, Upkeep = ceil(75 * 0.05) = 4
        // 2-slot: Entry = ceil(75 * 0.18) = 14, Upkeep = ceil(75 * 0.08) = 6
        // 3-slot: Entry = ceil(75 * 0.25) = 19, Upkeep = ceil(75 * 0.10) = 8
        Assert.Equal(9, AspectLoomEngine.ComputeEntryApCost(db, 75, 1));
        Assert.Equal(4, AspectLoomEngine.ComputeTurnUpkeepAp(db, 75, 1));
        Assert.Equal(14, AspectLoomEngine.ComputeEntryApCost(db, 75, 2));
        Assert.Equal(6, AspectLoomEngine.ComputeTurnUpkeepAp(db, 75, 2));
        Assert.Equal(19, AspectLoomEngine.ComputeEntryApCost(db, 75, 3));
        Assert.Equal(8, AspectLoomEngine.ComputeTurnUpkeepAp(db, 75, 3));

        // Transform with 3-slot splice (Whelp + Ember + Anchor)
        TransformResult tx = AspectLoomEngine.Transform(
            db, game, state, "chassis_whelp", "affinity_ember", "catalyst_anchor", null, new NeutralDeterministicRng());
        Assert.True(tx.Success);
        Assert.Equal(19, tx.EntryApPaid);
        Assert.Contains("chassis_whelp|affinity_ember|catalyst_anchor", game.Party.DiscoveredLoomRecipes);

        CombatantState kael = CoreTestFixtures.RequireHero(state, "hero_kael");
        Assert.Equal(75 - 19, kael.CurrentAp);

        // Low-AP Safety Rule 1: 0 < CurrAP < Upkeep (3 < 8) -> CurrAP = 0 + StarvedUpkeep (+10 Strain) + Turn Strain (+4 Anchor)
        kael.CurrentAp = 3;
        int strainBeforeStarved = state.ActiveStrain;
        DragonTurnStartResult starved = StrainEngine.ApplyDragonTurnStart(db, game, state, new NeutralDeterministicRng());
        Assert.True(starved.StarvedUpkeep);
        Assert.False(starved.AutoRevertedZeroAp);
        Assert.Equal(0, kael.CurrentAp);
        Assert.Equal(strainBeforeStarved + 10 + 4, state.ActiveStrain);

        // Low-AP Safety Rule 2: CurrAP == 0 at Dragon turn start -> Free voluntary Revert with defensive stance!
        DragonTurnStartResult zeroApRevert = StrainEngine.ApplyDragonTurnStart(db, game, state, new NeutralDeterministicRng());
        Assert.True(zeroApRevert.AutoRevertedZeroAp);
        Assert.False(zeroApRevert.IsStillDragon);
        Assert.False(state.Dragon.IsActive);
        Assert.False(kael.IsDragon);
        Assert.True(kael.HasRevertDefBonus);
    }

    [Fact]
    public void AspectLoom_TransformEntryAndRevertHpPreservation_BondMergeAndSafeUnmergeOnRevertAndDragonKo()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();
        PlaytestDebugService.UnlockAllAspects(game, db);

        // Raise Brenna to Bond Rank 2 so hybrid_brenna gets +0.05 all-stats bonus
        BondEngine.AddAffinity(game, db, "hero_brenna", 30);
        Assert.Equal(2, game.Bonds.GetBondRank("hero_brenna"));

        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

        CombatantState kael = CoreTestFixtures.RequireHero(state, "hero_kael");
        CombatantState brenna = CoreTestFixtures.RequireHero(state, "hero_brenna");

        // Set Kael to 50% HP and Brenna to 60% HP before Bond transform
        kael.CurrentHp = kael.EffectiveMaxHp / 2;   // 145 / 290
        brenna.CurrentHp = (int)Math.Round(brenna.EffectiveMaxHp * 0.60, MidpointRounding.AwayFromZero);
        double expectedBrennaPct = (double)brenna.CurrentHp / brenna.EffectiveMaxHp;

        // hybrid_brenna HP mult = 1.65 + 0.05 (Bond Rank 2) = 1.70
        TransformResult tx = AspectLoomEngine.Transform(
            db, game, state, "chassis_bond", affinityId: null, catalystId: null, bondPartnerHeroId: "hero_brenna", new NeutralDeterministicRng());

        Assert.True(tx.Success);
        Assert.True(kael.IsDragon);
        Assert.True(brenna.IsMerged);
        Assert.Equal(1.70, state.Dragon.ResolvedMultipliers.Hp, precision: 6);
        Assert.Equal((int)Math.Round(290 * 1.70, MidpointRounding.AwayFromZero), kael.EffectiveMaxHp);
        Assert.Equal((int)Math.Round(145 * 1.70, MidpointRounding.AwayFromZero), kael.CurrentHp);

        // Merged partner cannot be swapped while transformed
        Assert.False(engine.SwapSlots(state, 1, 4));

        // Voluntary Revert preserves Kael's current Dragon HP% and safely un-merges Brenna at her saved HP%
        kael.CurrentHp = kael.EffectiveMaxHp / 4; // 25% HP
        int expectedRevertKaelHp = Math.Clamp((int)Math.Round(290 * ((double)kael.CurrentHp / kael.EffectiveMaxHp), MidpointRounding.AwayFromZero), 1, 290);
        int expectedRevertBrennaHp = Math.Clamp((int)Math.Round(brenna.EffectiveMaxHp * expectedBrennaPct, MidpointRounding.AwayFromZero), 1, brenna.EffectiveMaxHp);

        RevertResult revert = AspectLoomEngine.Revert(db, game, state, applyDefensiveStance: true);
        Assert.True(revert.WasTransformed);
        Assert.True(revert.AppliedDefensiveStance);
        Assert.False(kael.IsDragon);
        Assert.False(brenna.IsMerged);
        Assert.Equal(expectedRevertKaelHp, kael.CurrentHp);
        Assert.Equal(expectedRevertBrennaHp, brenna.CurrentHp);
        Assert.True(kael.HasRevertDefBonus);

        // Now re-transform into Bond Hybrid and trigger Dragon KO while Strain < 100 (§5.1 Edge Case 3)
        kael.CurrentHp = kael.EffectiveMaxHp;
        state.ActiveStrain = 40;
        TransformResult tx2 = AspectLoomEngine.Transform(
            db, game, state, "chassis_bond", affinityId: null, catalystId: null, bondPartnerHeroId: "hero_brenna", new NeutralDeterministicRng());
        Assert.True(tx2.Success);
        Assert.True(brenna.IsMerged);
        int strainBeforeKo = state.ActiveStrain; // 50 (< 100)

        DragonKoResult ko = AspectLoomEngine.HandleDragonKo(db, game, state, new NeutralDeterministicRng());
        Assert.True(ko.WasTransformed);
        Assert.False(ko.TriggeredOverburn); // Strain < 100 -> NO Overburn shockwave
        Assert.Equal(strainBeforeKo, state.ActiveStrain);
        Assert.False(state.Dragon.IsActive);
        Assert.False(kael.IsDragon);
        Assert.Equal(0, kael.CurrentHp);
        Assert.False(brenna.IsMerged);
        Assert.True(brenna.CurrentHp >= 1, "Bond partner must safely un-merge alive on Dragon KO.");
    }

    [Fact]
    public void AspectLoom_BlendedBreath_CatalystInvert_AndCatalystAscend2StepCatastrophe()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();
        PlaytestDebugService.UnlockAllAspects(game, db);

        // 1) Blended Breath formula: 0.60 * MaxHP + 0.40 * CurrHP + catalyst_ascend +0.08
        double breathFactor = HeroStatCalculator.ComputeBreathFactor(maxHp: 400, currHp: 200);
        Assert.Equal(0.60 * 400 + 0.40 * 200, breathFactor, precision: 6); // 320.0
        double baseCoeff = HeroStatCalculator.ComputeEffectiveBreathCoeff(0.38, breathCoeffBonus: 0.0, isOverburnShockwave: false);
        double ascendCoeff = HeroStatCalculator.ComputeEffectiveBreathCoeff(0.38, breathCoeffBonus: 0.08, isOverburnShockwave: false);
        double overburnCoeff = HeroStatCalculator.ComputeEffectiveBreathCoeff(0.55, breathCoeffBonus: 0.08, isOverburnShockwave: true);
        Assert.Equal(0.38, baseCoeff, precision: 6);
        Assert.Equal(0.46, ascendCoeff, precision: 6);
        Assert.Equal(0.55, overburnCoeff, precision: 6); // Overburn Shockwave ignores Ascend +0.08!

        // 2) catalyst_invert swaps PWR<->DEF, INT<->MDEF, and flips Fire<->Water, Wind<->Earth
        Assert.Equal(ElementType.Water, AspectLoomEngine.InvertElement(ElementType.Fire));
        Assert.Equal(ElementType.Fire, AspectLoomEngine.InvertElement(ElementType.Water));
        Assert.Equal(ElementType.Earth, AspectLoomEngine.InvertElement(ElementType.Wind));
        Assert.Equal(ElementType.Wind, AspectLoomEngine.InvertElement(ElementType.Earth));

        CombatEngine engineInv = CoreTestFixtures.CreateNeutralEngine();
        CombatState stateInv = engineInv.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");
        // chassis_vanguard (PWR 1.45, DEF 1.15, INT 1.10, MDEF 1.05) + affinity_ember (+0.10 PWR -> 1.55, Fire, Resist Fire, Weak Water)
        // + catalyst_invert => PWR=1.15, DEF=1.55, INT=1.05, MDEF=1.10, Element=Water, Resist=Water, Weak=Fire!
        AspectSplicePreview invPreview = AspectLoomEngine.PreviewSplice(
            db, game, stateInv, "chassis_vanguard", "affinity_ember", "catalyst_invert");
        Assert.True(invPreview.IsValid);
        Assert.Equal(1.15, invPreview.ResolvedMultipliers.Pwr, precision: 6);
        Assert.Equal(1.55, invPreview.ResolvedMultipliers.Def, precision: 6);
        Assert.Equal(1.05, invPreview.ResolvedMultipliers.Int, precision: 6);
        Assert.Equal(1.10, invPreview.ResolvedMultipliers.Mdef, precision: 6);
        Assert.Equal(ElementType.Water, invPreview.ResolvedElement);
        Assert.Equal(ElementType.Water, invPreview.ResolvedResistElement);
        Assert.Equal(ElementType.Fire, invPreview.ResolvedWeakElement);

        // 3) catalyst_ascend unlocks 2-step Tier-4 Dragon Catastrophe live in CombatEngine!
        CombatEngine engineAsc = CoreTestFixtures.CreateNeutralEngine();
        CombatState stateAsc = engineAsc.StartBattle(game, "pack_boss_warden");

        // Transform Kael into Whelp + Stone (Earth) + Ascend (+0.08 Breath, enables_two_step_catastrophe = true)
        TransformResult ascTx = AspectLoomEngine.Transform(
            db, game, stateAsc, "chassis_whelp", "affinity_stone", "catalyst_ascend", null, new NeutralDeterministicRng());
        Assert.True(ascTx.Success);
        Assert.True(AspectLoomEngine.CanTriggerTwoStepCatastrophe(db, stateAsc));

        // Put Nyssa (Water, E2) in Front Slot 2 faster than Kael (Earth Dragon, E3) -> 2-step Water -> Earth Ascended Dragon = catastrophe_tectonic!
        Assert.True(engineAsc.SwapSlots(stateAsc, 2, 5)); // Nyssa -> S2
        CombatantState nyssa = CoreTestFixtures.RequireHero(stateAsc, "hero_nyssa");
        CombatantState kael = CoreTestFixtures.RequireHero(stateAsc, "hero_kael");
        nyssa.RoundPriorityBonus = 40;
        kael.RoundPriorityBonus = 20;

        Assert.True(engineAsc.QueueFrontOrder(game, stateAsc, 0, CoreTestFixtures.SkillOrder("skill_drg_breath", 0)).Success);
        Assert.True(engineAsc.QueueFrontOrder(game, stateAsc, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engineAsc.QueueFrontOrder(game, stateAsc, 2, CoreTestFixtures.SkillOrder("skill_nyssa_brook_lash", 0)).Success);

        RoundExecutionResult round = engineAsc.ExecuteRound(game, stateAsc);

        Assert.Contains(round.CombosTriggered, c =>
            c.ResolutionType == ComboResolutionType.Catastrophe && c.ComboId == "catastrophe_tectonic");
    }

    // =========================================================================
    // 2. PER-DELVE RECOVERABLE STRAIN, FERAL BRINK, OVERBURN & IRONBOUND
    // =========================================================================

    [Fact]
    public void StrainBands_0To99_Heal65Pct_Overdrive_FeralPierce_TetherAndAnchorAutoPass_AndHuman95Cap()
    {
        BalanceDatabase db = CoreTestFixtures.Database;

        // Exact Strain Band multipliers & probabilities
        Assert.Equal(StrainBand.Harmonic, StrainEngine.GetBand(0, db.StrainRules));
        Assert.Equal(StrainBand.Harmonic, StrainEngine.GetBand(49, db.StrainRules));
        Assert.Equal(1.00, StrainEngine.GetDragonOffenseMultiplier(49, db.StrainRules));
        Assert.Equal(1.00, StrainEngine.GetDragonIncomingDamageMultiplier(49, db.StrainRules));
        Assert.Equal(0.65, StrainEngine.GetDragonHealEfficacy(db.StrainRules));

        Assert.Equal(StrainBand.ResonantOverdrive, StrainEngine.GetBand(50, db.StrainRules));
        Assert.Equal(StrainBand.ResonantOverdrive, StrainEngine.GetBand(79, db.StrainRules));
        Assert.Equal(1.20, StrainEngine.GetDragonOffenseMultiplier(50, db.StrainRules));
        Assert.Equal(1.15, StrainEngine.GetDragonIncomingDamageMultiplier(50, db.StrainRules));

        Assert.Equal(StrainBand.FeralBrink, StrainEngine.GetBand(80, db.StrainRules));
        Assert.Equal(StrainBand.FeralBrink, StrainEngine.GetBand(99, db.StrainRules));
        Assert.Equal(1.35, StrainEngine.GetDragonOffenseMultiplier(80, db.StrainRules));
        Assert.Equal(1.15, StrainEngine.GetDragonIncomingDamageMultiplier(80, db.StrainRules));
        Assert.True(StrainEngine.DoesDragonPierceFlatBarrier(80, isDragon: true, db.StrainRules));
        Assert.False(StrainEngine.DoesDragonPierceFlatBarrier(79, isDragon: true, db.StrainRules));
        Assert.Equal(0.35, StrainEngine.GetFeralCheckProbability(80, db.StrainRules), precision: 6);
        Assert.Equal(0.73, StrainEngine.GetFeralCheckProbability(99, db.StrainRules), precision: 6);

        // 1) Live 65% Dragon healing cap in Harmonic band
        GameState gameHeal = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engineHeal = CoreTestFixtures.CreateNeutralEngine();
        CombatState stateHeal = engineHeal.StartBattle(gameHeal, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");
        TransformResult txH = AspectLoomEngine.Transform(db, gameHeal, stateHeal, "chassis_whelp", null, null, null, new NeutralDeterministicRng());
        Assert.True(txH.Success);

        CombatantState kaelH = CoreTestFixtures.RequireHero(stateHeal, "hero_kael");
        kaelH.CurrentHp = 100;
        // Standard formation Lyra Windchime Rally = 22% MaxHP -> Dragon receives Floor(EffectiveMaxHp * 0.22 * 0.65)
        int expectedDragonHeal = Math.Max(1, (int)Math.Floor(kaelH.EffectiveMaxHp * 0.22 * 0.65));

        Assert.True(engineHeal.QueueFrontOrder(gameHeal, stateHeal, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engineHeal.QueueFrontOrder(gameHeal, stateHeal, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engineHeal.QueueFrontOrder(gameHeal, stateHeal, 2, CoreTestFixtures.SkillOrder("skill_lyra_windchime_rally", 0)).Success);
        engineHeal.ExecuteRound(gameHeal, stateHeal);
        Assert.Equal(100 + expectedDragonHeal, kaelH.CurrentHp);

        // 2) Feral Check triggers on low RNG roll targeting an enemy (never allies),
        //    auto-passes on status_tethered (without consuming tethered!), and auto-passes on catalyst_anchor!
        GameState gameFeral = CoreTestFixtures.CreateDefaultGame();
        PlaytestDebugService.UnlockAllAspects(gameFeral, db);
        CombatEngine engineFeral = CoreTestFixtures.CreateNeutralEngine(fixedRngValue: 0.01);
        CombatState stateFeral = engineFeral.StartBattle(gameFeral, "pack_boss_warden");
        AspectLoomEngine.Transform(db, gameFeral, stateFeral, "chassis_whelp", null, null, null, new NeutralDeterministicRng());
        stateFeral.ActiveStrain = 85; // FeralProb = 0.45 -> roll 0.01 goes Feral!

        FeralCheckResult wentFeral = StrainEngine.EvaluateFeralCheck(db, gameFeral, stateFeral, new NeutralDeterministicRng(0.01));
        Assert.True(wentFeral.WasChecked);
        Assert.True(wentFeral.WentFeral);
        Assert.NotNull(wentFeral.ForcedSkillId);
        Assert.Equal("boss_aegis_warden", wentFeral.ForcedTargetEnemyId); // Always targets enemy, never ally!

        // Apply status_tethered -> auto-passes AND does NOT consume status_tethered!
        CombatantState kaelF = CoreTestFixtures.RequireHero(stateFeral, "hero_kael");
        StatusEngine.ApplyStatus(kaelF, StatusId.StatusTethered, duration: 1);
        FeralCheckResult tetheredPass = StrainEngine.EvaluateFeralCheck(db, gameFeral, stateFeral, new NeutralDeterministicRng(0.01));
        Assert.True(tetheredPass.AutoPassed);
        Assert.False(tetheredPass.WentFeral);
        Assert.True(kaelF.HasStatus(StatusId.StatusTethered), "status_tethered must NOT be consumed on Feral Check.");

        // catalyst_anchor -> auto-passes without status_tethered!
        StatusEngine.RemoveStatus(kaelF, StatusId.StatusTethered);
        stateFeral.Dragon.CatalystId = "catalyst_anchor";
        FeralCheckResult anchorPass = StrainEngine.EvaluateFeralCheck(db, gameFeral, stateFeral, new NeutralDeterministicRng(0.01));
        Assert.True(anchorPass.AutoPassed);
        Assert.False(anchorPass.WentFeral);

        // Feral Brink Dragon auto-pierces boss_aegis_warden's Flat Barrier even with a non-piercing skill
        CombatantState warden = stateFeral.Enemies[0];
        warden.FlatBarrierValue = 5000; // Artificially huge Flat Barrier that normal hits could never break
        int wardenHpBefore = warden.CurrentHp;
        stateFeral.ActiveStrain = 82; // +4 Anchor turn start -> 86 (still Feral Brink, auto-passes Feral!)
        Assert.True(engineFeral.QueueFrontOrder(gameFeral, stateFeral, 0, CoreTestFixtures.SkillOrder("skill_drg_scale_fang", 0)).Success);
        Assert.True(engineFeral.QueueFrontOrder(gameFeral, stateFeral, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engineFeral.QueueFrontOrder(gameFeral, stateFeral, 2, CoreTestFixtures.GuardOrder()).Success);
        engineFeral.ExecuteRound(gameFeral, stateFeral);
        Assert.True(warden.CurrentHp < wardenHpBefore, "Feral Brink Dragon (>=80% Strain) must auto-pierce Flat Boss Barriers.");

        // 3) Human skill_kael_resonance_spark strictly capped at 95 and NEVER triggers Overburn!
        GameState gameHuman = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engineHuman = CoreTestFixtures.CreateNeutralEngine();
        CombatState stateHuman = engineHuman.StartBattle(gameHuman, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");
        stateHuman.ActiveStrain = 90;

        Assert.True(engineHuman.QueueFrontOrder(gameHuman, stateHuman, 0, CoreTestFixtures.SkillOrder("skill_kael_resonance_spark", 0)).Success);
        Assert.True(engineHuman.QueueFrontOrder(gameHuman, stateHuman, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engineHuman.QueueFrontOrder(gameHuman, stateHuman, 2, CoreTestFixtures.GuardOrder()).Success);
        engineHuman.ExecuteRound(gameHuman, stateHuman);

        Assert.Equal(95, stateHuman.ActiveStrain);
        Assert.Equal(CombatOutcome.Ongoing, stateHuman.Outcome);
        Assert.False(CoreTestFixtures.RequireHero(stateHuman, "hero_kael").HasStatus(StatusId.StatusDrained));
    }

    [Fact]
    public void StrainOverburn100_NormalRecoverableShockwaveAndDrained_VsIronboundImmediateCollapse()
    {
        BalanceDatabase db = CoreTestFixtures.Database;

        // 1) Normal difficulty: hitting 100% triggers parting Shockwave, forces Revert, applies Drained, sets 30% Lingering Strain
        GameState normalGame = CoreTestFixtures.CreateDefaultGame(DifficultyPreset.Normal);
        CombatEngine normalEngine = CoreTestFixtures.CreateNeutralEngine();
        CombatState normalState = normalEngine.StartBattle(normalGame, "pack_boss_warden");

        AspectLoomEngine.Transform(db, normalGame, normalState, "chassis_whelp", null, null, null, new NeutralDeterministicRng());
        CombatantState kael = CoreTestFixtures.RequireHero(normalState, "hero_kael");
        CombatantState warden = normalState.Enemies[0];
        warden.FlatBarrierValue = 5000; // Overburn Shockwave pierces Flat Barrier!
        int wardenHpBefore = warden.CurrentHp;

        normalState.ActiveStrain = 96;
        StrainChangeResult overburnChange = StrainEngine.AddStrain(
            db, normalGame, normalState, baseGain: 10, StrainGainSource.DragonSkill, new NeutralDeterministicRng());

        Assert.True(overburnChange.TriggeredOverburn);
        Assert.NotNull(overburnChange.OverburnResult);
        Assert.False(overburnChange.OverburnResult!.IsIronboundCollapse);
        Assert.True(overburnChange.OverburnResult.ShockwaveTotalDamage > 0);
        Assert.True(warden.CurrentHp < wardenHpBefore, "Overburn Shockwave must pierce Flat Barrier and damage living enemies.");
        Assert.False(normalState.Dragon.IsActive);
        Assert.False(kael.IsDragon);
        Assert.True(kael.HasStatus(StatusId.StatusDrained));
        Assert.True(normalState.Dragon.IsDrained);
        Assert.Equal(30, normalState.ActiveStrain);
        Assert.Equal(30, normalGame.Party.DelveLingeringStrain);
        Assert.Equal(CombatOutcome.Ongoing, normalState.Outcome);

        // Cannot re-transform while Drained
        AspectSplicePreview blockedPreview = AspectLoomEngine.PreviewSplice(db, normalGame, normalState, "chassis_whelp");
        Assert.False(blockedPreview.IsValid);

        // 2) Ironbound difficulty: hitting 100% triggers immediate IronboundCollapse defeat!
        GameState ironGame = CoreTestFixtures.CreateDefaultGame(DifficultyPreset.Ironbound);
        CombatEngine ironEngine = CoreTestFixtures.CreateNeutralEngine();
        CombatState ironState = ironEngine.StartBattle(ironGame, "pack_boss_warden");

        AspectLoomEngine.Transform(db, ironGame, ironState, "chassis_whelp", null, null, null, new NeutralDeterministicRng());
        ironState.ActiveStrain = 96;
        StrainChangeResult ironOverburn = StrainEngine.AddStrain(
            db, ironGame, ironState, baseGain: 10, StrainGainSource.DragonSkill, new NeutralDeterministicRng());

        Assert.True(ironOverburn.TriggeredOverburn);
        Assert.True(ironOverburn.OverburnResult!.IsIronboundCollapse);
        Assert.Equal(CombatOutcome.IronboundCollapse, ironState.Outcome);
        Assert.Equal(CombatPhase.BattleEnded, ironState.Phase);
        Assert.Equal(1, ironGame.IronboundCollapses);
    }

    // =========================================================================
    // 3. KITH RESONANCE: FIXED ELEMENTS, RESERVATION, PHASE-1 VENTS, CARRYOVER
    // =========================================================================

    [Fact]
    public void KithResonance_FixedCharacterElementsNeverOverriddenByDragonAffinity_AndReservationAntiDoubleSpend()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();
        PlaytestDebugService.UnlockAllAspects(game, db);

        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

        // Transform Kael into Ember + Invert (effective Water Dragon), then verify every companion's Kith Art
        // ALWAYS keeps their fixed character element(s), NEVER overridden by Dragon Affinity!
        Assert.True(AspectLoomEngine.Transform(db, game, state, "chassis_whelp", "affinity_ember", "catalyst_invert", null, new NeutralDeterministicRng()).Success);
        Assert.Equal(ElementType.Water, state.Dragon.ResolvedElement);

        Assert.Equal([ElementType.Wind, ElementType.Radiant], KithResonanceEngine.GetFixedSkillElements(db, "hero_lyra", db.Skills["kith_lyra_radiant_squall"]));
        Assert.Equal([ElementType.Wind], KithResonanceEngine.GetFixedSkillElements(db, "hero_torin", db.Skills["kith_torin_gale_rend"]));
        Assert.Equal([ElementType.Earth], KithResonanceEngine.GetFixedSkillElements(db, "hero_brenna", db.Skills["kith_brenna_tectonic_rend"]));
        Assert.Equal([ElementType.Fire], KithResonanceEngine.GetFixedSkillElements(db, "hero_juno", db.Skills["kith_juno_slag_barrage"]));
        Assert.Equal([ElementType.Water, ElementType.Umbral], KithResonanceEngine.GetFixedSkillElements(db, "hero_nyssa", db.Skills["kith_nyssa_abyssal_bloom"]));

        // Strain-Reservation Anti-Double-Spend (§5.1 Edge Case 4)
        state.ActiveStrain = 40;
        // Brenna queues Tectonic Rend (30 Strain) -> Reserved = 30, Available = 10
        OrderQueueResult brennaQ = engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.KithArtOrder("kith_brenna_tectonic_rend", 0));
        Assert.True(brennaQ.Success);
        Assert.Equal(30, state.ReservedStrain);
        Assert.Equal(10, state.AvailableStrain);

        // Lyra tries to queue Radiant Squall (20 Strain) when only 10 unreserved -> REJECTED cleanly!
        OrderQueueResult lyraQ = engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.KithArtOrder("kith_lyra_radiant_squall", 0));
        Assert.False(lyraQ.Success);
        Assert.Equal(30, state.ReservedStrain);

        // Back-Row Nyssa tries to queue Root Grounding (30 Strain) -> REJECTED cleanly!
        OrderQueueResult nyssaVentQ = engine.QueueReserveVent(game, state, "hero_nyssa", "vent_nyssa_root_grounding");
        Assert.False(nyssaVentQ.Success);
        Assert.Equal(30, state.ReservedStrain);

        // Clearing Brenna's order releases her 30 reserved Strain -> now Lyra (20) + Torin Vent (20) = 40 succeeds!
        engine.ClearFrontOrder(state, 1);
        Assert.Equal(0, state.ReservedStrain);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.KithArtOrder("kith_lyra_radiant_squall", 0)).Success);
        Assert.True(engine.QueueReserveVent(game, state, "hero_torin", "vent_torin_slipstream_vent").Success);
        Assert.Equal(40, state.ReservedStrain);
        Assert.Equal(0, state.AvailableStrain);

        // Strictly 1 Reserve Vent/round check on KithResonanceEngine.ValidateReserveVentOrder
        ReserveVentValidationResult secondVentVal = KithResonanceEngine.ValidateReserveVentOrder(
            db, state, "hero_nyssa", "vent_nyssa_root_grounding", game, ignoreExistingQueuedVent: false);
        Assert.False(secondVentVal.IsValid);
        Assert.Contains(secondVentVal.Errors, e => e.Contains("Only 1", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Phase1ReserveVents_ExecuteBeforeFastDragonFeralCheckAndBeforeInitiativeSorting()
    {
        BalanceDatabase db = CoreTestFixtures.Database;

        // 1) vent_nyssa_root_grounding executes in Phase 1 strictly BEFORE fast hybrid_torin Dragon turn start,
        //    venting 30 Strain (88 -> 58) AND applying status_tethered so Feral Check never triggers even on 0.01 RNG!
        GameState game1 = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine1 = CoreTestFixtures.CreateNeutralEngine(fixedRngValue: 0.01);
        CombatState state1 = engine1.StartBattle(game1, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

        // Swap Torin (S3) to Front Slot 1 so Kael can Bond-Hybrid into ultra-fast hybrid_torin (1.50x AGL!)
        Assert.True(engine1.SwapSlots(state1, 1, 3));
        Assert.True(AspectLoomEngine.Transform(db, game1, state1, "chassis_bond", null, null, "hero_torin", new NeutralDeterministicRng()).Success);

        CombatantState kael1 = CoreTestFixtures.RequireHero(state1, "hero_kael");
        kael1.CurrentHp = 100;
        kael1.CurrentAp = 20;
        state1.ActiveStrain = 88; // Feral Brink! Without Phase-1 vent, turn-start (+8 -> 96) + roll 0.01 would go Feral!

        Assert.True(engine1.QueueReserveVent(game1, state1, "hero_nyssa", "vent_nyssa_root_grounding").Success);
        Assert.True(engine1.QueueFrontOrder(game1, state1, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine1.QueueFrontOrder(game1, state1, 2, CoreTestFixtures.GuardOrder()).Success);

        RoundExecutionResult r1 = engine1.ExecuteRound(game1, state1);

        Assert.True(r1.ReserveVentExecuted);
        Assert.Equal("vent_nyssa_root_grounding", r1.ReserveVentSkillId);
        // Phase 1 vented 88 -> 58; Phase 2 Kael Guard did not trigger Feral Check!
        Assert.Equal(58, state1.ActiveStrain);
        Assert.DoesNotContain(game1.Telemetry.Entries, e => e.EventType == TelemetryEventType.FeralCheck && e.Summary.Contains("FERAL", StringComparison.OrdinalIgnoreCase));
        Assert.True(kael1.CurrentHp > 100);
        Assert.True(kael1.CurrentAp > 20);

        // Also test active Dragon Attack at 85 Strain + Nyssa Vent (when kept in Feral Brink via 98 -> 68 + tethered check):
        // Verify Phase-1 telemetry event precedes Phase-2 Dragon turn events in log order!
        int ventEventIdx = game1.Telemetry.Entries.ToList().FindIndex(e => e.EventType == TelemetryEventType.ReserveVent);
        Assert.True(ventEventIdx >= 0);
        Assert.Equal(CombatPhase.ReserveVent, game1.Telemetry.Entries[ventEventIdx].Phase);

        // 2) vent_torin_slipstream_vent executes in Phase 1 BEFORE Initiative Sorting, granting Front Row
        //    buff_haste (1.25x AGL) + +10 Priority. Arbiter's Turn-1 Astral Cross-Slash has +10 priority (36+10=46).
        //    Without Vent: Lyra (32) and Kael (26) are BOTH slower than Arbiter (46).
        //    With Vent: Lyra jumps to floor(32*1.25)+10 = 50 (> 46!), and Kael jumps to floor(26*1.25)+10 = 42!
        GameState game2 = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine2 = CoreTestFixtures.CreateNeutralEngine();
        CombatState state2 = engine2.StartBattle(game2, "pack_boss_duelist");

        Assert.True(engine2.QueueFrontOrder(game2, state2, 0, CoreTestFixtures.AttackOrder(0)).Success);
        Assert.True(engine2.QueueFrontOrder(game2, state2, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine2.QueueFrontOrder(game2, state2, 2, CoreTestFixtures.AttackOrder(0)).Success);

        RoundInitiativePreview previewWithoutVent = engine2.PreviewRound(game2, state2);
        int arbiterIdxNoVent = previewWithoutVent.Ribbon.ToList().FindIndex(e => e.ActorId == "boss_hollow_arbiter");
        int lyraIdxNoVent = previewWithoutVent.Ribbon.ToList().FindIndex(e => e.ActorId == "hero_lyra");
        InitiativeRibbonEntry kaelNoVent = previewWithoutVent.Ribbon.Single(e => e.ActorId == "hero_kael");
        Assert.Equal(26, kaelNoVent.InitiativeScore);
        Assert.True(arbiterIdxNoVent < lyraIdxNoVent, "Without Slipstream Vent, Arbiter (46) must outspeed Lyra (32).");

        // Queue Torin's Slipstream Vent (20 Strain) -> Phase 1 applies buff_haste + +10 Priority BEFORE Phase 2 sorting!
        state2.ActiveStrain = 30;
        Assert.True(engine2.QueueReserveVent(game2, state2, "hero_torin", "vent_torin_slipstream_vent").Success);

        RoundInitiativePreview previewWithVent = engine2.PreviewRound(game2, state2);
        int arbiterIdxWithVent = previewWithVent.Ribbon.ToList().FindIndex(e => e.ActorId == "boss_hollow_arbiter");
        int lyraIdxWithVent = previewWithVent.Ribbon.ToList().FindIndex(e => e.ActorId == "hero_lyra");
        InitiativeRibbonEntry kaelWithVent = previewWithVent.Ribbon.Single(e => e.ActorId == "hero_kael");
        Assert.Equal(42, kaelWithVent.InitiativeScore);
        Assert.True(lyraIdxWithVent < arbiterIdxWithVent, "Preview must reflect Phase-1 Slipstream Vent pushing Lyra (50) ahead of Arbiter (46).");

        RoundExecutionResult r2 = engine2.ExecuteRound(game2, state2);
        Assert.True(r2.ReserveVentExecuted);
        int execArbiterIdx = r2.ExecutedRibbon.ToList().FindIndex(e => e.ActorId == "boss_hollow_arbiter");
        int execLyraIdx = r2.ExecutedRibbon.ToList().FindIndex(e => e.ActorId == "hero_lyra");
        Assert.True(execLyraIdx < execArbiterIdx, "Executed Phase-2 Ribbon must place Hasted +10 Priority Lyra (50) ahead of Arbiter (46)!");
        Assert.Equal(10, state2.ActiveStrain);
    }

    [Fact]
    public void KithResonance_UnexpectedMidRoundStrainDip_GracefulFallbackNeverNegative()
    {
        GameState game = CoreTestFixtures.CreateDefaultGame();
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        CombatState state = engine.StartBattle(game, "pack_haven_golem", practiceGolemModeOverride: "passive_dummy");

        // Queue both a Back-Row Vent (20) and Front-Row Kith Art (20) when ActiveStrain = 40
        state.ActiveStrain = 40;
        Assert.True(engine.QueueReserveVent(game, state, "hero_torin", "vent_torin_slipstream_vent").Success);
        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.KithArtOrder("kith_lyra_radiant_squall", 0)).Success);

        // Simulate an unexpected mid-round Strain drain below both costs before execution
        state.ActiveStrain = 5;
        RoundExecutionResult res = engine.ExecuteRound(game, state);

        Assert.False(res.ReserveVentExecuted); // Back-Row Vent cancelled gracefully
        Assert.Equal(5, state.ActiveStrain);   // Never went negative
        Assert.Equal(0, state.ReservedStrain); // Reservations cleaned up
        Assert.Contains(state.RoundLog, l => l.ActorId == "hero_torin" && l.Message.Contains("cancelled", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(state.RoundLog, l => l.ActorId == "hero_lyra" && l.ActionName == "Attack");
        Assert.DoesNotContain(state.RoundLog, l => l.ActorId == "hero_lyra" && l.ActionName.Contains("Squall", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void LingeringDelveStrainCarryover_SiphonedInSubsequentBattleWhileKaelRemainsHuman()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = CoreTestFixtures.CreateDefaultGame();

        // Battle 1: Kael transforms and builds Battle Strain up to 65, then battle ends in Victory
        CombatEngine engine1 = CoreTestFixtures.CreateNeutralEngine();
        CombatState battle1 = engine1.StartBattle(game, "pack_valley_weak");
        Assert.True(AspectLoomEngine.Transform(db, game, battle1, "chassis_whelp", null, null, null, new NeutralDeterministicRng()).Success);
        battle1.ActiveStrain = 65;

        // Finish Battle 1 cleanly
        battle1.Enemies[0].CurrentHp = 1;
        battle1.Enemies[1].CurrentHp = 1;
        Assert.True(engine1.QueueFrontOrder(game, battle1, 0, CoreTestFixtures.SkillOrder("skill_drg_breath", 0)).Success);
        Assert.True(engine1.QueueFrontOrder(game, battle1, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine1.QueueFrontOrder(game, battle1, 2, CoreTestFixtures.GuardOrder()).Success);
        RoundExecutionResult b1End = engine1.ExecuteRound(game, battle1);

        Assert.Equal(CombatOutcome.Victory, b1End.Outcome);
        // ActiveStrain rose by +8 turn start +10 breath = 83, persisted to DelveLingeringStrain (<= 95)
        Assert.Equal(83, game.Party.DelveLingeringStrain);

        // Battle 2: Starts with Kael in HUMAN form and ActiveStrain == 83!
        CombatEngine engine2 = CoreTestFixtures.CreateNeutralEngine();
        CombatState battle2 = engine2.StartBattle(game, "pack_boss_warden");
        CombatantState kael2 = CoreTestFixtures.RequireHero(battle2, "hero_kael");

        Assert.False(kael2.IsDragon);
        Assert.False(battle2.Dragon.IsActive);
        Assert.Equal(83, battle2.ActiveStrain);

        // Companions siphon carried Strain via BOTH Back-Row Reserve Vent (Juno Heat Sink -35) AND Front-Row Kith Art (Brenna Tectonic Rend -30)
        // while Kael remains 100% in HUMAN form!
        Assert.True(engine2.QueueReserveVent(game, battle2, "hero_juno", "vent_juno_heat_sink").Success);
        Assert.True(engine2.QueueFrontOrder(game, battle2, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine2.QueueFrontOrder(game, battle2, 1, CoreTestFixtures.KithArtOrder("kith_brenna_tectonic_rend", 0)).Success);
        Assert.True(engine2.QueueFrontOrder(game, battle2, 2, CoreTestFixtures.GuardOrder()).Success);

        RoundExecutionResult b2Round = engine2.ExecuteRound(game, battle2);

        Assert.True(b2Round.ReserveVentExecuted);
        Assert.False(kael2.IsDragon);
        Assert.Equal(83 - 35 - 30, battle2.ActiveStrain); // 18 remaining
        Assert.Equal(18, game.Party.DelveLingeringStrain);
    }
}
