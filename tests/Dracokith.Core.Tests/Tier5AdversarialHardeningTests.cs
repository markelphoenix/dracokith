using System.Text.Json.Nodes;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Dragon;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.World;

namespace Dracokith.Core.Tests;

/// <summary>
/// Permanent Tier 5 white-box adversarial regression suite covering Round 1 Challenger A findings
/// (<c>HIGH-1</c>, <c>HIGH-2</c>, <c>HIGH-3</c>, <c>HIGH-4</c>, <c>MEDIUM-1</c>, <c>LOW-1</c>)
/// and Round 2 Challenger A findings (<c>C2-H01</c>, <c>C2-H02</c>, <c>C2-M02</c>)
/// without modifying the 4 locked baseline Core test files.
/// </summary>
public sealed class Tier5AdversarialHardeningTests
{
    [Fact]
    public void High1_OverburnShockwave_CrossingSwarmqueenPhasePip_TriggersPhase2SummonAndLog()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        GameState game = GameState.CreateVerticalSliceDefault(db);
        PlaytestDebugService.UnlockAllAspects(game, db);

        CombatState state = engine.StartBattle(game, "pack_boss_swarm");
        CombatantState boss = state.Enemies.Single(e => e.DefinitionId == "boss_mire_broodmother");
        foreach (CombatantState enemy in state.Enemies)
        {
            if (enemy.DefinitionId == "enemy_spore_mite")
            {
                enemy.CurrentHp = 0;
            }
        }

        boss.CurrentHp = 900; // Just above 50% (875/1750); Overburn Shockwave crosses 50% Phase Pip.
        Assert.Equal(0, boss.CurrentPhaseIndex);

        TransformResult transform = AspectLoomEngine.Transform(
            db, game, state, "chassis_whelp", "affinity_ember", null, null, engine.Rng);
        Assert.True(transform.Success, string.Join("; ", transform.ValidationErrors));

        state.ActiveStrain = 95; // Turn-Start upkeep pushes Strain to 100 -> Overburn Shockwave.
        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.SkillOrder("skill_drg_breath", 0)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.GuardOrder()).Success);

        engine.ExecuteRound(game, state);

        int aliveMites = state.Enemies.Count(e => e.DefinitionId == "enemy_spore_mite" && e.IsAlive);
        Assert.True(boss.CurrentHp <= boss.EffectiveMaxHp / 2, $"Expected Swarmqueen <= 50% HP after Overburn, got {boss.CurrentHp}/{boss.EffectiveMaxHp}.");
        Assert.Equal(1, boss.CurrentPhaseIndex);
        Assert.Equal(5, state.Enemies.Count);
        Assert.Equal(2, aliveMites);
        Assert.Contains(state.RoundLog, entry =>
            string.Equals(entry.ActorId, boss.Id, StringComparison.Ordinal) &&
            string.Equals(entry.ActionName, "Phase 2", StringComparison.Ordinal));
    }

    [Fact]
    public void High1_DragonKoAt100StrainByPhase3Dot_CrossingWardenPhasePip_TransitionsPhaseAndUpgradesFlatBarrier()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        GameState game = GameState.CreateVerticalSliceDefault(db);
        PlaytestDebugService.UnlockAllAspects(game, db);

        CombatState state = engine.StartBattle(game, "pack_boss_warden");
        CombatantState warden = state.Enemies[0];
        warden.CurrentHp = 1070; // Just above 50% (1050/2100); Dragon-KO Overburn Shockwave crosses 50% Pip.
        Assert.Equal(0, warden.CurrentPhaseIndex);
        Assert.Equal(95, warden.FlatBarrierValue);

        TransformResult transform = AspectLoomEngine.Transform(
            db, game, state, "chassis_whelp", "affinity_ember", null, null, engine.Rng);
        Assert.True(transform.Success, string.Join("; ", transform.ValidationErrors));

        CombatantState kael = HeroStatCalculator.FindHeroCombatant(state, HeroStatCalculator.KaelHeroId)!;
        kael.CurrentHp = 1;
        state.Dragon.DragonCurrentHp = 1;
        state.ActiveStrain = 100; // Guard skips Dragon turn-start upkeep; Phase-3 DoT kills Dragon Kael at 100 Strain.
        StatusEngine.ApplyStatus(kael, StatusId.DotBurn, duration: 2, sourceActorId: warden.Id);
        // Prevent Warden's Phase-2 attack from killing Kael before Phase-3 DoT so we specifically test DoT path.
        StatusEngine.ApplyStatus(kael, StatusId.BuffWard100, duration: 2, sourceActorId: "hero_brenna");

        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.GuardOrder()).Success);

        engine.ExecuteRound(game, state);

        Assert.Equal(0, kael.CurrentHp);
        Assert.True(warden.CurrentHp <= warden.EffectiveMaxHp / 2, $"Expected Warden <= 50% HP after Dragon-KO Overburn, got {warden.CurrentHp}/{warden.EffectiveMaxHp}.");
        Assert.Equal(1, warden.CurrentPhaseIndex);
        Assert.Equal(130, warden.FlatBarrierValue);
        Assert.Contains(state.RoundLog, entry =>
            string.Equals(entry.ActorId, warden.Id, StringComparison.Ordinal) &&
            string.Equals(entry.ActionName, "Phase 2", StringComparison.Ordinal));
    }

    [Fact]
    public void High1_DragonKoAt100StrainByEnemyAttack_CrossingWardenPhasePip_TransitionsPhaseAndUpgradesFlatBarrier()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        GameState game = GameState.CreateVerticalSliceDefault(db);
        PlaytestDebugService.UnlockAllAspects(game, db);

        CombatState state = engine.StartBattle(game, "pack_boss_warden");
        CombatantState warden = state.Enemies[0];
        warden.CurrentHp = 1070;
        warden.Pwr = 250; // Guarantee Warden's direct attack KOs 1-HP Dragon Kael in Phase 2.
        Assert.Equal(0, warden.CurrentPhaseIndex);
        Assert.Equal(95, warden.FlatBarrierValue);

        TransformResult transform = AspectLoomEngine.Transform(
            db, game, state, "chassis_whelp", "affinity_ember", null, null, engine.Rng);
        Assert.True(transform.Success, string.Join("; ", transform.ValidationErrors));

        CombatantState kael = HeroStatCalculator.FindHeroCombatant(state, HeroStatCalculator.KaelHeroId)!;
        kael.CurrentHp = 1;
        state.Dragon.DragonCurrentHp = 1;
        state.ActiveStrain = 100;
        // Ensure Warden's single-target strike targets Dragon Kael (apply Taunt to Kael) and disable Brenna's Back-Row intercept.
        StatusEngine.ApplyStatus(kael, StatusId.BuffTaunt, duration: 2, sourceActorId: kael.Id);
        CombatantState? brenna = HeroStatCalculator.FindHeroCombatant(state, "hero_brenna");
        if (brenna is not null)
        {
            brenna.ReserveAssistUsedThisRound = true;
            brenna.ReserveAssistCooldownRounds = 3;
        }
        // Also ensure Warden's attack is single-target physical/magic hitting Kael cleanly by setting Front slots 1 & 2 KO'd
        // (and Back Row disabled from intercepting) so Warden MUST target Kael.
        for (int s = 1; s < 3; s++)
        {
            CombatantState? otherFront = FormationRules.GetHeroAtSlot(state, s);
            if (otherFront is not null)
            {
                otherFront.CurrentHp = 0;
            }
        }

        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.GuardOrder()).Success);

        engine.ExecuteRound(game, state);

        Assert.Equal(0, kael.CurrentHp);
        Assert.True(warden.CurrentHp <= warden.EffectiveMaxHp / 2);
        Assert.Equal(1, warden.CurrentPhaseIndex);
        Assert.Equal(130, warden.FlatBarrierValue);
        Assert.Contains(state.RoundLog, entry =>
            string.Equals(entry.ActorId, warden.Id, StringComparison.Ordinal) &&
            string.Equals(entry.ActionName, "Phase 2", StringComparison.Ordinal));
    }

    [Fact]
    public void High2_GaleTempo_BoostsSlowerFrontAllyAheadOfInterveningEnemy_AndMatchesPreview()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        GameState game = GameState.CreateVerticalSliceDefault(db);
        Assert.True(SkillCodexEngine.UnlockCodexSkill(game, db, "skill_codex_gale_tempo").Success);
        Assert.True(SkillCodexEngine.EquipSkill(game, db, "hero_torin", "skill_codex_gale_tempo").Success);

        // Default VerticalSlice Front Row is [0=Kael, 1=Brenna, 2=Lyra], Back=[3=Torin, ...].
        // Swap Lyra (slot 2) <-> Torin (slot 3) so Front Row is [0=Kael, 1=Brenna (slow EffAGL 11), 2=Torin (fast)].
        CombatState state = engine.StartBattle(game, "pack_valley_boars");
        int torinSlot = HeroStatCalculator.FindHeroCombatant(state, "hero_torin")!.SlotIndex;
        int brennaSlot = HeroStatCalculator.FindHeroCombatant(state, "hero_brenna")!.SlotIndex;
        if (brennaSlot >= 3)
        {
            Assert.True(engine.SwapSlots(game, state, 1, brennaSlot));
        }
        torinSlot = HeroStatCalculator.FindHeroCombatant(state, "hero_torin")!.SlotIndex;
        if (torinSlot >= 3)
        {
            Assert.True(engine.SwapSlots(game, state, 2, torinSlot));
        }

        int finalBrennaSlot = HeroStatCalculator.FindHeroCombatant(state, "hero_brenna")!.SlotIndex;
        int finalTorinSlot = HeroStatCalculator.FindHeroCombatant(state, "hero_torin")!.SlotIndex;
        int finalKaelSlot = HeroStatCalculator.FindHeroCombatant(state, HeroStatCalculator.KaelHeroId)!.SlotIndex;
        Assert.InRange(finalBrennaSlot, 0, 2);
        Assert.InRange(finalTorinSlot, 0, 2);

        // Set boars AGL=20 so unboosted Brenna (11) acts AFTER boars (20), while +15 boosted Brenna (26) acts BEFORE boars!
        foreach (CombatantState enemy in state.Enemies)
        {
            enemy.Agl = 20;
        }

        Assert.True(engine.QueueFrontOrder(game, state, finalKaelSlot, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, finalTorinSlot, CoreTestFixtures.SkillOrder("skill_codex_gale_tempo", -1)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, finalBrennaSlot, CoreTestFixtures.AttackOrder(0)).Success);

        RoundInitiativePreview preview = engine.PreviewRound(game, state);
        List<string> previewOrder = preview.Ribbon.Select(r => r.ActorId).ToList();
        int previewTorinIdx = previewOrder.IndexOf("hero_torin");
        int previewBrennaIdx = previewOrder.IndexOf("hero_brenna");
        int previewFirstBoarIdx = previewOrder.FindIndex(id => id.StartsWith("enemy_thorn_boar", StringComparison.Ordinal));

        Assert.True(previewTorinIdx >= 0 && previewBrennaIdx > previewTorinIdx, "Preview should place Brenna right after Torin casts Gale Tempo.");
        Assert.True(previewBrennaIdx < previewFirstBoarIdx, $"Preview should boost Brenna ahead of intervening boars (order: {string.Join(" -> ", previewOrder)}).");
        Assert.Equal(15, preview.Ribbon[previewBrennaIdx].RoundPriorityBonus);

        RoundExecutionResult executed = engine.ExecuteRound(game, state);
        List<string> executedOrder = executed.ExecutedRibbon.Select(r => r.ActorId).ToList();
        Assert.Equal(previewOrder, executedOrder);

        // Verify actual Phase-2 execution log order places Brenna's Attack BEFORE both boars act!
        List<CombatLogEntry> phase2Log = state.RoundLog.Where(e => e.Phase == CombatPhase.MainInitiative).ToList();
        int logTorinIdx = phase2Log.FindIndex(e => e.ActorId == "hero_torin" && e.ActionName == "Gale Tempo");
        int logBrennaIdx = phase2Log.FindIndex(e => e.ActorId == "hero_brenna" && e.ActionName == "Attack");
        int logFirstBoarIdx = phase2Log.FindIndex(e => e.ActorId != null && e.ActorId.StartsWith("enemy_thorn_boar", StringComparison.Ordinal));

        Assert.True(logTorinIdx >= 0, "Torin's Gale Tempo was not logged.");
        Assert.True(logBrennaIdx > logTorinIdx, "Brenna must act after Torin's Gale Tempo.");
        Assert.True(logFirstBoarIdx < 0 || logBrennaIdx < logFirstBoarIdx,
            $"Brenna (log idx {logBrennaIdx}) must act BEFORE intervening boars (log idx {logFirstBoarIdx})!");
    }

    [Fact]
    public void High3_SelectMoralChoice_TogglingOrEquippingRelic_NeverDuplicatesRelicsOrRepeatsBondXp()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState game = GameState.CreateVerticalSliceDefault(db);

        int CountOwnedTotal(string itemId) =>
            game.Party.GetItemCount(itemId) +
            game.Party.EquippedAccessories.Values.Count(v => string.Equals(v, itemId, StringComparison.Ordinal));

        Assert.Equal(0, game.Bonds.GetAffinityScore("hero_lyra"));
        Assert.Equal(0, game.Bonds.GetAffinityScore("hero_nyssa"));

        // First choice: Shatter the Cradle -> grants 1x acc_unbound_crest and +5 Bond XP to affirming companions.
        MoralChoiceResult first = MicroContinentEngine.SelectMoralChoice(
            game, db, "choice_reliquary_seal", "moral_release_remnants");
        Assert.True(first.Success);
        Assert.False(first.AlreadySelectedSameOption);
        Assert.Equal("acc_unbound_crest", first.RewardItemId);
        Assert.Equal(1, CountOwnedTotal("acc_unbound_crest"));
        Assert.Equal(0, CountOwnedTotal("acc_archive_lens"));
        int lyraXpAfterFirst = game.Bonds.GetAffinityScore("hero_lyra");
        int nyssaXpAfterFirst = game.Bonds.GetAffinityScore("hero_nyssa");
        Assert.Equal(MicroContinentEngine.MoralAffirmationBondXp, lyraXpAfterFirst);
        Assert.Equal(0, nyssaXpAfterFirst);

        // Equip acc_unbound_crest on Kael so Inventory count drops to 0!
        Assert.True(game.Party.TryConsumeItem("acc_unbound_crest", 1));
        game.Party.EquippedAccessories["hero_kael"] = "acc_unbound_crest";
        Assert.Equal(0, game.Party.GetItemCount("acc_unbound_crest"));
        Assert.Equal(1, CountOwnedTotal("acc_unbound_crest"));

        // Toggle back and forth 6 times without ResetMoralChoice: NEVER duplicates relics, NEVER grants opposing relic, NEVER farms Bond XP!
        for (int i = 0; i < 3; i++)
        {
            MoralChoiceResult toArchive = MicroContinentEngine.SelectMoralChoice(
                game, db, "choice_reliquary_seal", "moral_preserve_archive");
            Assert.True(toArchive.Success);
            Assert.Null(toArchive.RewardItemId);
            Assert.Empty(toArchive.AffirmingBondAwards);

            MoralChoiceResult backToRelease = MicroContinentEngine.SelectMoralChoice(
                game, db, "choice_reliquary_seal", "moral_release_remnants");
            Assert.True(backToRelease.Success);
            Assert.Null(backToRelease.RewardItemId);
            Assert.Empty(backToRelease.AffirmingBondAwards);
        }

        Assert.Equal(1, CountOwnedTotal("acc_unbound_crest"));
        Assert.Equal(0, CountOwnedTotal("acc_archive_lens"));
        Assert.Equal(lyraXpAfterFirst, game.Bonds.GetAffinityScore("hero_lyra"));
        Assert.Equal(nyssaXpAfterFirst, game.Bonds.GetAffinityScore("hero_nyssa"));

        // Even after explicit F1 ResetMoralChoice, re-choosing moral_release_remnants while acc_unbound_crest is equipped MUST NOT duplicate it!
        Assert.True(PlaytestDebugService.ResetMoralChoice(game, db, "choice_reliquary_seal"));
        MoralChoiceResult repeatAfterReset = MicroContinentEngine.SelectMoralChoice(
            game, db, "choice_reliquary_seal", "moral_release_remnants");
        Assert.True(repeatAfterReset.Success);
        Assert.Null(repeatAfterReset.RewardItemId);
        Assert.Equal(1, CountOwnedTotal("acc_unbound_crest"));

        // Transitioning to NG+ cleanly clears per-playthrough claim ledgers so Playthrough 2 can claim the alternate branch's relic once.
        MicroContinentEngine.StartNewGamePlus(game, db);
        MoralChoiceResult ngPlusArchive = MicroContinentEngine.SelectMoralChoice(
            game, db, "choice_reliquary_seal", "moral_preserve_archive");
        Assert.True(ngPlusArchive.Success);
        Assert.Equal("acc_archive_lens", ngPlusArchive.RewardItemId);
        Assert.Equal(1, CountOwnedTotal("acc_unbound_crest"));
        Assert.Equal(1, CountOwnedTotal("acc_archive_lens"));
    }

    [Fact]
    public void High4_MidCombatDebugSetDifficulty_SyncsActiveCombat_AndTriggersIronboundCollapse()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        GameState game = GameState.CreateVerticalSliceDefault(db);
        game.DifficultyPreset = DifficultyPreset.Normal;
        PlaytestDebugService.UnlockAllAspects(game, db);

        CombatState state = engine.StartBattle(game, "pack_valley_boars");
        Assert.Equal(DifficultyPreset.Normal, state.DifficultyPreset);

        Assert.True(AspectLoomEngine.Transform(db, game, state, "chassis_whelp", "affinity_ember", null, null, engine.Rng).Success);
        state.ActiveStrain = 95;

        // Mid-combat F1 Difficulty Switch -> Ironbound
        PlaytestDebugService.SetDifficulty(game, DifficultyPreset.Ironbound);
        PlaytestDebugService.SyncActiveCombatDifficulty(game, state);
        Assert.Equal(DifficultyPreset.Ironbound, state.DifficultyPreset);

        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.SkillOrder("skill_drg_breath", 0)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.GuardOrder()).Success);

        RoundExecutionResult round = engine.ExecuteRound(game, state);
        Assert.Equal(CombatOutcome.IronboundCollapse, round.Outcome);
        Assert.Equal(CombatOutcome.IronboundCollapse, state.Outcome);
    }

    [Fact]
    public void High4_MidCombatDebugFullRestoreParty_ClearsDrainedAndNeverReinfectsOnFinalize()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        GameState game = GameState.CreateVerticalSliceDefault(db);
        PlaytestDebugService.UnlockAllAspects(game, db);

        CombatState state = engine.StartBattle(game, "pack_valley_boars");
        Assert.True(AspectLoomEngine.Transform(db, game, state, "chassis_whelp", "affinity_ember", null, null, engine.Rng).Success);
        state.ActiveStrain = 95;

        // Trigger Normal-mode Overburn -> Kael becomes Drained (-15% EffectiveMaxHP, Dragon.IsDrained = true).
        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.SkillOrder("skill_drg_breath", 0)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.GuardOrder()).Success);
        engine.ExecuteRound(game, state);

        CombatantState kael = HeroStatCalculator.FindHeroCombatant(state, HeroStatCalculator.KaelHeroId)!;
        Assert.True(state.Dragon.IsDrained);
        Assert.True(kael.HasStatus(StatusId.StatusDrained));
        Assert.True(kael.EffectiveMaxHp < kael.MaxHp);

        // Mid-combat F1 Full Restore Party (with clearDelveStrain: true)
        PlaytestDebugService.FullRestoreParty(game, db, clearExhaustion: true, clearDelveStrain: true);
        PlaytestDebugService.SyncActiveCombatFullRestore(game, db, state, clearDelveStrain: true);

        Assert.False(state.Dragon.IsDrained);
        Assert.False(kael.HasStatus(StatusId.StatusDrained));
        Assert.Equal(kael.MaxHp, kael.EffectiveMaxHp);
        Assert.Equal(kael.EffectiveMaxHp, kael.CurrentHp);
        Assert.Equal(kael.MaxAp, kael.CurrentAp);
        Assert.Equal(0, state.ActiveStrain);
        Assert.Equal(0, state.ReservedStrain);

        // Finish battle in Victory and assert FinalizeBattle NEVER re-infects runtime.HasDrained = true!
        foreach (CombatantState enemy in state.Enemies)
        {
            enemy.CurrentHp = 1;
        }
        Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.AttackOrder(0)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.AttackOrder(1)).Success);
        Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.GuardOrder()).Success);
        RoundExecutionResult victory = engine.ExecuteRound(game, state);

        Assert.Equal(CombatOutcome.Victory, victory.Outcome);
        Assert.False(game.Party.GetHero(HeroStatCalculator.KaelHeroId)!.HasDrained);
    }

    [Fact]
    public void High4_MidCombatDebugSetPartyLevelAndRosterSync_UpdatesCombatStatsAndAppendsRecruits()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        GameState game = GameState.CreateStoryCampaignStart(db);

        CombatState state = engine.StartBattle(game, "pack_valley_scout");
        Assert.Single(state.Heroes);
        int lv10MaxHp = state.Heroes[0].MaxHp;
        int lv10Pwr = state.Heroes[0].Pwr;

        // Mid-combat SetPartyLevel(20)
        PlaytestDebugService.SetPartyLevel(game, db, 20);
        PlaytestDebugService.SyncActiveCombatPartyStats(game, db, state, restoreFullHpAp: true);

        Assert.Equal(20, state.Heroes[0].Level);
        Assert.True(state.Heroes[0].MaxHp > lv10MaxHp);
        Assert.True(state.Heroes[0].Pwr > lv10Pwr);
        Assert.Equal(state.Heroes[0].EffectiveMaxHp, state.Heroes[0].CurrentHp);
        Assert.Equal(state.Heroes[0].MaxAp, state.Heroes[0].CurrentAp);

        // Mid-combat Unlock Full Sandbox (recruits all 5 companions + unlocks Reserve Lanes)
        PlaytestDebugService.UnlockAllVerticalSliceContent(game, db);
        int added = PlaytestDebugService.SyncActiveCombatPartyRosterAndProgression(game, db, state);

        Assert.Equal(5, added);
        Assert.Equal(6, state.Heroes.Count);
        Assert.True(state.AllowReserveLanes);
        Assert.True(state.AllowElementalCombos);
        Assert.True(state.AllowKithResonance);

        int[] allSlotted = [.. state.FrontIndices, .. state.BackIndices];
        Assert.Equal(6, allSlotted.Distinct().Count());
        Assert.All(allSlotted, idx => Assert.InRange(idx, 0, 5));
        for (int s = 0; s < 3; s++)
        {
            Assert.Equal(s, state.Heroes[state.FrontIndices[s]].SlotIndex);
            Assert.Equal(s + 3, state.Heroes[state.BackIndices[s]].SlotIndex);
        }

        // Calling sync a second time is strictly idempotent (0 duplicates added).
        Assert.Equal(0, PlaytestDebugService.SyncActiveCombatPartyRosterAndProgression(game, db, state));
        Assert.Equal(6, state.Heroes.Count);
    }

    [Fact]
    public void Medium1_SpeedExTurnSelector_RejectsForeignSkillUnequippedCodexAndCooldownSkill()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();

        static void RunExTurnSanitizerCase(
            BalanceDatabase db,
            CombatEngine engine,
            CombatActionType actionType,
            string skillId,
            int initialCooldown)
        {
            GameState game = GameState.CreateVerticalSliceDefault(db);
            CombatState state = engine.StartBattle(game, "pack_valley_weak");
            foreach (CombatantState enemy in state.Enemies)
            {
                enemy.MaxHp = 5000;
                enemy.EffectiveMaxHp = 5000;
                enemy.CurrentHp = 5000;
            }

            state.ActiveStrain = 40;
            CombatantState torin = HeroStatCalculator.FindHeroCombatant(state, "hero_torin")!;
            if (torin.SlotIndex >= 3)
            {
                Assert.True(engine.SwapSlots(game, state, 1, torin.SlotIndex));
            }
            Assert.InRange(torin.SlotIndex, 0, 2);
            if (initialCooldown > 0)
            {
                torin.SkillCooldowns[skillId] = initialCooldown;
            }

            int torinApBefore = torin.CurrentAp;
            string forbiddenSkillName = db.Skills[skillId].Name;

            Assert.True(engine.QueueFrontOrder(game, state, 0, CoreTestFixtures.GuardOrder()).Success);
            Assert.True(engine.QueueFrontOrder(game, state, 1, CoreTestFixtures.GuardOrder()).Success);
            Assert.True(engine.QueueFrontOrder(game, state, 2, CoreTestFixtures.GuardOrder()).Success);

            RoundExecutionResult round = engine.ExecuteRound(
                game,
                state,
                exTurnOrderSelector: (hero, _) => hero.DefinitionId == "hero_torin"
                    ? new CombatOrder
                    {
                        ActorId = hero.Id,
                        ActorSlotIndex = hero.SlotIndex,
                        IsPlayer = true,
                        ActionType = actionType,
                        SkillId = skillId,
                        TargetIndex = 0
                    }
                    : null);

            Assert.Contains("hero_torin", round.ExTurnActors);
            Assert.Equal(40, state.ActiveStrain);
            Assert.Equal(torinApBefore, torin.CurrentAp);
            Assert.True(state.Enemies[0].CurrentHp < 5000, "Illegal EX order must fall back cleanly to basic Attack.");
            Assert.Contains(state.RoundLog, entry =>
                entry.Phase == CombatPhase.EndOfRound &&
                string.Equals(entry.ActorId, "hero_torin", StringComparison.Ordinal) &&
                string.Equals(entry.ActionName, "Attack", StringComparison.Ordinal));
            Assert.DoesNotContain(state.RoundLog, entry =>
                string.Equals(entry.ActorId, "hero_torin", StringComparison.Ordinal) &&
                string.Equals(entry.ActionName, forbiddenSkillName, StringComparison.Ordinal));
        }

        // 1. Foreign hero's signature base skill (Brenna's skill_brenna_taunt_slam cast by Torin)
        RunExTurnSanitizerCase(db, engine, CombatActionType.Skill, "skill_brenna_taunt_slam", initialCooldown: 0);

        // 2. Unequipped Codex skill (skill_codex_siphon_lure not equipped by Torin)
        RunExTurnSanitizerCase(db, engine, CombatActionType.Skill, "skill_codex_siphon_lure", initialCooldown: 0);
        RunExTurnSanitizerCase(db, engine, CombatActionType.KithArt, "skill_codex_siphon_lure", initialCooldown: 0);

        // 3. Foreign hero's signature Kith Art (Brenna's kith_brenna_tectonic_rend cast by Torin)
        RunExTurnSanitizerCase(db, engine, CombatActionType.KithArt, "kith_brenna_tectonic_rend", initialCooldown: 0);

        // 4. Own valid Kith Art while on cooldown (cooldown = 2)
        RunExTurnSanitizerCase(db, engine, CombatActionType.KithArt, "kith_torin_gale_rend", initialCooldown: 2);
    }

    [Fact]
    public void Low1_GameStateFromJson_NormalizesNullSubstatesAndClampsOutOfRangeLeaderIndex()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState stage1 = GameState.CreateStoryCampaignStart(db);
        StoryProgressionEngine.AdvanceToStoryStage(stage1, db, 1); // 2 heroes (indices 0, 1)

        JsonObject root = JsonNode.Parse(stage1.ToJson(indented: false))!.AsObject();
        root["bonds"] = null;
        root["fishing"] = null;
        root["haven"] = null;
        root["world_slice"] = null;
        root["telemetry"] = null;
        root["active_field_leader_index"] = 99;

        GameState restoredHigh = GameState.FromJson(root.ToJsonString());
        Assert.NotNull(restoredHigh.Bonds);
        Assert.NotNull(restoredHigh.Fishing);
        Assert.NotNull(restoredHigh.Haven);
        Assert.NotNull(restoredHigh.WorldSlice);
        Assert.NotNull(restoredHigh.WorldSlice.ClaimedMoralChoiceBondNodeIds);
        Assert.NotNull(restoredHigh.WorldSlice.ClaimedMoralChoiceRewardsByNode);
        Assert.NotNull(restoredHigh.Telemetry);
        Assert.Equal(1, restoredHigh.ActiveFieldLeaderIndex);

        root["active_field_leader_index"] = -5;
        GameState restoredNegative = GameState.FromJson(root.ToJsonString());
        Assert.Equal(0, restoredNegative.ActiveFieldLeaderIndex);

        root["party"] = null;
        root["active_field_leader_index"] = 5;
        GameState restoredEmptyParty = GameState.FromJson(root.ToJsonString());
        Assert.NotNull(restoredEmptyParty.Party);
        Assert.Equal(0, restoredEmptyParty.ActiveFieldLeaderIndex);
    }

    [Fact]
    public void Round2_C2H01_MidCombatSetActiveStrainBelowReserved_ClearsUnpayableOrdersAndRestoresAvailableStrain()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();
        GameState game = GameState.CreateVerticalSliceDefault(db);

        CombatState combat = engine.StartBattle(game, "pack_valley_boars");
        PlaytestDebugService.SetActiveStrain(combat, 60);
        Assert.Equal(60, combat.ActiveStrain);
        Assert.Equal(0, combat.ReservedStrain);
        Assert.Equal(60, combat.AvailableStrain);

        CombatantState lyra = HeroStatCalculator.FindHeroCombatant(combat, "hero_lyra")!;
        CombatantState brenna = HeroStatCalculator.FindHeroCombatant(combat, "hero_brenna")!;
        Assert.InRange(lyra.SlotIndex, 0, 2);
        Assert.InRange(brenna.SlotIndex, 0, 2);

        // Queue Lyra Kith Art (20 Strain) + Juno Reserve Vent (35 Strain) => Reserved = 55, Available = 5.
        OrderQueueResult lyraQueue = engine.QueueFrontOrder(game, combat, lyra.SlotIndex, new CombatOrder
        {
            ActorId = lyra.Id,
            ActorSlotIndex = lyra.SlotIndex,
            IsPlayer = true,
            ActionType = CombatActionType.KithArt,
            SkillId = "kith_lyra_radiant_squall",
            TargetIndex = 0
        });
        Assert.True(lyraQueue.Success, string.Join("; ", lyraQueue.Errors));

        OrderQueueResult ventQueue = engine.QueueReserveVent(game, combat, "hero_juno", "vent_juno_heat_sink");
        Assert.True(ventQueue.Success, string.Join("; ", ventQueue.Errors));
        Assert.Equal(55, combat.ReservedStrain);
        Assert.Equal(5, combat.AvailableStrain);
        Assert.NotNull(combat.QueuedReserveVent);
        Assert.NotNull(combat.QueuedFrontOrders[lyra.SlotIndex]);

        // Drop Strain from 60 -> 0 -> must cancel both unpayable orders and zero ReservedStrain.
        PlaytestDebugService.SetActiveStrain(combat, 0);
        Assert.Equal(0, combat.ActiveStrain);
        Assert.Equal(0, combat.ReservedStrain);
        Assert.Equal(0, combat.AvailableStrain);
        Assert.Null(combat.QueuedReserveVent);
        Assert.Null(combat.QueuedFrontOrders[lyra.SlotIndex]);

        // Raise Strain from 0 -> 30 -> full 30 AvailableStrain is restored and Brenna's 30-Strain Kith Art succeeds.
        PlaytestDebugService.SetActiveStrain(combat, 30);
        Assert.Equal(30, combat.ActiveStrain);
        Assert.Equal(0, combat.ReservedStrain);
        Assert.Equal(30, combat.AvailableStrain);

        OrderQueueResult brennaQueue = engine.QueueFrontOrder(game, combat, brenna.SlotIndex, new CombatOrder
        {
            ActorId = brenna.Id,
            ActorSlotIndex = brenna.SlotIndex,
            IsPlayer = true,
            ActionType = CombatActionType.KithArt,
            SkillId = "kith_brenna_tectonic_rend",
            TargetIndex = 0
        });
        Assert.True(brennaQueue.Success, string.Join("; ", brennaQueue.Errors));
        Assert.Equal(30, combat.ReservedStrain);
        Assert.Equal(0, combat.AvailableStrain);

        // Partial reduction: 60% Strain with Lyra (20) + Juno Vent (35) = 55 reserved -> SetActiveStrain(25).
        // Must cancel the 35-Strain Reserve Vent while preserving Lyra's payable 20-Strain Kith Art.
        CombatState partialCombat = engine.StartBattle(game, "pack_valley_boars");
        PlaytestDebugService.SetActiveStrain(partialCombat, 60);
        CombatantState lyraPartial = HeroStatCalculator.FindHeroCombatant(partialCombat, "hero_lyra")!;
        Assert.True(engine.QueueFrontOrder(game, partialCombat, lyraPartial.SlotIndex, new CombatOrder
        {
            ActorId = lyraPartial.Id,
            ActorSlotIndex = lyraPartial.SlotIndex,
            IsPlayer = true,
            ActionType = CombatActionType.KithArt,
            SkillId = "kith_lyra_radiant_squall",
            TargetIndex = 0
        }).Success);
        Assert.True(engine.QueueReserveVent(game, partialCombat, "hero_juno", "vent_juno_heat_sink").Success);
        Assert.Equal(55, partialCombat.ReservedStrain);

        PlaytestDebugService.SetActiveStrain(partialCombat, 25);
        Assert.Equal(25, partialCombat.ActiveStrain);
        Assert.Null(partialCombat.QueuedReserveVent);
        Assert.NotNull(partialCombat.QueuedFrontOrders[lyraPartial.SlotIndex]);
        Assert.Equal(20, partialCombat.ReservedStrain);
        Assert.Equal(5, partialCombat.AvailableStrain);
        Assert.True(partialCombat.ReservedStrain <= partialCombat.ActiveStrain);
        Assert.Equal(partialCombat.ActiveStrain - partialCombat.ReservedStrain, partialCombat.AvailableStrain);
    }

    [Fact]
    public void Round2_C2H02_MidCombatFullRestoreAndSetLevel_WhileBondMerged_PreservesFullPartnerHpOnRevert()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        CombatEngine engine = CoreTestFixtures.CreateNeutralEngine();

        // Part A: Mid-combat FullRestore & SetPartyLevel(20) while chassis_bond merged -> voluntary AspectLoomEngine.Revert
        GameState gameA = GameState.CreateVerticalSliceDefault(db);
        PlaytestDebugService.UnlockAllAspects(gameA, db);
        CombatState combatA = engine.StartBattle(gameA, "pack_valley_boars");

        CombatantState lyraA = HeroStatCalculator.FindHeroCombatant(combatA, "hero_lyra")!;
        lyraA.CurrentHp = Math.Max(1, (int)Math.Round(lyraA.EffectiveMaxHp * 0.20));
        Assert.True(lyraA.CurrentHp < lyraA.EffectiveMaxHp / 2);

        TransformResult bondTransformA = AspectLoomEngine.Transform(
            db, gameA, combatA, "chassis_bond", "affinity_gale", null, "hero_lyra", engine.Rng);
        Assert.True(bondTransformA.Success, string.Join("; ", bondTransformA.ValidationErrors));
        Assert.True(lyraA.IsMerged);
        Assert.Equal("hero_lyra", combatA.Dragon.BondPartnerId);
        Assert.InRange(combatA.Dragon.BondPartnerSavedHpPct, 0.15, 0.25);

        PlaytestDebugService.FullRestoreParty(gameA, db, clearExhaustion: true, clearDelveStrain: false);
        PlaytestDebugService.SyncActiveCombatFullRestore(gameA, db, combatA, clearDelveStrain: false);
        Assert.Equal(1.0, combatA.Dragon.BondPartnerSavedHpPct);
        Assert.Equal(lyraA.EffectiveMaxHp, lyraA.CurrentHp);

        RevertResult revertAfterFullRestore = AspectLoomEngine.Revert(db, gameA, combatA, applyDefensiveStance: false);
        Assert.True(revertAfterFullRestore.WasTransformed);
        Assert.Equal("hero_lyra", revertAfterFullRestore.UnmergedPartnerHeroId);
        Assert.Equal(lyraA.EffectiveMaxHp, revertAfterFullRestore.UnmergedPartnerRestoredHp);
        Assert.Equal(lyraA.EffectiveMaxHp, lyraA.CurrentHp);
        Assert.False(lyraA.IsMerged);

        // Re-wound Lyra to 20%, merge again, then test mid-combat SetPartyLevel(20) + SyncActiveCombatPartyStats(restoreFullHpAp: true)
        lyraA.CurrentHp = Math.Max(1, (int)Math.Round(lyraA.EffectiveMaxHp * 0.20));
        combatA.ActiveStrain = 0;
        TransformResult bondTransformA2 = AspectLoomEngine.Transform(
            db, gameA, combatA, "chassis_bond", "affinity_gale", null, "hero_lyra", engine.Rng);
        Assert.True(bondTransformA2.Success, string.Join("; ", bondTransformA2.ValidationErrors));
        Assert.InRange(combatA.Dragon.BondPartnerSavedHpPct, 0.15, 0.25);

        PlaytestDebugService.SetPartyLevel(gameA, db, 20);
        PlaytestDebugService.SyncActiveCombatPartyStats(gameA, db, combatA, restoreFullHpAp: true);
        Assert.Equal(1.0, combatA.Dragon.BondPartnerSavedHpPct);
        int lv20EffMaxHp = lyraA.EffectiveMaxHp;
        Assert.Equal(lv20EffMaxHp, lyraA.CurrentHp);

        RevertResult revertAfterLv20 = AspectLoomEngine.Revert(db, gameA, combatA, applyDefensiveStance: false);
        Assert.True(revertAfterLv20.WasTransformed);
        Assert.Equal("hero_lyra", revertAfterLv20.UnmergedPartnerHeroId);
        Assert.Equal(lv20EffMaxHp, revertAfterLv20.UnmergedPartnerRestoredHp);
        Assert.Equal(lv20EffMaxHp, lyraA.CurrentHp);
        Assert.False(lyraA.IsMerged);

        // Part B: Battle-end FinalizeBattle (Victory) while still Bond-merged after mid-combat FullRestore + SetPartyLevel(20)
        GameState gameB = GameState.CreateVerticalSliceDefault(db);
        PlaytestDebugService.UnlockAllAspects(gameB, db);
        CombatState combatB = engine.StartBattle(gameB, "pack_valley_weak");
        CombatantState lyraB = HeroStatCalculator.FindHeroCombatant(combatB, "hero_lyra")!;
        lyraB.CurrentHp = Math.Max(1, (int)Math.Round(lyraB.EffectiveMaxHp * 0.20));

        TransformResult bondTransformB = AspectLoomEngine.Transform(
            db, gameB, combatB, "chassis_bond", "affinity_gale", null, "hero_lyra", engine.Rng);
        Assert.True(bondTransformB.Success, string.Join("; ", bondTransformB.ValidationErrors));
        Assert.InRange(combatB.Dragon.BondPartnerSavedHpPct, 0.15, 0.25);

        PlaytestDebugService.FullRestoreParty(gameB, db, clearExhaustion: true, clearDelveStrain: false);
        PlaytestDebugService.SyncActiveCombatFullRestore(gameB, db, combatB, clearDelveStrain: false);
        PlaytestDebugService.SetPartyLevel(gameB, db, 20);
        PlaytestDebugService.SyncActiveCombatPartyStats(gameB, db, combatB, restoreFullHpAp: true);
        Assert.Equal(1.0, combatB.Dragon.BondPartnerSavedHpPct);

        // Leave a single 1-HP enemy alive so Kael finishes the battle in 1 Attack while still Bond-merged.
        combatB.Enemies[0].CurrentHp = 1;
        for (int i = 1; i < combatB.Enemies.Count; i++)
        {
            combatB.Enemies[i].CurrentHp = 0;
        }

        Assert.True(engine.QueueFrontOrder(gameB, combatB, 0, CoreTestFixtures.AttackOrder(0)).Success);
        Assert.True(engine.QueueFrontOrder(gameB, combatB, 1, CoreTestFixtures.GuardOrder()).Success);

        RoundExecutionResult victory = engine.ExecuteRound(gameB, combatB);
        Assert.Equal(CombatOutcome.Victory, victory.Outcome);
        Assert.False(combatB.Dragon.IsActive);
        Assert.False(lyraB.IsMerged);

        HeroRuntimeState lyraRuntime = gameB.Party.GetHero("hero_lyra")!;
        int expectedPostBattleMaxHp = HeroStatCalculator.ComputeHumanEffectiveMaxHp(db, gameB, lyraRuntime);
        Assert.Equal(expectedPostBattleMaxHp, lyraRuntime.CurrentHp);
    }

    [Fact]
    public void Round2_C2M02_GameStateFromJson_NormalizesInnerNullCollectionsWithoutThrowing()
    {
        BalanceDatabase db = CoreTestFixtures.Database;
        GameState baseline = GameState.CreateVerticalSliceDefault(db);
        JsonObject root = JsonNode.Parse(baseline.ToJson(indented: false))!.AsObject();

        // Case 1: Set inner collection properties across party, mentors, bonds, fishing, haven, and telemetry to JSON null.
        JsonObject case1 = JsonNode.Parse(root.ToJsonString())!.AsObject();
        JsonObject party1 = case1["party"]!.AsObject();
        party1["heroes"] = null;
        party1["unlocked_aspect_ids"] = null;
        party1["discovered_loom_recipes"] = null;
        party1["learned_codex_skill_ids"] = null;
        party1["skill_insight_pips"] = null;
        party1["scanned_enemy_ids"] = null;
        party1["bestiary_killed_enemy_ids"] = null;
        party1["inventory"] = null;
        party1["equipped_weapons"] = null;
        party1["equipped_armor"] = null;
        party1["equipped_accessories"] = null;

        JsonObject mentors1 = case1["mentors"]!.AsObject();
        mentors1["unlocked_mentor_ids"] = null;
        mentors1["feat_counters"] = null;
        mentors1["completed_feat_ids"] = null;
        mentors1["unlocked_mentor_skill_ids"] = null;
        mentors1["unique_fusions_triggered"] = null;
        mentors1["unique_meals_cooked"] = null;
        mentors1["cumulative_mentor_growth_deltas"] = null;

        JsonObject bonds1 = case1["bonds"]!.AsObject();
        bonds1["affinity_scores"] = null;
        bonds1["bond_ranks"] = null;
        bonds1["seen_vignette_ids"] = null;
        bonds1["romance_milestone_flags"] = null;
        bonds1["bro_bond_milestone_flags"] = null;
        bonds1["battle_bond_xp_earned_this_fight"] = null;

        JsonObject fishing1 = case1["fishing"]!.AsObject();
        fishing1["unlocked_rod_ids"] = null;
        fishing1["caught_species_ids"] = null;
        fishing1["species_catch_counts"] = null;
        fishing1["claimed_stamp_milestones"] = null;

        JsonObject haven1 = case1["haven"]!.AsObject();
        haven1["plot_levels"] = null;
        haven1["plot_upgrade_ticks_remaining"] = null;
        haven1["plot_upgrade_in_progress"] = null;
        haven1["resident_assignments"] = null;
        haven1["cleared_arena_challenge_ids"] = null;

        JsonObject telemetry1 = case1["telemetry"]!.AsObject();
        telemetry1["entries"] = null;

        GameState restored1 = GameState.FromJson(case1.ToJsonString());
        Assert.NotNull(restored1.Party.Heroes);
        Assert.Empty(restored1.Party.Heroes);
        Assert.False(restored1.Party.HasHero("hero_kael"));
        Assert.Equal(0, restored1.Party.GetItemCount("consumable_herb_salve"));
        restored1.Party.AddItem("consumable_herb_salve", 2);
        Assert.Equal(2, restored1.Party.GetItemCount("consumable_herb_salve"));
        Assert.Null(restored1.Party.GetWeaponId("hero_kael"));
        Assert.Equal(0, restored1.Mentors.GetMetric(CanonicalFeatMetrics.BestiaryEntriesScanned));
        restored1.Mentors.IncrementMetric(CanonicalFeatMetrics.BestiaryEntriesScanned, 3);
        Assert.Equal(3, restored1.Mentors.GetMetric(CanonicalFeatMetrics.BestiaryEntriesScanned));
        Assert.Equal(StatBlock.Zero, restored1.Mentors.GetCumulativeDelta("hero_kael"));
        Assert.Equal(0, restored1.Bonds.GetAffinityScore("hero_lyra"));
        Assert.Equal(1, restored1.Bonds.GetBondRank("hero_lyra"));
        Assert.NotNull(restored1.Fishing.CaughtSpeciesIds);
        Assert.Contains("rod_willow_caster", restored1.Fishing.UnlockedRodIds);
        Assert.Equal(1, restored1.Haven.GetPlotLevel("plot_forge"));
        Assert.NotNull(restored1.Telemetry.Entries);
        restored1.Telemetry.Record(new TelemetryEvent
        {
            EventType = TelemetryEventType.CombatSummary,
            Summary = "post-normalize-ok"
        });
        Assert.Single(restored1.Telemetry.Entries);

        // Case 2: Null hero element inside party.heroes, null HeroRuntimeState inner lists, and null StatBlock delta value.
        JsonObject case2 = JsonNode.Parse(root.ToJsonString())!.AsObject();
        JsonArray heroes2 = case2["party"]!["heroes"]!.AsArray();
        heroes2[0]!["mentor_history"] = null;
        heroes2[0]!["equipped_codex_skill_ids"] = null;
        heroes2.Add(null);
        case2["mentors"]!["cumulative_mentor_growth_deltas"]!["hero_kael"] = null;

        GameState restored2 = GameState.FromJson(case2.ToJsonString());
        Assert.Equal(6, restored2.Party.Heroes.Count);
        HeroRuntimeState kael2 = restored2.Party.GetHero("hero_kael")!;
        Assert.NotNull(kael2.MentorHistory);
        Assert.NotNull(kael2.EquippedCodexSkillIds);
        Assert.Equal(StatBlock.Zero, restored2.Mentors.GetCumulativeDelta("hero_kael"));
    }
}
