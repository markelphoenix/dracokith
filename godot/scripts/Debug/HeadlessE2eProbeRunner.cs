using Dracokith.App;
using Dracokith.Combat;
using Dracokith.Core.Combat;
using Dracokith.Core.Data;
using Dracokith.Core.Models;
using Dracokith.Core.Progression;
using Dracokith.Core.World;
using Dracokith.Systems;
using Dracokith.World;
using Godot;

namespace Dracokith.Debug;

/// <summary>
/// Authentic headless Godot 4.8 E2E probe runner driving real scenes, real Combat HUD controls,
/// real <see cref="InputEventAction"/> input dispatches, real Story Beat dialogues, real Campfire/
/// World Map/Formation/F1 overlays, and live viewport telemetry across all 7 canonical M4 scenarios.
/// Reused directly by both <c>--e2e-probe=&lt;scenario&gt; --e2e-out=&lt;path&gt;</c> and
/// <c>--smoke-test=combat-ux|campaign|all</c>.
/// </summary>
public partial class HeadlessE2eProbeRunner : Node
{
    public const string CampaignSnapshotSlot = "e2e_campaign_arc_slot";
    public const string PreBeat00SnapshotSlot = "e2e_probe_pre_beat00_tmp";

    private static readonly string[] Canonical21CombatControlNames =
    [
        "CombatTopStrip",
        "CombatInitiativeRibbon",
        "CombatStrainPill",
        "CombatActionBanner",
        "CombatComboCounter",
        "CombatBottomChrome",
        "CombatRootDeck",
        "BtnCmdAttack",
        "BtnCmdSkills",
        "BtnCmdGuard",
        "BtnCmdItem",
        "BtnCmdDragon",
        "BtnCmdTactics",
        "BtnReserveVentPill",
        "CombatSubDrawer",
        "CombatTacticsDrawer",
        "CombatQuickInspectPopover",
        "CombatHelpFooter",
        "CombatPartyStrip",
        "TargetReticleOverlay",
        "EnemyTargetNameplate"
    ];

    private MainController _main = null!;
    private bool _started;

    public void StartProbe(MainController main, string scenario, string outputPath)
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _main = main;
        _ = RunCliProbeAsync(scenario, outputPath);
    }

    public async Task<HeadlessE2eProbeReport> ExecuteScenarioAsync(MainController main, string scenario)
    {
        _main = main;
        var report = new HeadlessE2eProbeReport
        {
            Scenario = scenario,
            Passed = false
        };

        try
        {
            await WaitFramesAsync(1);
            switch (scenario)
            {
                case "combat_stage0_solo":
                    await RunCombatStage0SoloAsync(report);
                    break;
                case "combat_stage1_duo":
                    await RunCombatStage1DuoAsync(report);
                    break;
                case "combat_stage2_trio_loom":
                    await RunCombatStage2TrioLoomAsync(report);
                    break;
                case "combat_stage3_reserve":
                    await RunCombatStage3ReserveAsync(report);
                    break;
                case "combat_full_6_sandbox":
                    await RunCombatFull6SandboxAsync(report);
                    break;
                case "campaign_full_arc":
                    await RunCampaignFullArcAsync(report);
                    break;
                case "sandbox_and_f1_jump":
                    await RunSandboxAndF1JumpAsync(report);
                    break;
                default:
                    report.Errors.Add($"Unknown E2E probe scenario '{scenario}'.");
                    break;
            }
        }
        catch (Exception ex)
        {
            report.Errors.Add($"{ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            try
            {
                _main.CloseActiveOverlay();
                _main.DebugOverlay?.CloseDrawer();
                _main.ExitCombatCleanly();
                GameSession.Instance?.DeleteSnapshotOnDisk(CampaignSnapshotSlot);
            }
            catch
            {
                // Best-effort cleanup between scenarios.
            }

            await WaitFramesAsync(2);
        }

        report.Passed = report.Errors.Count == 0;
        return report;
    }

    private async Task RunCliProbeAsync(string scenario, string outputPath)
    {
        int exitCode = 1;
        try
        {
            await NextFrameAsync();

            if (!TryValidateOutputPath(outputPath, out string? pathError))
            {
                GD.PrintErr($"[HEADLESS E2E PROBE ERROR] Cannot write --e2e-out '{outputPath}': {pathError}");
                exitCode = 2;
                return;
            }

            HeadlessE2eProbeReport report = await ExecuteScenarioAsync(_main, scenario);

            try
            {
                report.WriteToFile(outputPath);
            }
            catch (Exception writeEx)
            {
                GD.PrintErr($"[HEADLESS E2E PROBE ERROR] Failed writing --e2e-out '{outputPath}': {writeEx.Message}");
                exitCode = 2;
                return;
            }

            if (report.Passed)
            {
                GD.Print($"[E2E PROBE PASS] scenario={report.Scenario} party={report.PartyCount} stage={report.StageIndex} out={outputPath}");
                exitCode = 0;
            }
            else
            {
                GD.PrintErr($"[E2E PROBE FAIL] scenario={report.Scenario} errors={report.Errors.Count}: {string.Join(" | ", report.Errors)}");
                exitCode = 1;
            }
        }
        finally
        {
            await WaitFramesAsync(2);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            await NextFrameAsync();
            GetTree().Quit(exitCode);
        }
    }

    // =========================================================================
    // Scenario 1: combat_stage0_solo
    // =========================================================================

    private async Task RunCombatStage0SoloAsync(HeadlessE2eProbeReport report)
    {
        GameSession session = RequireInitializedSession();
        _main.ClearPendingStoryBeats();
        session.StartNewGame(DifficultyPreset.Normal, ngPlus: false, startMode: GameStartMode.StoryCampaign);
        session.DebugSetNeutralRng(true);

        _main.TransitionToZone(MicroContinentEngine.ValleyZoneId, "default");
        await WaitFramesAsync(3);
        await CompleteActiveStoryDialogueViaInputAsync(report.Errors, "beat_00_valley_arrival");

        Check(report.Errors, session.State.Party.Heroes.Count == 1, $"Expected 1 hero at Stage 0, got {session.State.Party.Heroes.Count}.");
        Check(report.Errors, session.State.Progression.IsBeatCompleted("beat_00_valley_arrival"), "beat_00_valley_arrival did not complete.");

        _main.StartBattleEncounter("pack_valley_scout", isAmbushEx: false);
        await WaitFramesAsync(3);

        IsometricCombatArenaController arena = RequireActiveArena();
        CombatHudController hud = arena.Hud;
        CombatState combat = session.ActiveCombat ?? throw new InvalidOperationException("ActiveCombat is null.");

        VerifyAll21SemanticControlNames(hud, report.Errors);
        Check(report.Errors, arena.HeroActors.Count == 1, $"Expected 1 hero actor, got {arena.HeroActors.Count}.");
        Check(report.Errors, arena.EnemyActors.Count == 1, $"Expected 1 enemy actor, got {arena.EnemyActors.Count}.");

        CaptureAndValidateCommandRootMetrics(hud, report);
        Check(report.Errors, report.PrimaryRootButtons == 4, $"Stage 0 expected 4 primary root buttons, got {report.PrimaryRootButtons}.");
        Check(report.Errors, report.TotalRootButtons <= 10, $"Stage 0 total_root_buttons exceeded 10: {report.TotalRootButtons}.");
        Check(report.Errors, report.BackRowVisible == false, "Stage 0 Back Row should be hidden.");
        Check(report.Errors, report.ReserveVentPillVisible == false, "Stage 0 Reserve Vent pill should be hidden.");
        Check(report.Errors, report.StrainPillVisible == false, "Stage 0 Strain pill should be hidden.");
        Check(report.Errors, report.DragonCmdVisible == false, "Stage 0 Dragon command should be hidden.");

        // Tactics drawer hides Formations when solo
        await SendActionAsync("combat_tactics");
        await WaitFramesAsync(2);
        Check(report.Errors, hud.CurrentUiState == CombatUiState.CommandSubDrawer, $"Expected Tactics CommandSubDrawer, got {hud.CurrentUiState}.");
        Button? formBtn = hud.FindChild("BtnForm_Standard", recursive: true, owned: false) as Button;
        Check(report.Errors, formBtn is null || !formBtn.IsVisibleInTree(), "Formation selector should be hidden when Party == 1.");
        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(2);
        Check(report.Errors, hud.CurrentUiState == CombatUiState.CommandRoot, "Cancel from Tactics did not return to CommandRoot.");

        // QuickInspect gated off before Stage 1 (ScanCodex not unlocked yet)
        await SendActionAsync("combat_inspect");
        await WaitFramesAsync(2);
        Check(report.Errors, hud.CurrentUiState == CombatUiState.CommandRoot, "QuickInspect should remain gated at Stage 0.");

        // Cancel on Hero 0 must not underflow
        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(1);
        Check(report.Errors, hud.CurrentUiState == CombatUiState.CommandRoot && hud.ActiveHeroPartySlot == 0, "Cancel on Hero 0 caused unexpected slot/state shift.");

        // Attack -> TargetSelect -> Cancel -> CommandRoot
        await ActivateNamedButtonAsync(hud, "BtnCmdAttack", report.Errors);
        Check(report.Errors, hud.CurrentUiState == CombatUiState.TargetSelect, $"Expected TargetSelect after Attack, got {hud.CurrentUiState}.");
        Control? reticle = hud.FindChild("TargetReticleOverlay", recursive: true, owned: false) as Control;
        Control? nameplate = hud.FindChild("EnemyTargetNameplate", recursive: true, owned: false) as Control;
        Check(report.Errors, reticle is not null && reticle.IsVisibleInTree(), "TargetReticleOverlay not visible in TargetSelect.");
        Check(report.Errors, nameplate is not null && nameplate.IsVisibleInTree(), "EnemyTargetNameplate not visible in TargetSelect.");
        Check(report.Errors, !string.IsNullOrWhiteSpace(hud.ActiveTargetName), "ActiveTargetName was empty in TargetSelect.");
        string targetedName = hud.ActiveTargetName;

        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(2);
        Check(report.Errors, hud.CurrentUiState == CombatUiState.CommandRoot, "Cancel from TargetSelect did not return to CommandRoot.");

        // Round 1: Real Attack -> TargetSelect -> Confirm & sample Executing open stage
        await ActivateNamedButtonAsync(hud, "BtnCmdAttack", report.Errors);
        Check(report.Errors, hud.CurrentUiState == CombatUiState.TargetSelect, "Expected TargetSelect before Round 1 confirm.");
        double minExecOpen = await AwaitRoundAndSampleExecutingAsync(
            arena,
            () => SendActionAsync(GameSession.InputActions.Interact),
            report.OpenStageRatioRoot,
            report.Errors);
        report.OpenStageRatioExecuting = minExecOpen;

        // Finish pack_valley_scout via real Ember Cut / Attack UI flow until BattleSummary
        int roundsPlayed = 1;
        while (combat.Outcome == CombatOutcome.Ongoing && roundsPlayed < 10)
        {
            await WaitFramesAsync(2);
            if (hud.CurrentUiState != CombatUiState.CommandRoot)
            {
                break;
            }

            await ActivateNamedButtonAsync(hud, "BtnCmdSkills", report.Errors);
            Button? emberCut = FindVisibleSubDrawerButton(hud, "Ember Cut");
            if (emberCut is not null && !emberCut.Disabled)
            {
                await ActivateButtonControlAsync(emberCut);
            }
            else
            {
                await SendActionAsync(GameSession.InputActions.Cancel);
                await ActivateNamedButtonAsync(hud, "BtnCmdAttack", report.Errors);
            }

            if (hud.CurrentUiState == CombatUiState.TargetSelect)
            {
                await AwaitRoundCompletionFastAsync(arena, () => SendActionAsync(GameSession.InputActions.Interact));
            }

            roundsPlayed++;
        }

        await WaitFramesAsync(3);
        Check(report.Errors, combat.Outcome == CombatOutcome.Victory, $"Expected Victory vs pack_valley_scout, got {combat.Outcome}.");
        Check(report.Errors, hud.CurrentUiState == CombatUiState.BattleSummary && hud.IsSummaryVisible, $"Expected BattleSummary visible on victory, got {hud.CurrentUiState} (IsSummaryVisible={hud.IsSummaryVisible}).");

        PopulateProgressionFields(session.State, session.Db, report);
        report.Details["targeted_enemy_name"] = targetedName;
        report.Details["rounds_to_victory"] = roundsPlayed;
        report.Details["battle_summary_visible"] = hud.IsSummaryVisible;
        report.Details["solo_battle_outcome"] = combat.Outcome.ToString();

        _main.ExitCombatCleanly();
        await WaitFramesAsync(2);
    }

    // =========================================================================
    // Scenario 2: combat_stage1_duo
    // =========================================================================

    private async Task RunCombatStage1DuoAsync(HeadlessE2eProbeReport report)
    {
        GameSession session = RequireInitializedSession();
        _main.ClearPendingStoryBeats();
        session.StartNewGame(DifficultyPreset.Normal, ngPlus: false, startMode: GameStartMode.StoryCampaign);
        session.DebugSetNeutralRng(true);
        StoryProgressionEngine.AdvanceToStoryStage(session.State, session.Db, 1);

        _main.TransitionToZone(MicroContinentEngine.ValleyZoneId, "default");
        await WaitFramesAsync(2);
        _main.StartBattleEncounter("pack_valley_boars", isAmbushEx: false);
        await WaitFramesAsync(3);

        IsometricCombatArenaController arena = RequireActiveArena();
        CombatHudController hud = arena.Hud;
        CombatState combat = session.ActiveCombat ?? throw new InvalidOperationException("ActiveCombat is null.");

        VerifyAll21SemanticControlNames(hud, report.Errors);
        Check(report.Errors, arena.HeroActors.Count == 2, $"Expected 2 hero actors at Stage 1, got {arena.HeroActors.Count}.");

        Control? plate0 = hud.FindChild("FrontHeroPlate_0", recursive: true, owned: false) as Control;
        Control? plate1 = hud.FindChild("FrontHeroPlate_1", recursive: true, owned: false) as Control;
        Control? plate2 = hud.FindChild("FrontHeroPlate_2", recursive: true, owned: false) as Control;
        Check(report.Errors, plate0 is not null && plate0.IsVisibleInTree(), "FrontHeroPlate_0 should be visible.");
        Check(report.Errors, plate1 is not null && plate1.IsVisibleInTree(), "FrontHeroPlate_1 should be visible.");
        Check(report.Errors, plate2 is null || !plate2.IsVisibleInTree(), "FrontHeroPlate_2 should be hidden for Duo party.");

        CaptureAndValidateCommandRootMetrics(hud, report);
        Check(report.Errors, report.PrimaryRootButtons == 4, $"Stage 1 expected 4 primary root buttons, got {report.PrimaryRootButtons}.");
        Check(report.Errors, report.BackRowVisible == false, "Stage 1 Back Row should be hidden.");
        Check(report.Errors, report.ReserveVentPillVisible == false, "Stage 1 Reserve Vent pill should be hidden.");
        Check(report.Errors, report.StrainPillVisible == false, "Stage 1 Strain pill should be hidden.");
        Check(report.Errors, report.DragonCmdVisible == false, "Stage 1 Dragon command should be hidden.");

        // Free QuickInspect (Scan) popover + target cycling with 0 turns spent
        int initialEnemyIdx = hud.SelectedEnemyIndex;
        await SendActionAsync("combat_inspect");
        await WaitFramesAsync(2);
        bool quickInspectOpened = hud.CurrentUiState == CombatUiState.QuickInspect;
        Check(report.Errors, quickInspectOpened, $"Expected QuickInspect, got {hud.CurrentUiState}.");
        Control? inspectPop = hud.FindChild("CombatQuickInspectPopover", recursive: true, owned: false) as Control;
        bool inspectPopVisible = inspectPop is not null && inspectPop.IsVisibleInTree();
        Check(report.Errors, inspectPopVisible, "CombatQuickInspectPopover not visible.");
        bool enemyMarkedScanned = hud.SelectedEnemyIndex >= 0 &&
                                  hud.SelectedEnemyIndex < combat.Enemies.Count &&
                                  combat.Enemies[hud.SelectedEnemyIndex].IsScanned;
        Check(report.Errors, enemyMarkedScanned, "QuickInspect did not mark inspected enemy IsScanned.");
        bool quickInspectScanned = quickInspectOpened && inspectPopVisible && enemyMarkedScanned;

        bool cycledInspect = false;
        if (combat.Enemies.Count > 1)
        {
            await SendActionAsync(GameSession.InputActions.MoveRight);
            await WaitFramesAsync(1);
            cycledInspect = hud.SelectedEnemyIndex != initialEnemyIdx;
            Check(report.Errors, cycledInspect, "QuickInspect move_right did not cycle enemy target.");
        }

        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(2);
        Check(report.Errors, hud.CurrentUiState == CombatUiState.CommandRoot && combat.RoundNumber == 1, "QuickInspect cancel did not return cleanly to CommandRoot Round 1.");

        // Queue Hero 0 (Kael) -> Azure Crescent on Enemy 0 -> auto-advance to Hero 1 (Torin)
        await QueueSkillByNameAsync(hud, "Azure Crescent", report.Errors, confirmTarget: true);
        await WaitFramesAsync(2);
        Check(report.Errors, hud.ActiveHeroPartySlot == 1, $"Expected auto-advance to Slot 1 (Torin), got slot {hud.ActiveHeroPartySlot}.");

        // Open Torin's Skills -> live hovering Chain Bracket preview (Gale Fang -> Azure Crescent)
        await ActivateNamedButtonAsync(hud, "BtnCmdSkills", report.Errors);
        Button? galeFangBtn = FindVisibleSubDrawerButton(hud, "Gale Fang");
        Check(report.Errors, galeFangBtn is not null, "Could not find Torin's Gale Fang in Skills drawer.");
        if (galeFangBtn is not null)
        {
            galeFangBtn.GrabFocus();
            await WaitFramesAsync(2);
        }

        int previewChainCount = hud.LastInitiativePreview?.ChainBrackets.Count ?? 0;
        Check(report.Errors, previewChainCount >= 1, $"Expected live Chain Bracket preview >= 1 when hovering Gale Fang + Azure Crescent, got {previewChainCount}.");

        // Cancel out of Skills -> Cancel in CommandRoot on Slot 1 steps back to Slot 0 (Kael)!
        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(2);
        bool onSlot1BeforeStepBack = hud.CurrentUiState == CombatUiState.CommandRoot && hud.ActiveHeroPartySlot == 1;
        Check(report.Errors, onSlot1BeforeStepBack, "Expected CommandRoot on Slot 1 after closing Skills.");

        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(2);
        bool cancelStepBackVerified = onSlot1BeforeStepBack &&
                                      hud.CurrentUiState == CombatUiState.CommandRoot &&
                                      hud.ActiveHeroPartySlot == 0 &&
                                      combat.QueuedFrontOrders[0] is null;
        Check(report.Errors, cancelStepBackVerified, $"Cancel step-back from Slot 1 failed (slot={hud.ActiveHeroPartySlot}, order0Null={combat.QueuedFrontOrders[0] is null}).");

        // Re-queue Kael Azure Crescent + Torin Gale Fang -> animated Executing round!
        await QueueSkillByNameAsync(hud, "Azure Crescent", report.Errors, confirmTarget: true);
        await WaitFramesAsync(2);
        Check(report.Errors, hud.ActiveHeroPartySlot == 1, "Failed to advance back to Slot 1 after re-queueing Kael.");

        await QueueSkillByNameAsync(hud, "Gale Fang", report.Errors, confirmTarget: false);
        Check(report.Errors, hud.CurrentUiState == CombatUiState.TargetSelect, $"Expected TargetSelect for Torin Gale Fang, got {hud.CurrentUiState}.");

        double minExecOpen = await AwaitRoundAndSampleExecutingAsync(
            arena,
            () => SendActionAsync(GameSession.InputActions.Interact),
            report.OpenStageRatioRoot,
            report.Errors);
        report.OpenStageRatioExecuting = minExecOpen;

        int comboEvents = session.State.Telemetry.Entries.Count(e => e.EventType == TelemetryEventType.Combo);
        Check(report.Errors, comboEvents >= 1, $"Expected >= 1 Combo telemetry event in Stage 1 Duo round, got {comboEvents}.");

        PopulateProgressionFields(session.State, session.Db, report);
        report.Details["quick_inspect_scanned"] = quickInspectScanned;
        report.Details["quick_inspect_cycled"] = cycledInspect;
        report.Details["preview_chain_brackets"] = previewChainCount;
        report.Details["cancel_step_back_verified"] = cancelStepBackVerified;
        report.Details["combo_telemetry_events"] = comboEvents;

        _main.ExitCombatCleanly();
        await WaitFramesAsync(2);
    }

    // =========================================================================
    // Scenario 3: combat_stage2_trio_loom
    // =========================================================================

    private async Task RunCombatStage2TrioLoomAsync(HeadlessE2eProbeReport report)
    {
        GameSession session = RequireInitializedSession();
        _main.ClearPendingStoryBeats();
        session.StartNewGame(DifficultyPreset.Normal, ngPlus: false, startMode: GameStartMode.StoryCampaign);
        session.DebugSetNeutralRng(true);
        StoryProgressionEngine.AdvanceToStoryStage(session.State, session.Db, 2);

        _main.TransitionToZone(MicroContinentEngine.ValleyZoneId, "default");
        await WaitFramesAsync(2);
        _main.StartBattleEncounter("pack_valley_kites", isAmbushEx: false);
        await WaitFramesAsync(3);

        IsometricCombatArenaController arena = RequireActiveArena();
        CombatHudController hud = arena.Hud;
        CombatState combat = session.ActiveCombat ?? throw new InvalidOperationException("ActiveCombat is null.");

        VerifyAll21SemanticControlNames(hud, report.Errors);
        Check(report.Errors, arena.HeroActors.Count == 3, $"Expected 3 hero actors at Stage 2, got {arena.HeroActors.Count}.");

        CaptureAndValidateCommandRootMetrics(hud, report);
        Check(report.Errors, report.PrimaryRootButtons == 5, $"Stage 2 expected 5 primary root buttons (Kael + Dragon), got {report.PrimaryRootButtons}.");
        Check(report.Errors, report.BackRowVisible == false, "Stage 2 Back Row should remain hidden (3 heroes).");
        Check(report.Errors, report.ReserveVentPillVisible == false, "Stage 2 Reserve Vent pill should be hidden.");
        Check(report.Errors, report.StrainPillVisible == true, "Stage 2 Strain pill should be visible.");
        Check(report.Errors, report.DragonCmdVisible == true, "Stage 2 Dragon button should be visible for Kael.");

        // Tactics drawer reveals all 5 Formations
        await SendActionAsync("combat_tactics");
        await WaitFramesAsync(2);
        Button? relayBtn = hud.FindChild("BtnForm_Relay", recursive: true, owned: false) as Button;
        Button? standardBtn = hud.FindChild("BtnForm_Standard", recursive: true, owned: false) as Button;
        bool relayVisible = relayBtn is not null && relayBtn.IsVisibleInTree();
        bool switchedToRelay = false;
        bool restoredStandard = false;
        Check(report.Errors, relayVisible, "BtnForm_Relay should be visible in Stage 2 Tactics.");
        if (relayBtn is not null)
        {
            await ActivateButtonControlAsync(relayBtn);
            switchedToRelay = combat.ActiveFormation == FormationType.Relay;
            Check(report.Errors, switchedToRelay, $"Expected Relay formation, got {combat.ActiveFormation}.");
        }

        if (standardBtn is not null && standardBtn.IsVisibleInTree())
        {
            await ActivateButtonControlAsync(standardBtn);
            restoredStandard = combat.ActiveFormation == FormationType.Standard;
            Check(report.Errors, restoredStandard, "Failed to restore Standard formation.");
        }

        bool formationToggledInTactics = relayVisible && switchedToRelay && restoredStandard;

        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(2);

        // Open real AspectLoomModal via BtnCmdDragon & verify progressive Stage 2 unlock visibility
        await ActivateNamedButtonAsync(hud, "BtnCmdDragon", report.Errors);
        await WaitFramesAsync(2);
        Check(report.Errors, arena.AspectLoomModal.IsOpen, "AspectLoomModal did not open when clicking BtnCmdDragon.");

        Button? whelpBtn = arena.AspectLoomModal.FindChild("BtnLoomChassis_chassis_whelp", recursive: true, owned: false) as Button;
        Button? vanguardBtn = arena.AspectLoomModal.FindChild("BtnLoomChassis_chassis_vanguard", recursive: true, owned: false) as Button;
        Button? bondBtn = arena.AspectLoomModal.FindChild("BtnLoomChassis_chassis_bond", recursive: true, owned: false) as Button;
        Check(report.Errors, whelpBtn is not null && whelpBtn.IsVisibleInTree(), "Stage 2 should show chassis_whelp in AspectLoomModal.");
        Check(report.Errors, vanguardBtn is null || !vanguardBtn.IsVisibleInTree(), "Stage 2 should hide locked chassis_vanguard.");
        Check(report.Errors, bondBtn is null || !bondBtn.IsVisibleInTree(), "Stage 2 should hide locked chassis_bond.");

        await ActivateNamedButtonAsync(arena.AspectLoomModal, "BtnLoomAffinity_affinity_ember", report.Errors);
        Button? confirmSplice = FindButtonByTextPrefix(arena.AspectLoomModal, "Queue Splice:");
        Check(report.Errors, confirmSplice is not null && confirmSplice.IsVisibleInTree() && !confirmSplice.Disabled, "AspectLoomModal Queue Splice confirm button unavailable.");
        if (confirmSplice is not null)
        {
            await ActivateButtonControlAsync(confirmSplice);
        }

        await WaitFramesAsync(2);
        Check(report.Errors, !arena.AspectLoomModal.IsOpen, "AspectLoomModal did not close after confirming splice.");
        Check(report.Errors, hud.ActiveHeroPartySlot == 1, $"Expected auto-advance to Slot 1 (Torin) after queuing Transform, got slot {hud.ActiveHeroPartySlot}.");

        // On Torin (Slot 1): Dragon hidden, Kith Art tab visible with Gale Rend!
        Check(report.Errors, !hud.IsDragonCommandVisible(), "Dragon command should not be visible on Torin's turn.");
        await ActivateNamedButtonAsync(hud, "BtnCmdSkills", report.Errors);
        Button? kithTab = hud.FindChild("BtnTabKithArt", recursive: true, owned: false) as Button;
        bool kithTabVisible = kithTab is not null && kithTab.IsVisibleInTree();
        Check(report.Errors, kithTabVisible, "BtnTabKithArt should be visible in Stage 2 Skills drawer.");
        await SendActionAsync(GameSession.InputActions.MoveRight);
        await WaitFramesAsync(2);
        Button? kithRow = FindVisibleSubDrawerButton(hud, "Gale Rend");
        Check(report.Errors, kithRow is not null, "Torin's Kith Art 'Gale Rend' not visible in Kith tab.");
        bool kithTabVerified = kithTabVisible && kithRow is not null;
        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(2);

        // Torin Guard -> Lyra Guard -> animated Executing round!
        await ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors);
        await WaitFramesAsync(2);
        Check(report.Errors, hud.ActiveHeroPartySlot == 2, $"Expected Slot 2 (Lyra) after Torin Guard, got {hud.ActiveHeroPartySlot}.");

        double minExecOpen = await AwaitRoundAndSampleExecutingAsync(
            arena,
            () => ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors),
            report.OpenStageRatioRoot,
            report.Errors);
        report.OpenStageRatioExecuting = minExecOpen;

        Check(report.Errors, combat.Dragon.IsActive, "Kael Dragon form did not activate after Round 1.");
        Check(report.Errors, combat.ActiveStrain >= 10, $"Expected ActiveStrain >= 10 after Whelp+Ember transform, got {combat.ActiveStrain}.");

        PopulateProgressionFields(session.State, session.Db, report);
        report.Details["formation_toggled_in_tactics"] = formationToggledInTactics;
        report.Details["kith_tab_verified"] = kithTabVerified;
        report.Details["dragon_active_after_round1"] = combat.Dragon.IsActive;
        report.Details["active_strain_after_round1"] = combat.ActiveStrain;

        _main.ExitCombatCleanly();
        await WaitFramesAsync(2);
    }

    // =========================================================================
    // Scenario 4: combat_stage3_reserve
    // =========================================================================

    private async Task RunCombatStage3ReserveAsync(HeadlessE2eProbeReport report)
    {
        GameSession session = RequireInitializedSession();
        _main.ClearPendingStoryBeats();
        session.StartNewGame(DifficultyPreset.Normal, ngPlus: false, startMode: GameStartMode.StoryCampaign);
        session.DebugSetNeutralRng(true);
        StoryProgressionEngine.AdvanceToStoryStage(session.State, session.Db, 3);

        _main.TransitionToZone(MicroContinentEngine.ValleyZoneId, "default");
        await WaitFramesAsync(2);
        _main.StartBattleEncounter("pack_valley_kites", isAmbushEx: false);
        await WaitFramesAsync(3);

        IsometricCombatArenaController arena = RequireActiveArena();
        CombatHudController hud = arena.Hud;
        CombatState combat = session.ActiveCombat ?? throw new InvalidOperationException("ActiveCombat is null.");

        VerifyAll21SemanticControlNames(hud, report.Errors);
        Check(report.Errors, arena.HeroActors.Count == 4, $"Expected 4 hero actors (3+1) at Stage 3, got {arena.HeroActors.Count}.");

        // 0% Strain checks: Back Row visible, Reserve Vent pill HIDDEN!
        Control? backChip3 = hud.FindChild("BackHeroChip_3", recursive: true, owned: false) as Control;
        Check(report.Errors, hud.IsBackRowVisible() && backChip3 is not null && backChip3.IsVisibleInTree(), "Stage 3 Back Row chip 3 should be visible.");
        bool ventAt0Strain = hud.IsReserveVentPillVisible();
        Check(report.Errors, !ventAt0Strain, "Stage 3 Reserve Vent pill MUST be hidden at 0% Strain.");
        Check(report.Errors, hud.IsStrainPillVisible(), "Stage 3 Strain pill should be visible.");
        Check(report.Errors, hud.IsDragonCommandVisible(), "Stage 3 Dragon command should be visible.");

        // Inline 0-AP Row Swap on Slot 1 (Torin <-> Brenna)
        await SelectFrontSlotAsync(hud, 1);
        CombatantState? beforeFront1 = FormationRules.GetHeroAtSlot(combat, 1);
        CombatantState? beforeBack3 = FormationRules.GetHeroAtSlot(combat, 3);
        int apBeforeSwap = beforeFront1?.CurrentAp ?? 0;
        await SendActionAsync("combat_swap_next");
        await WaitFramesAsync(2);

        CombatantState? afterFront1 = FormationRules.GetHeroAtSlot(combat, 1);
        CombatantState? afterBack3 = FormationRules.GetHeroAtSlot(combat, 3);
        bool inlineSwapWorked = beforeFront1 is not null && beforeBack3 is not null &&
                                afterFront1?.DefinitionId == beforeBack3.DefinitionId &&
                                afterBack3?.DefinitionId == beforeFront1.DefinitionId &&
                                afterBack3.CurrentAp == apBeforeSwap;
        Check(report.Errors, inlineSwapWorked, "Inline 0-AP Row Swap failed between Slot 1 and Back Slot 3.");

        // Swap back so Torin is Front 1 and Brenna is Back 3
        await SendActionAsync("combat_swap_prev");
        await WaitFramesAsync(2);
        bool swapBackWorked = FormationRules.GetHeroAtSlot(combat, 3)?.DefinitionId == "hero_brenna";
        Check(report.Errors, swapBackWorked, "Swap-back did not return Brenna to Back Slot 3.");

        // Return to Slot 0 (Kael)
        await SelectFrontSlotAsync(hud, 0);

        // Round 1 (genuine 0% -> 15% Strain): Kael uses Resonance Spark (+15% Strain) on Enemy 2 (Briar Tusk); Torin & Lyra Guard
        await QueueSkillByNameAsync(hud, "Resonance Spark", report.Errors, confirmTarget: false);
        if (hud.CurrentUiState == CombatUiState.TargetSelect)
        {
            // Target highest-HP living enemy (Briar Tusk) so combat continues cleanly
            for (int t = 0; t < combat.Enemies.Count; t++)
            {
                if (hud.SelectedEnemyIndex == combat.Enemies.Count - 1)
                {
                    break;
                }

                await SendActionAsync(GameSession.InputActions.MoveRight);
            }

            await SendActionAsync(GameSession.InputActions.Interact);
            await WaitFramesAsync(2);
        }

        await ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors);
        await WaitFramesAsync(2);
        await AwaitRoundCompletionFastAsync(arena, () => ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors));
        await WaitFramesAsync(2);

        int strainAfterR1 = combat.ActiveStrain;
        bool ventAt15Strain = hud.IsReserveVentPillVisible();
        Check(report.Errors, strainAfterR1 == 15, $"Expected 15% Strain after Round 1 Resonance Spark, got {strainAfterR1}%.");
        Check(report.Errors, !ventAt15Strain, "Reserve Vent pill MUST stay hidden at 15% Strain (< Brenna's 25% min cost).");

        // Round 2 (genuine 15% -> 25% Strain): Kael opens AspectLoomModal (verify F15 Bond partner filtering!),
        // selects Whelp + Ember (+10% entry Strain, 0 dmg); Torin & Lyra Guard.
        await ActivateNamedButtonAsync(hud, "BtnCmdDragon", report.Errors);
        await WaitFramesAsync(2);
        bool loomOpenedR2 = arena.AspectLoomModal.IsOpen;
        Check(report.Errors, loomOpenedR2, "AspectLoomModal did not open in Stage 3 Round 2.");

        await ActivateNamedButtonAsync(arena.AspectLoomModal, "BtnLoomChassis_chassis_bond", report.Errors);
        Button? partnerTorin = arena.AspectLoomModal.FindChild("BtnLoomPartner_hero_torin", recursive: true, owned: false) as Button;
        Button? partnerLyra = arena.AspectLoomModal.FindChild("BtnLoomPartner_hero_lyra", recursive: true, owned: false) as Button;
        Button? partnerBrenna = arena.AspectLoomModal.FindChild("BtnLoomPartner_hero_brenna", recursive: true, owned: false) as Button;
        Button? partnerJuno = arena.AspectLoomModal.FindChild("BtnLoomPartner_hero_juno", recursive: true, owned: false) as Button;
        bool partnerTorinVisible = partnerTorin is not null && partnerTorin.IsVisibleInTree();
        bool partnerLyraVisible = partnerLyra is not null && partnerLyra.IsVisibleInTree();
        bool partnerBrennaHidden = partnerBrenna is null || !partnerBrenna.IsVisibleInTree();
        bool partnerJunoHidden = partnerJuno is null || !partnerJuno.IsVisibleInTree();
        Check(report.Errors, partnerTorinVisible, "F15: Front-Row recruited Torin should be visible in Bond partners.");
        Check(report.Errors, partnerLyraVisible, "F15: Front-Row recruited Lyra should be visible in Bond partners.");
        Check(report.Errors, partnerBrennaHidden, "F15: Back-Row Brenna should be hidden from Front-Row Bond partners.");
        Check(report.Errors, partnerJunoHidden, "F15: Unrecruited Juno should be hidden from Bond partners.");
        bool f15BondPartnerFilteringVerified = loomOpenedR2 && partnerTorinVisible && partnerLyraVisible && partnerBrennaHidden && partnerJunoHidden;

        await ActivateNamedButtonAsync(arena.AspectLoomModal, "BtnLoomChassis_chassis_whelp", report.Errors);
        await ActivateNamedButtonAsync(arena.AspectLoomModal, "BtnLoomAffinity_affinity_ember", report.Errors);
        Button? confirmSplice = FindButtonByTextPrefix(arena.AspectLoomModal, "Queue Splice:");
        Check(report.Errors, confirmSplice is not null && !confirmSplice.Disabled, "Queue Splice button unavailable in Stage 3 Round 2.");
        if (confirmSplice is not null)
        {
            await ActivateButtonControlAsync(confirmSplice);
        }

        await WaitFramesAsync(2);
        await ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors);
        await WaitFramesAsync(2);
        await AwaitRoundCompletionFastAsync(arena, () => ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors));
        await WaitFramesAsync(3);

        // Round 3: Strain >= 25% (Brenna's Stonewall Vent cost!) -> Reserve Vent Pill IS NOW VISIBLE!
        int strainAtR3 = combat.ActiveStrain;
        Check(report.Errors, strainAtR3 >= 25, $"Expected Strain >= 25% at Stage 3 Round 3, got {strainAtR3}%.");
        CaptureAndValidateCommandRootMetrics(hud, report);
        Check(report.Errors, report.BackRowVisible == true, "Stage 3 Round 3 back_row_visible must be true.");
        Check(report.Errors, report.ReserveVentPillVisible == true, $"Stage 3 Round 3 reserve_vent_pill_visible must be true at {strainAtR3}% Strain.");
        Check(report.Errors, report.StrainPillVisible == true, "Stage 3 Round 3 strain_pill_visible must be true.");
        Check(report.Errors, report.DragonCmdVisible == true, "Stage 3 Round 3 dragon_cmd_visible must be true.");

        // Press R (combat_vent) -> queue Brenna's Stonewall Vent -> execute animated Round 3!
        await SendActionAsync("combat_vent");
        await WaitFramesAsync(2);
        Check(report.Errors, hud.CurrentUiState == CombatUiState.CommandSubDrawer && hud.ActiveSubDrawerMode == CombatSubDrawerMode.ReserveVent, "combat_vent did not open ReserveVent drawer.");
        Button? ventRow = FindVisibleSubDrawerButton(hud, "Stonewall Vent");
        Check(report.Errors, ventRow is not null && !ventRow.Disabled, "Brenna's Stonewall Vent not available in ReserveVent drawer.");
        if (ventRow is not null)
        {
            await ActivateButtonControlAsync(ventRow);
        }

        await WaitFramesAsync(2);
        Check(report.Errors, combat.QueuedReserveVent is not null, "QueuedReserveVent remained null after activating Stonewall Vent.");

        await ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors);
        await WaitFramesAsync(2);
        await ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors);
        await WaitFramesAsync(2);

        double minExecOpen = await AwaitRoundAndSampleExecutingAsync(
            arena,
            async () =>
            {
                await ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors);
                await ConfirmSafeguardOrManualPromptIfActiveAsync(hud);
            },
            report.OpenStageRatioRoot,
            report.Errors);
        report.OpenStageRatioExecuting = minExecOpen;

        PopulateProgressionFields(session.State, session.Db, report);
        report.Details["inline_row_swap_verified"] = inlineSwapWorked && swapBackWorked;
        report.Details["vent_pill_at_0_strain"] = ventAt0Strain;
        report.Details["strain_after_round1"] = strainAfterR1;
        report.Details["vent_pill_at_15_strain"] = ventAt15Strain;
        report.Details["strain_at_round3"] = strainAtR3;
        report.Details["f15_bond_partner_filtering_verified"] = f15BondPartnerFilteringVerified;

        _main.ExitCombatCleanly();
        await WaitFramesAsync(2);
    }

    // =========================================================================
    // Scenario 5: combat_full_6_sandbox
    // =========================================================================

    private async Task RunCombatFull6SandboxAsync(HeadlessE2eProbeReport report)
    {
        GameSession session = RequireInitializedSession();
        _main.ClearPendingStoryBeats();
        session.StartNewGame(DifficultyPreset.Normal, ngPlus: false, startMode: GameStartMode.VerticalSliceSandbox);
        session.DebugSetNeutralRng(true);

        _main.TransitionToZone(MicroContinentEngine.HavenZoneId, "plot_arena");
        await WaitFramesAsync(2);
        _main.StartBattleEncounter("pack_haven_golem", isAmbushEx: false, practiceGolemMode: "neutral");
        await WaitFramesAsync(3);

        IsometricCombatArenaController arena = RequireActiveArena();
        CombatHudController hud = arena.Hud;
        CombatState combat = session.ActiveCombat ?? throw new InvalidOperationException("ActiveCombat is null.");

        VerifyAll21SemanticControlNames(hud, report.Errors);
        Check(report.Errors, arena.HeroActors.Count == 6, $"Expected 6 hero actors (3+3), got {arena.HeroActors.Count}.");

        for (int s = 0; s < 3; s++)
        {
            Control? fp = hud.FindChild($"FrontHeroPlate_{s}", recursive: true, owned: false) as Control;
            Check(report.Errors, fp is not null && fp.IsVisibleInTree(), $"FrontHeroPlate_{s} should be visible.");
        }

        for (int b = 3; b < 6; b++)
        {
            Control? bc = hud.FindChild($"BackHeroChip_{b}", recursive: true, owned: false) as Control;
            Check(report.Errors, bc is not null && bc.IsVisibleInTree(), $"BackHeroChip_{b} should be visible.");
        }

        Control? golemRootCheck = hud.FindChild("PracticeGolemTacticsSection", recursive: true, owned: false) as Control;
        bool golemHiddenAtRoot = golemRootCheck is null || !golemRootCheck.IsVisibleInTree();
        Check(report.Errors, golemHiddenAtRoot, "PracticeGolem controls must be tucked inside Tactics, not CommandRoot.");

        // Capture initial 0%-Strain 3+3 CommandRoot telemetry
        CaptureAndValidateCommandRootMetrics(hud, report);
        Check(report.Errors, report.PrimaryRootButtons == 5, $"6-hero Sandbox expected 5 primary root buttons, got {report.PrimaryRootButtons}.");
        Check(report.Errors, report.TotalRootButtons <= 10, $"6-hero Sandbox total_root_buttons exceeded 10: {report.TotalRootButtons}.");
        Check(report.Errors, report.BackRowVisible == true, "6-hero Sandbox back_row_visible must be true.");
        Check(report.Errors, report.ReserveVentPillVisible == false, "6-hero Sandbox at 0% Strain should hide Reserve Vent pill.");
        Check(report.Errors, report.StrainPillVisible == true, "6-hero Sandbox strain_pill_visible must be true.");
        Check(report.Errors, report.DragonCmdVisible == true, "6-hero Sandbox dragon_cmd_visible must be true.");

        // Tab focus escape suppression check
        Control? focusBeforeTab = GetViewport()?.GuiGetFocusOwner();
        await SendTabKeyAsync();
        Control? focusAfterTab = GetViewport()?.GuiGetFocusOwner();
        bool tabFocusSuppressed = focusBeforeTab is not null && ReferenceEquals(focusBeforeTab, focusAfterTab);
        Check(report.Errors, tabFocusSuppressed, "Tab key unexpectedly escaped HUD focus!");

        // Golem Drill Controls tucked inside Tactics drawer
        await SendActionAsync("combat_tactics");
        await WaitFramesAsync(2);
        Control? golemSection = hud.FindChild("PracticeGolemTacticsSection", recursive: true, owned: false) as Control;
        Button? barrier100Btn = hud.FindChild("BtnGolemMode_flat_barrier_100", recursive: true, owned: false) as Button;
        Button? neutralBtn = hud.FindChild("BtnGolemMode_neutral", recursive: true, owned: false) as Button;
        Button? retreatBtn = hud.FindChild("BtnGolemRetreat", recursive: true, owned: false) as Button;
        bool golemSectionVisible = golemSection is not null && golemSection.IsVisibleInTree();
        bool barrier100Visible = barrier100Btn is not null && barrier100Btn.IsVisibleInTree();
        bool retreatVisible = retreatBtn is not null && retreatBtn.IsVisibleInTree();
        Check(report.Errors, golemSectionVisible, "PracticeGolemTacticsSection not visible inside Tactics drawer.");
        Check(report.Errors, barrier100Visible, "BtnGolemMode_flat_barrier_100 not visible inside Tactics.");
        Check(report.Errors, retreatVisible, "BtnGolemRetreat not visible inside Tactics.");

        bool barrierApplied = false;
        if (barrier100Btn is not null)
        {
            await ActivateButtonControlAsync(barrier100Btn);
            barrierApplied = combat.Enemies[0].FlatBarrierValue == 100;
            Check(report.Errors, barrierApplied, $"Expected Golem FlatBarrierValue=100, got {combat.Enemies[0].FlatBarrierValue}.");
        }

        bool neutralRestored = false;
        if (neutralBtn is not null)
        {
            await ActivateButtonControlAsync(neutralBtn);
            neutralRestored = combat.Enemies[0].FlatBarrierValue == 0;
            Check(report.Errors, neutralRestored, $"Expected Golem FlatBarrierValue=0 after neutral restore, got {combat.Enemies[0].FlatBarrierValue}.");
        }

        bool golemTacticsVerified = golemHiddenAtRoot && golemSectionVisible && barrier100Visible && retreatVisible && barrierApplied && neutralRestored;

        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(2);

        // L combat_log drawer toggle
        await SendActionAsync("combat_log");
        await WaitFramesAsync(2);
        bool logOpened = hud.IsLogDrawerOpen;
        Check(report.Errors, logOpened, "combat_log (L) did not open CombatLogDrawer.");
        await SendActionAsync("combat_log");
        await WaitFramesAsync(2);
        bool logClosed = !hud.IsLogDrawerOpen;
        Check(report.Errors, logClosed, "combat_log (L) second press did not close CombatLogDrawer.");
        bool logDrawerToggleVerified = logOpened && logClosed;

        // 6-press 3-hero Basic Attack round with Smart Auto-Execute + live Executing open-stage sampling!
        int interactPresses = 0;
        bool enteredTargetSelectAll3 = true;
        for (int heroIdx = 0; heroIdx < 2; heroIdx++)
        {
            await SendActionAsync(GameSession.InputActions.Interact); // Attack -> TargetSelect
            interactPresses++;
            bool enteredTs = hud.CurrentUiState == CombatUiState.TargetSelect;
            enteredTargetSelectAll3 &= enteredTs;
            Check(report.Errors, enteredTs, $"Hero {heroIdx} interact 1 did not enter TargetSelect.");
            await SendActionAsync(GameSession.InputActions.Interact); // Confirm target -> auto-advance
            interactPresses++;
        }

        await SendActionAsync(GameSession.InputActions.Interact); // Hero 2 Attack -> TargetSelect
        interactPresses++;
        bool hero2EnteredTs = hud.CurrentUiState == CombatUiState.TargetSelect;
        enteredTargetSelectAll3 &= hero2EnteredTs;
        Check(report.Errors, hero2EnteredTs, "Hero 2 interact did not enter TargetSelect.");

        double minExecOpen = await AwaitRoundAndSampleExecutingAsync(
            arena,
            async () =>
            {
                await SendActionAsync(GameSession.InputActions.Interact); // 6th press -> Smart Auto-Execute!
                interactPresses++;
            },
            report.OpenStageRatioRoot,
            report.Errors);
        report.OpenStageRatioExecuting = minExecOpen;
        bool sixPressAttackRoundVerified = interactPresses == 6 && enteredTargetSelectAll3 && minExecOpen >= 0.88;
        Check(report.Errors, interactPresses == 6, $"Expected 6 interact presses for 3-hero attack round, got {interactPresses}.");

        // Worst-case 3+3 Kael + Reserve Vent button count & viewport verification via genuine Strain build
        await WaitFramesAsync(2);
        await QueueSkillByNameAsync(hud, "Resonance Spark", report.Errors, confirmTarget: true);
        await ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors);
        await AwaitRoundCompletionFastAsync(arena, () => ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors));
        await WaitFramesAsync(2);

        await ActivateNamedButtonAsync(hud, "BtnCmdDragon", report.Errors);
        await ActivateNamedButtonAsync(arena.AspectLoomModal, "BtnLoomChassis_chassis_whelp", report.Errors);
        await ActivateNamedButtonAsync(arena.AspectLoomModal, "BtnLoomAffinity_affinity_ember", report.Errors);
        Button? confirmSplice = FindButtonByTextPrefix(arena.AspectLoomModal, "Queue Splice:");
        if (confirmSplice is not null)
        {
            await ActivateButtonControlAsync(confirmSplice);
        }

        await WaitFramesAsync(2);
        await ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors);
        await AwaitRoundCompletionFastAsync(arena, () => ActivateNamedButtonAsync(hud, "BtnCmdGuard", report.Errors));
        await WaitFramesAsync(3);

        bool worstCaseVentVisible = hud.IsReserveVentPillVisible();
        int worstCaseTotalButtons = hud.CountVisibleInteractiveButtons();
        double worstCaseOpenRatio = Math.Round(1.0 - hud.ComputeOccludedScreenRatio(), 4);
        Check(report.Errors, worstCaseVentVisible, $"Worst-case 3+3 expected Reserve Vent pill visible at {combat.ActiveStrain}% Strain.");
        Check(report.Errors, worstCaseTotalButtons <= 10, $"Worst-case 3+3 total buttons exceeded 10: {worstCaseTotalButtons}.");
        Check(report.Errors, worstCaseOpenRatio >= 0.72, $"Worst-case 3+3 open stage fell below 0.72: {worstCaseOpenRatio}.");

        PopulateProgressionFields(session.State, session.Db, report);
        report.Details["tab_focus_suppressed"] = tabFocusSuppressed;
        report.Details["golem_tactics_verified"] = golemTacticsVerified;
        report.Details["log_drawer_toggle_verified"] = logDrawerToggleVerified;
        report.Details["six_press_attack_round_verified"] = sixPressAttackRoundVerified;
        report.Details["worst_case_3plus3_total_buttons"] = worstCaseTotalButtons;
        report.Details["worst_case_3plus3_open_ratio"] = worstCaseOpenRatio;
        report.Details["worst_case_3plus3_vent_visible"] = worstCaseVentVisible;

        _main.ExitCombatCleanly();
        await WaitFramesAsync(2);
    }

    // =========================================================================
    // Scenario 6: campaign_full_arc
    // =========================================================================

    private async Task RunCampaignFullArcAsync(HeadlessE2eProbeReport report)
    {
        GameSession session = RequireInitializedSession();
        _main.ClearPendingStoryBeats();

        // 1. Verify Title Screen dual CTA split
        _main.ReturnToTitleScreen();
        await WaitFramesAsync(2);
        Button? btnAdventure = _main.TitleScreen.FindChild("BtnStartNewAdventure", recursive: true, owned: false) as Button;
        Button? btnSandbox = _main.TitleScreen.FindChild("BtnStartFullRosterSandbox", recursive: true, owned: false) as Button;
        bool titleSplitVerified = btnAdventure is not null && btnAdventure.IsVisibleInTree() &&
                                  btnSandbox is not null && btnSandbox.IsVisibleInTree();
        Check(report.Errors, btnAdventure is not null && btnAdventure.IsVisibleInTree(), "Title Screen missing BtnStartNewAdventure.");
        Check(report.Errors, btnSandbox is not null && btnSandbox.IsVisibleInTree(), "Title Screen missing BtnStartFullRosterSandbox.");

        // 2. Click Start New Adventure -> Stage 0 Solo Kael in Pastoral Valley
        if (btnAdventure is not null)
        {
            await ActivateButtonControlAsync(btnAdventure);
        }
        else
        {
            session.StartNewGame(DifficultyPreset.Normal, ngPlus: false, startMode: GameStartMode.StoryCampaign);
            _main.TransitionToZone(MicroContinentEngine.ValleyZoneId, "default");
        }

        session.DebugSetNeutralRng(true);
        await WaitFramesAsync(4);

        double maxStoryFrameHeightPx = 0.0;
        bool allStoryDialoguesFitViewport = true;

        void FoldStoryDialogueMetrics((List<string> Expressions, double MaxFrameHeightPx, bool AllLinesFitViewport) result)
        {
            if (result.MaxFrameHeightPx > maxStoryFrameHeightPx)
            {
                maxStoryFrameHeightPx = result.MaxFrameHeightPx;
            }

            allStoryDialoguesFitViewport &= result.AllLinesFitViewport;
        }

        // Beat 0: OnZoneEnter live-world dialogue -> verify bottom-third live-world mode, viewport fit & per-line expressions
        bool beat0LiveWorld = _main.ActiveOverlay is DialogueBondOverlayController dlg0 && dlg0.IsLiveWorldStoryMode;
        Check(report.Errors, beat0LiveWorld, "beat_00_valley_arrival did not open in live-world bottom-third dialogue mode.");
        var beat0Result = await CompleteActiveStoryDialogueViaInputAsync(report.Errors, "beat_00_valley_arrival");
        FoldStoryDialogueMetrics(beat0Result);
        bool beat0HasNonNeutralExpression = beat0Result.Expressions.Any(e => !string.Equals(e, "neutral", StringComparison.OrdinalIgnoreCase));
        Check(report.Errors, beat0HasNonNeutralExpression,
            $"beat_00_valley_arrival did not render any non-neutral portrait expression (saw: {string.Join(", ", beat0Result.Expressions)}).");

        PastoralValleyController valley = RequirePastoralValley();
        await WaitFramesAsync(2);
        bool valleyStage0NoOverlap = VerifyExplorationHudNoTopOverlap(valley, report.Errors);

        Check(report.Errors, session.State.Party.Heroes.Count == 1, $"Stage 0 expected Party == 1, got {session.State.Party.Heroes.Count}.");
        Check(report.Errors, valley.VisibleCampfireCompanionCount == 1, $"Stage 0 expected 1 campfire billboard, got {valley.VisibleCampfireCompanionCount}.");
        Check(report.Errors, BondEngine.GetAvailableVignettes(session.State, session.Db, "camp_alder_hearth", true).Count == 0, "Stage 0 expected 0 available vignettes.");
        Check(report.Errors, valley.Hud.IsObjectiveBannerVisible && !string.IsNullOrWhiteSpace(valley.Hud.CurrentObjectiveText), "Stage 0 ExplorationHud CurrentObjectiveBanner should be visible.");
        Check(report.Errors, !valley.Hud.IsStrainVisible && !valley.Hud.IsMealBadgeVisible && !valley.Hud.IsHavenTicksVisible, "Stage 0 ExplorationHud should hide Strain/Meal/Haven Ticks.");
        Check(report.Errors, !session.IsZoneAccessible(MicroContinentEngine.HavenZoneId), "Stage 0 Haven must be locked.");
        Check(report.Errors, !session.IsZoneAccessible(MicroContinentEngine.RuinsZoneId), "Stage 0 Ruins must be locked.");

        // Stage 0 World Map UI lock check via BtnHudMap + locked Haven pin click + negative backend guard check
        bool stage0WorldMapLockOk = false;
        await ActivateNamedButtonAsync(valley.Hud, "BtnHudMap", report.Errors);
        await WaitFramesAsync(2);
        if (_main.ActiveOverlay is WorldMapOverlayController map0)
        {
            bool havenLockedPin = !map0.IsZonePinUnlocked(MicroContinentEngine.HavenZoneId);
            Check(report.Errors, havenLockedPin, "Stage 0 World Map should show Haven locked.");
            await ActivateNamedButtonAsync(map0, $"WorldMapPin_{MicroContinentEngine.HavenZoneId}", report.Errors);
            await WaitFramesAsync(2);
            Button? map0TravelBtn = map0.FindChild("BtnWorldMapFastTravel", recursive: true, owned: false) as Button;
            bool travelDisabledAtStage0 = map0TravelBtn is not null && map0TravelBtn.Disabled;
            bool stayedInValleyAtStage0 = ReferenceEquals(_main.ActiveOverlay, map0) &&
                                          string.Equals(_main.ActiveZone?.ZoneId, MicroContinentEngine.ValleyZoneId, StringComparison.Ordinal);
            Check(report.Errors, travelDisabledAtStage0, "Stage 0 BtnWorldMapFastTravel must be disabled when locked Haven pin is selected.");
            Check(report.Errors, stayedInValleyAtStage0, "Stage 0 locked Haven click should keep World Map open in Valley.");
            await SendActionAsync(GameSession.InputActions.Cancel);
            await WaitFramesAsync(2);
            bool closedMap0 = _main.ActiveOverlay is null;
            Check(report.Errors, closedMap0, "Cancel did not close Stage 0 World Map.");
            stage0WorldMapLockOk = havenLockedPin && travelDisabledAtStage0 && stayedInValleyAtStage0 && closedMap0;
        }
        else
        {
            report.Errors.Add("Stage 0 BtnHudMap did not open WorldMapOverlayController.");
        }

        ZoneTravelResult blockedHavenTravel = session.TravelToZone(MicroContinentEngine.HavenZoneId, viaFastTravelMap: true);
        Check(report.Errors, !blockedHavenTravel.Success, "Stage 0 travel to locked Haven should be rejected.");

        // Stage 0 unresolved ActionLabel, companion-specific warm hints (obstacle + all 4 forage nodes), and Mentor gating check
        InteractableNode3D? brambleGate = valley.FindInteractable("obs_valley_bramble_gate");
        InteractableNode3D? sunHareNode = valley.FindInteractable("forage_sun_hare");
        Check(report.Errors, brambleGate?.ActionLabel == "Clear Obstacle",
            $"Stage 0 unresolved obs_valley_bramble_gate ActionLabel expected 'Clear Obstacle', got '{brambleGate?.ActionLabel ?? "null"}'.");
        Check(report.Errors, sunHareNode?.ActionLabel == "Gather Reagent",
            $"Stage 0 unresolved forage_sun_hare ActionLabel expected 'Gather Reagent', got '{sunHareNode?.ActionLabel ?? "null"}'.");

        string capturedToast = string.Empty;
        void OnToastCaptured(string msg) => capturedToast = msg;
        session.ToastMessage += OnToastCaptured;
        try
        {
            InteractableNode3D? lockedCache = valley.FindInteractable("obs_valley_locked_cache");
            Check(report.Errors, lockedCache is not null, "Missing obs_valley_locked_cache interactable.");
            capturedToast = string.Empty;
            lockedCache?.TriggerInteract();
            Check(report.Errors,
                !string.IsNullOrWhiteSpace(capturedToast) &&
                capturedToast.Contains("Torin", StringComparison.OrdinalIgnoreCase) &&
                !capturedToast.Contains("Party does not have a hero", StringComparison.OrdinalIgnoreCase),
                $"Expected warm Torin obstacle hint at Stage 0, got: '{capturedToast}'.");

            (string ForageId, string ExpectedCompanion, string ExpectedVerb)[] forageChecks =
            [
                ("forage_sun_hare", "Juno", "Trick Shot"),
                ("forage_truffle_patch", "Torin", "Track Scent"),
                ("forage_orchard_tree", "Brenna", "Heavy Push"),
                ("forage_dew_spring", "Nyssa", "Aquatic Dive")
            ];
            foreach ((string forageId, string expectedComp, string expectedVerb) in forageChecks)
            {
                InteractableNode3D? forageNode = valley.FindInteractable(forageId);
                Check(report.Errors, forageNode is not null, $"Missing forage interactable '{forageId}'.");
                capturedToast = string.Empty;
                forageNode?.TriggerInteract();
                Check(report.Errors,
                    capturedToast.Contains(expectedComp, StringComparison.OrdinalIgnoreCase) &&
                    capturedToast.Contains(expectedVerb, StringComparison.OrdinalIgnoreCase) &&
                    !capturedToast.Contains("future companions will have the right", StringComparison.OrdinalIgnoreCase),
                    $"Forage '{forageId}' expected warm hint naming '{expectedComp}' & '{expectedVerb}', got: '{capturedToast}'.");
            }

            // Stage 0 Mentor NPC gating check (must emit warm greeting, NOT unlock mentor or open Codex)
            InteractableNode3D? osricNode = valley.FindInteractable("mentor_osric");
            Check(report.Errors, osricNode is not null && osricNode.ActionLabel == "Greet",
                $"Stage 0 mentor_osric expected ActionLabel 'Greet', got '{osricNode?.ActionLabel ?? "null"}'.");
            capturedToast = string.Empty;
            osricNode?.TriggerInteract();
            Check(report.Errors, session.State.Mentors.UnlockedMentorIds.Count == 0,
                $"Stage 0 mentor_osric prematurely unlocked mentor(s): {session.State.Mentors.UnlockedMentorIds.Count}.");
            Check(report.Errors, _main.ActiveOverlay is null,
                $"Stage 0 mentor_osric unexpectedly opened overlay '{_main.ActiveOverlay?.OverlayId ?? "null"}'.");
            Check(report.Errors, capturedToast.Contains("Osric", StringComparison.OrdinalIgnoreCase),
                $"Stage 0 mentor_osric expected warm Osric greeting toast, got: '{capturedToast}'.");
        }
        finally
        {
            session.ToastMessage -= OnToastCaptured;
        }

        var partyProgression = new List<int> { session.State.Party.Heroes.Count };
        var campfireBillboardProgression = new List<int> { valley.VisibleCampfireCompanionCount };
        var vignetteProgression = new List<int> { BondEngine.GetAvailableVignettes(session.State, session.Db, "camp_alder_hearth", true).Count };

        // 3. Beat 1: Real post-battle OnPackDefeated("pack_valley_scout") -> beat_01_recruit_torin!
        _main.StartBattleEncounter("pack_valley_scout", isAmbushEx: false);
        await WaitFramesAsync(3);
        IsometricCombatArenaController scoutArena = RequireActiveArena();
        CombatState scoutCombat = session.ActiveCombat ?? throw new InvalidOperationException("Scout combat missing.");
        int scoutRounds = 0;
        while (scoutCombat.Outcome == CombatOutcome.Ongoing && scoutRounds < 10)
        {
            await WaitFramesAsync(2);
            if (scoutArena.Hud.CurrentUiState != CombatUiState.CommandRoot)
            {
                break;
            }

            await ActivateNamedButtonAsync(scoutArena.Hud, "BtnCmdSkills", report.Errors);
            Button? emberBtn = FindVisibleSubDrawerButton(scoutArena.Hud, "Ember Cut");
            if (emberBtn is not null && !emberBtn.Disabled)
            {
                await ActivateButtonControlAsync(emberBtn);
            }
            else
            {
                await SendActionAsync(GameSession.InputActions.Cancel);
                await ActivateNamedButtonAsync(scoutArena.Hud, "BtnCmdAttack", report.Errors);
            }

            if (scoutArena.Hud.CurrentUiState == CombatUiState.TargetSelect)
            {
                await AwaitRoundCompletionFastAsync(scoutArena, () => SendActionAsync(GameSession.InputActions.Interact));
            }

            scoutRounds++;
        }

        await WaitFramesAsync(3);
        bool scoutVictory = scoutCombat.Outcome == CombatOutcome.Victory;
        bool scoutSummaryVisible = scoutArena.Hud.CurrentUiState == CombatUiState.BattleSummary && scoutArena.Hud.IsSummaryVisible;
        Check(report.Errors, scoutVictory, $"Scout battle expected Victory, got {scoutCombat.Outcome}.");
        Check(report.Errors, scoutSummaryVisible, $"Scout battle expected BattleSummary visible, got {scoutArena.Hud.CurrentUiState} (IsSummaryVisible={scoutArena.Hud.IsSummaryVisible}).");

        await ActivateNamedButtonAsync(scoutArena.Hud, "BtnBattleSummaryContinue", report.Errors);
        await WaitFramesAsync(4);

        bool beat1OpenedAtLine0 = _main.ActiveOverlay is DialogueBondOverlayController dlg1 &&
                                 string.Equals(dlg1.ActiveStoryBeatId, "beat_01_recruit_torin", StringComparison.Ordinal) &&
                                 dlg1.CurrentLineIndex == 0;
        Check(report.Errors, beat1OpenedAtLine0, "Post-battle BtnBattleSummaryContinue did not trigger beat_01_recruit_torin at line 0!");
        bool battleSummaryUiConfirmVerified = scoutVictory && scoutSummaryVisible && beat1OpenedAtLine0;

        FoldStoryDialogueMetrics(await CompleteActiveStoryDialogueViaInputAsync(report.Errors, "beat_01_recruit_torin"));

        valley = RequirePastoralValley();
        Check(report.Errors, session.State.Party.Heroes.Count == 2, $"Stage 1 expected Party == 2, got {session.State.Party.Heroes.Count}.");
        Check(report.Errors, valley.VisibleCampfireCompanionCount == 2, $"Stage 1 expected 2 campfire billboards, got {valley.VisibleCampfireCompanionCount}.");
        Check(report.Errors, BondEngine.GetAvailableVignettes(session.State, session.Db, "camp_alder_hearth", true).Count == 1, "Stage 1 expected 1 vignette (Torin).");
        partyProgression.Add(session.State.Party.Heroes.Count);
        campfireBillboardProgression.Add(valley.VisibleCampfireCompanionCount);
        vignetteProgression.Add(BondEngine.GetAvailableVignettes(session.State, session.Db, "camp_alder_hearth", true).Count);

        // 4. Beat 2: Recruit Lyra via real valley interactable ("npc_recruit_lyra")
        FoldStoryDialogueMetrics(await TriggerNpcRecruitBeatAsync(valley, "npc_recruit_lyra", "beat_02_recruit_lyra_loom", report.Errors));
        Check(report.Errors, session.State.Party.Heroes.Count == 3, $"Stage 2 expected Party == 3, got {session.State.Party.Heroes.Count}.");
        Check(report.Errors, valley.VisibleCampfireCompanionCount == 3, $"Stage 2 expected 3 campfire billboards, got {valley.VisibleCampfireCompanionCount}.");
        Check(report.Errors, valley.Hud.IsStrainVisible, "Stage 2 ExplorationHud should reveal Delve Strain after Lyra joins.");
        partyProgression.Add(session.State.Party.Heroes.Count);
        campfireBillboardProgression.Add(valley.VisibleCampfireCompanionCount);
        vignetteProgression.Add(BondEngine.GetAvailableVignettes(session.State, session.Db, "camp_alder_hearth", true).Count);

        // Open real Campfire overlay via HUD button at Stage 2 (3 heroes, 2 vignettes, Back Row hidden & backend rejects locked Back Row swap)
        await ActivateNamedButtonAsync(valley.Hud, "BtnHudCampOrMap", report.Errors);
        await WaitFramesAsync(2);
        CampfireOverlayController? camp2 = _main.ActiveOverlay as CampfireOverlayController;
        bool stage2HearthOk = camp2 is not null && camp2.RenderedHearthHeroCount == 3;
        bool stage2VigOk = camp2 is not null && camp2.RenderedVignetteCount == 2;
        bool stage2BackHidden = camp2 is not null && !camp2.FormationEditor.IsBackRowSectionVisible;
        Button? stage2Slot3 = camp2?.FormationEditor.FindChild("BtnFormationSlot3", recursive: true, owned: false) as Button;
        bool stage2Slot3Hidden = stage2Slot3 is null || !stage2Slot3.IsVisibleInTree();
        bool stage2BackendRejectsBack = !session.TrySwapOutOfCombatPartySlots(0, 3, out _);
        Check(report.Errors, stage2HearthOk, $"Stage 2 Campfire expected 3 hearth heroes, got {camp2?.RenderedHearthHeroCount}.");
        Check(report.Errors, stage2VigOk, $"Stage 2 Campfire expected 2 vignettes, got {camp2?.RenderedVignetteCount}.");
        Check(report.Errors, stage2BackHidden, "Stage 2 Campfire Formation Editor must hide Back Row.");
        Check(report.Errors, stage2Slot3Hidden, "Stage 2 BtnFormationSlot3 must be hidden.");
        Check(report.Errors, stage2BackendRejectsBack, "Stage 2 backend guard must reject swapping into locked Back Row.");
        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(2);
        bool stage2CampClosed = _main.ActiveOverlay is null;
        Check(report.Errors, stage2CampClosed, "Cancel did not close Stage 2 Campfire overlay.");
        bool stage2FormationChecksOk = stage2HearthOk && stage2VigOk && stage2BackHidden && stage2Slot3Hidden && stage2BackendRejectsBack && stage2CampClosed;

        // 5. Beat 3: Recruit Brenna via real valley interactable ("npc_recruit_brenna") -> 3+1 Back Row & Haven unlock!
        FoldStoryDialogueMetrics(await TriggerNpcRecruitBeatAsync(valley, "npc_recruit_brenna", "beat_03_recruit_brenna_reserve", report.Errors));
        await WaitFramesAsync(2);
        bool valleyStage3NoOverlap = VerifyExplorationHudNoTopOverlap(valley, report.Errors);

        Check(report.Errors, session.State.Party.Heroes.Count == 4, $"Stage 3 expected Party == 4, got {session.State.Party.Heroes.Count}.");
        Check(report.Errors, valley.VisibleCampfireCompanionCount == 4, $"Stage 3 expected 4 campfire billboards, got {valley.VisibleCampfireCompanionCount}.");
        Check(report.Errors, session.IsZoneAccessible(MicroContinentEngine.HavenZoneId), "Stage 3 Haven should be unlocked.");
        Check(report.Errors, !session.IsZoneAccessible(MicroContinentEngine.RuinsZoneId), "Stage 3 Ruins should still be locked.");
        partyProgression.Add(session.State.Party.Heroes.Count);
        campfireBillboardProgression.Add(valley.VisibleCampfireCompanionCount);
        vignetteProgression.Add(BondEngine.GetAvailableVignettes(session.State, session.Db, "camp_alder_hearth", true).Count);

        // Out-of-Combat Party Formation Editor driven 100% via REAL UI buttons (Empty<->Empty, Front<->Back, Hero<->Empty, Empty Living Front-Row Guard, Formations, Cancel close)
        _main.OpenOverlayById("campfire", "formation");
        await WaitFramesAsync(2);
        CampfireOverlayController? camp3 = _main.ActiveOverlay as CampfireOverlayController;
        bool stage3BackVisible = camp3 is not null && camp3.FormationEditor.IsBackRowSectionVisible;
        Check(report.Errors, stage3BackVisible, "Stage 3 Formation Editor must show Back Row.");
        bool stage3FormationUiOk = false;
        if (camp3 is not null)
        {
            PartyFormationEditorWidget editor = camp3.FormationEditor;

            // (a) Empty <-> Empty rejection via real UI buttons (BtnFormationSlot4 -> BtnFormationSlot5)
            string emptyToast = string.Empty;
            void OnEmptyToast(string msg) => emptyToast = msg;
            session.ToastMessage += OnEmptyToast;
            try
            {
                await ActivateNamedButtonAsync(editor, "BtnFormationSlot4", report.Errors);
                await ActivateNamedButtonAsync(editor, "BtnFormationSlot5", report.Errors);
            }
            finally
            {
                session.ToastMessage -= OnEmptyToast;
            }

            bool emptyEmptyRejected = session.State.Party.BackIndices[1] == PartyState.EmptySlot &&
                                      session.State.Party.BackIndices[2] == PartyState.EmptySlot &&
                                      editor.SelectedSlot == -1 &&
                                      emptyToast.Contains("empty", StringComparison.OrdinalIgnoreCase);
            Check(report.Errors, emptyEmptyRejected, $"Empty<->Empty slot UI rejection failed (toast='{emptyToast}', sel={editor.SelectedSlot}).");

            // (b) Valid Front 1 <-> Back 3 swap via real UI buttons
            int front1Before = session.State.Party.FrontIndices[1];
            int back0Before = session.State.Party.BackIndices[0];
            await ActivateNamedButtonAsync(editor, "BtnFormationSlot1", report.Errors);
            bool slot1Selected = editor.SelectedSlot == 1;
            Check(report.Errors, slot1Selected, $"Expected SelectedSlot == 1 after clicking BtnFormationSlot1, got {editor.SelectedSlot}.");
            await ActivateNamedButtonAsync(editor, "BtnFormationSlot3", report.Errors);
            bool frontBackSwapped = editor.SelectedSlot == -1 &&
                                    session.State.Party.FrontIndices[1] == back0Before &&
                                    session.State.Party.BackIndices[0] == front1Before;
            Check(report.Errors, frontBackSwapped, "Stage 3 real-UI Front 1 <-> Back 3 swap failed.");

            // (c) Hero <-> Empty swaps + Empty Living Front-Row Guard via real UI buttons
            await ActivateNamedButtonAsync(editor, "BtnFormationSlot1", report.Errors);
            await ActivateNamedButtonAsync(editor, "BtnFormationSlot4", report.Errors);
            await ActivateNamedButtonAsync(editor, "BtnFormationSlot2", report.Errors);
            await ActivateNamedButtonAsync(editor, "BtnFormationSlot5", report.Errors);
            bool heroToEmptyMoved = session.State.Party.FrontIndices[0] == 0 &&
                                    session.State.Party.FrontIndices[1] == PartyState.EmptySlot &&
                                    session.State.Party.FrontIndices[2] == PartyState.EmptySlot &&
                                    session.State.Party.BackIndices[0] == 1 &&
                                    session.State.Party.BackIndices[1] == 3 &&
                                    session.State.Party.BackIndices[2] == 2;
            Check(report.Errors, heroToEmptyMoved, "Stage 3 real-UI Hero<->Empty swaps did not produce expected [0,-1,-1] / [1,3,2] lineup.");

            bool emptyLivingFrontGuardOk = false;
            HeroRuntimeState backHero0 = session.State.Party.Heroes[session.State.Party.BackIndices[0]];
            int savedBackHeroHp = backHero0.CurrentHp;
            string koGuardToast = string.Empty;
            void OnKoGuardToast(string msg) => koGuardToast = msg;
            session.ToastMessage += OnKoGuardToast;
            try
            {
                backHero0.CurrentHp = 0;
                editor.Refresh(session);
                await WaitFramesAsync(1);

                Button? slot3BtnKo = editor.FindChild("BtnFormationSlot3", recursive: true, owned: false) as Button;
                bool koTagRendered = slot3BtnKo is not null && slot3BtnKo.Text.Contains("[KO]", StringComparison.Ordinal);
                Check(report.Errors, koTagRendered, "Expected [KO] tag on KO'd hero slot button in PartyFormationEditorWidget.");

                await ActivateNamedButtonAsync(editor, "BtnFormationSlot0", report.Errors);
                await ActivateNamedButtonAsync(editor, "BtnFormationSlot3", report.Errors);

                emptyLivingFrontGuardOk = koTagRendered &&
                                          session.State.Party.FrontIndices[0] == 0 &&
                                          session.State.Party.BackIndices[0] == 1 &&
                                          editor.SelectedSlot == -1 &&
                                          koGuardToast.Contains("conscious hero", StringComparison.OrdinalIgnoreCase);
                Check(report.Errors, emptyLivingFrontGuardOk, $"Empty Living Front-Row Guard UI test failed (toast='{koGuardToast}', front0={session.State.Party.FrontIndices[0]}).");
            }
            finally
            {
                session.ToastMessage -= OnKoGuardToast;
                backHero0.CurrentHp = savedBackHeroHp;
                editor.Refresh(session);
            }

            // Restore slots back to [0, 1, 2] / [3, -1, -1] via real UI clicks
            await ActivateNamedButtonAsync(editor, "BtnFormationSlot5", report.Errors);
            await ActivateNamedButtonAsync(editor, "BtnFormationSlot2", report.Errors);
            await ActivateNamedButtonAsync(editor, "BtnFormationSlot4", report.Errors);
            await ActivateNamedButtonAsync(editor, "BtnFormationSlot1", report.Errors);
            await ActivateNamedButtonAsync(editor, "BtnFormationSlot3", report.Errors);
            await ActivateNamedButtonAsync(editor, "BtnFormationSlot1", report.Errors);
            bool slotsRestored = session.State.Party.FrontIndices[0] == 0 &&
                                 session.State.Party.FrontIndices[1] == 1 &&
                                 session.State.Party.FrontIndices[2] == 2 &&
                                 session.State.Party.BackIndices[0] == 3 &&
                                 session.State.Party.BackIndices[1] == PartyState.EmptySlot &&
                                 session.State.Party.BackIndices[2] == PartyState.EmptySlot;
            Check(report.Errors, slotsRestored, "Real-UI slot restoration did not return [0,1,2] / [3,-1,-1].");

            // (d) Tactical Formation switch via real UI buttons (Vanguard -> verify accurate copy -> Standard)
            await ActivateNamedButtonAsync(editor, "BtnFormationVanguard", report.Errors);
            bool switchedVanguard = session.State.Party.ActiveFormation == FormationType.Vanguard;
            Label? summaryLbl = editor.FindChild("FormationSummaryLabel", recursive: true, owned: false) as Label;
            bool vanguardCopyAccurate = summaryLbl is not null &&
                                        summaryLbl.Text.Contains("+40% PWR", StringComparison.Ordinal) &&
                                        summaryLbl.Text.Contains("2x Counter", StringComparison.Ordinal) &&
                                        summaryLbl.Text.Contains("-15% DEF", StringComparison.Ordinal);
            Check(report.Errors, switchedVanguard, "Real-UI Formation switch to Vanguard failed.");
            Check(report.Errors, vanguardCopyAccurate, $"FormationSummaryLabel Vanguard copy mismatch: '{summaryLbl?.Text ?? "null"}'.");

            await ActivateNamedButtonAsync(editor, "BtnFormationStandard", report.Errors);
            bool restoredStandardForm = session.State.Party.ActiveFormation == FormationType.Standard;
            Check(report.Errors, restoredStandardForm, "Real-UI Formation restore to Standard failed.");

            stage3FormationUiOk = stage3BackVisible &&
                                  emptyEmptyRejected &&
                                  slot1Selected &&
                                  frontBackSwapped &&
                                  heroToEmptyMoved &&
                                  emptyLivingFrontGuardOk &&
                                  slotsRestored &&
                                  switchedVanguard &&
                                  vanguardCopyAccurate &&
                                  restoredStandardForm;
        }

        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(2);
        bool stage3CampClosed = _main.ActiveOverlay is null;
        Check(report.Errors, stage3CampClosed, "Cancel did not close Stage 3 Campfire overlay.");
        bool outOfCombatFormationVerified = stage2FormationChecksOk && stage3FormationUiOk && stage3CampClosed;

        // Open real World Map at Stage 3 via BtnHudMap -> verify Ruins locked disabled check -> fast-travel to Haven -> verify Haven HUD -> fast-travel back to Valley!
        bool travelToHavenUiOk = await FastTravelViaWorldMapUiAsync(
            MicroContinentEngine.HavenZoneId,
            report.Errors,
            verifyLockedZoneId: MicroContinentEngine.RuinsZoneId,
            expectedStoryPinZoneId: MicroContinentEngine.ValleyZoneId);
        bool havenHudNoOverlap = _main.ActiveZone is not null && VerifyExplorationHudNoTopOverlap(_main.ActiveZone, report.Errors);

        bool returnToValleyUiOk = await FastTravelViaWorldMapUiAsync(
            MicroContinentEngine.ValleyZoneId,
            report.Errors);
        valley = RequirePastoralValley();

        // 6. Beat 4: Recruit Juno via real valley interactable ("npc_recruit_juno")
        FoldStoryDialogueMetrics(await TriggerNpcRecruitBeatAsync(valley, "npc_recruit_juno", "beat_04_recruit_juno", report.Errors));
        Check(report.Errors, session.State.Party.Heroes.Count == 5, $"Stage 4 expected Party == 5, got {session.State.Party.Heroes.Count}.");
        Check(report.Errors, valley.VisibleCampfireCompanionCount == 5, $"Stage 4 expected 5 campfire billboards, got {valley.VisibleCampfireCompanionCount}.");
        Check(report.Errors, valley.Hud.IsMealBadgeVisible, "Stage 4 ExplorationHud should reveal Meal badge after Juno joins.");
        partyProgression.Add(session.State.Party.Heroes.Count);
        campfireBillboardProgression.Add(valley.VisibleCampfireCompanionCount);
        vignetteProgression.Add(BondEngine.GetAvailableVignettes(session.State, session.Db, "camp_alder_hearth", true).Count);

        // 7. Beat 5: Recruit Nyssa via real valley interactable ("npc_recruit_nyssa") -> Full 3+3 & Ruins unlock!
        FoldStoryDialogueMetrics(await TriggerNpcRecruitBeatAsync(valley, "npc_recruit_nyssa", "beat_05_recruit_nyssa_bond", report.Errors));
        Check(report.Errors, session.State.Party.Heroes.Count == 6, $"Stage 5 expected Party == 6, got {session.State.Party.Heroes.Count}.");
        Check(report.Errors, valley.VisibleCampfireCompanionCount == 6, $"Stage 5 expected 6 campfire billboards, got {valley.VisibleCampfireCompanionCount}.");
        Check(report.Errors, session.IsZoneAccessible(MicroContinentEngine.RuinsZoneId), "Stage 5 Ruins should be unlocked.");
        partyProgression.Add(session.State.Party.Heroes.Count);
        campfireBillboardProgression.Add(valley.VisibleCampfireCompanionCount);
        vignetteProgression.Add(BondEngine.GetAvailableVignettes(session.State, session.Db, "camp_alder_hearth", true).Count);

        // Travel to Ruins via real World Map UI to prove full 3-zone progression & cleared ! story pin
        bool travelToRuinsUiOk = await FastTravelViaWorldMapUiAsync(
            MicroContinentEngine.RuinsZoneId,
            report.Errors,
            assertStoryPinCleared: true);
        bool ruinsHudNoOverlap = _main.ActiveZone is not null && VerifyExplorationHudNoTopOverlap(_main.ActiveZone, report.Errors);
        bool worldMapUiTravelVerified = stage0WorldMapLockOk && travelToHavenUiOk && returnToValleyUiOk && travelToRuinsUiOk;
        bool explorationHudZeroOverlap = valleyStage0NoOverlap && valleyStage3NoOverlap && havenHudNoOverlap && ruinsHudNoOverlap;

        // 8. Save / Reset / Reload Round-Trip Verification
        (bool saveOk, string saveMsg) = session.SaveSnapshotToDisk(CampaignSnapshotSlot);
        Check(report.Errors, saveOk, $"Campaign save snapshot failed: {saveMsg}");

        session.StartNewGame(DifficultyPreset.Normal, ngPlus: false, startMode: GameStartMode.StoryCampaign);
        bool resetToSoloBeforeReload = session.State.Party.Heroes.Count == 1;
        Check(report.Errors, resetToSoloBeforeReload, "Reset before reload did not return to 1 hero.");

        (bool loadOk, string loadMsg) = session.LoadSnapshotFromDisk(CampaignSnapshotSlot);
        await WaitFramesAsync(3);
        bool reloadStartModeOk = session.State.Progression.StartMode == GameStartMode.StoryCampaign;
        bool reloadStageOk = session.State.Progression.CurrentStoryStage == 5;
        bool reloadPartyOk = session.State.Party.Heroes.Count == 6;
        bool reloadBeatsOk = session.State.Progression.CompletedStoryBeatIds.Count == 6;
        Check(report.Errors, loadOk, $"Campaign load snapshot failed: {loadMsg}");
        Check(report.Errors, reloadStartModeOk, "Reloaded StartMode mismatch.");
        Check(report.Errors, reloadStageOk, $"Reloaded Stage expected 5, got {session.State.Progression.CurrentStoryStage}.");
        Check(report.Errors, reloadPartyOk, $"Reloaded Party expected 6, got {session.State.Party.Heroes.Count}.");
        Check(report.Errors, reloadBeatsOk, $"Reloaded beats expected 6, got {session.State.Progression.CompletedStoryBeatIds.Count}.");
        bool saveReloadRoundtripVerified = saveOk && resetToSoloBeforeReload && loadOk &&
                                           reloadStartModeOk && reloadStageOk && reloadPartyOk && reloadBeatsOk;

        session.DeleteSnapshotOnDisk(CampaignSnapshotSlot);

        PopulateProgressionFields(session.State, session.Db, report);
        PopulateOutOfCombatHudVisibilityFlags((Node?)GetTree()?.Root ?? _main, report);
        report.Details["title_split_verified"] = titleSplitVerified;
        report.Details["live_world_story_dialogue_verified"] = beat0LiveWorld && beat0HasNonNeutralExpression && allStoryDialoguesFitViewport;
        report.Details["party_progression"] = partyProgression;
        report.Details["campfire_billboard_progression"] = campfireBillboardProgression;
        report.Details["vignette_progression"] = vignetteProgression;
        report.Details["out_of_combat_formation_verified"] = outOfCombatFormationVerified;
        report.Details["world_map_ui_travel_verified"] = worldMapUiTravelVerified;
        report.Details["battle_summary_ui_confirm_verified"] = battleSummaryUiConfirmVerified;
        report.Details["story_dialogue_max_height_px"] = Math.Round(maxStoryFrameHeightPx, 2);
        report.Details["story_dialogue_fits_viewport"] = allStoryDialoguesFitViewport;
        report.Details["exploration_hud_zero_overlap"] = explorationHudZeroOverlap;
        report.Details["save_reload_roundtrip_verified"] = saveReloadRoundtripVerified;
    }

    // =========================================================================
    // Scenario 7: sandbox_and_f1_jump
    // =========================================================================

    private async Task RunSandboxAndF1JumpAsync(HeadlessE2eProbeReport report)
    {
        GameSession session = RequireInitializedSession();
        _main.ClearPendingStoryBeats();

        // 1. Verify Title Screen "Full-Roster Sandbox (Lv 10)" CTA starts directly in 6-hero Sandbox with zero intro dialogue
        _main.ReturnToTitleScreen();
        await WaitFramesAsync(2);
        await ActivateNamedButtonAsync(_main.TitleScreen, "BtnStartFullRosterSandbox", report.Errors);
        await WaitFramesAsync(3);
        bool sandboxModeOk = session.State.Progression.StartMode == GameStartMode.VerticalSliceSandbox;
        bool sandboxPartyOk = session.State.Party.Heroes.Count == 6;
        bool sandboxNoOverlayOk = _main.ActiveOverlay is null;
        bool sandboxBillboardsOk = RequirePastoralValley().VisibleCampfireCompanionCount == 6;
        Check(report.Errors, sandboxModeOk, "Title Sandbox CTA did not set StartMode=VerticalSliceSandbox.");
        Check(report.Errors, sandboxPartyOk, $"Title Sandbox CTA expected 6 heroes, got {session.State.Party.Heroes.Count}.");
        Check(report.Errors, sandboxNoOverlayOk, "Title Sandbox CTA should not open Stage 0 intro story dialogue.");
        Check(report.Errors, sandboxBillboardsOk, "Title Sandbox CTA expected 6 campfire billboards immediately.");
        bool titleSandboxCtaVerified = sandboxModeOk && sandboxPartyOk && sandboxNoOverlayOk && sandboxBillboardsOk;

        // 2. Open F1 via REAL InputEventAction("toggle_playtest_debug") and Reset to Stage 0 Campaign
        await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
        await WaitFramesAsync(2);
        bool f1OpenedFirst = _main.DebugOverlay.IsOpen;
        Check(report.Errors, f1OpenedFirst, "Real InputEventAction(toggle_playtest_debug) did not open F1 Debug Overlay.");

        await ActivateNamedButtonAsync(_main.DebugOverlay, "BtnDebugResetCampaignStage0", report.Errors);
        await WaitFramesAsync(4);
        session.DebugSetNeutralRng(true);

        // Regression test (DEF-P4 / M4-GL-R2-01):
        // Save a fresh pre-beat_00 Stage 0 snapshot via F1, finish & verify initial Stage 0 reset, advance
        // out of Stage 0, reload the pre-beat_00 snapshot while F1 remains OPEN across deferred frames,
        // then close F1 via real TogglePlaytestDebug input and verify beat_00_valley_arrival opens,
        // completes via real Interact input, and arms StoryTrigger_beat_01_recruit_torin.
        bool f1ResetStage0Verified = false;
        bool storyTriggerRearmedAfterReset = false;
        bool f1PreBeat00SnapshotLoadVerified = false;
        bool f1ModalInputAndShortcutIsolationVerified = false;
        bool staleBeat00OpenBehindF1 = false;
        bool staleBeat00DismissedByStageJump = false;
        bool worldInputRestoredAfterStaleBeatClose = false;
        string preBeat00SnapshotPath = System.IO.Path.Combine(
            ProjectSettings.GlobalizePath(GameSession.SnapshotDirectoryResPath),
            $"{PreBeat00SnapshotSlot}.json");
        try
        {
            bool preBeat00FreshStage0 = !session.State.Progression.IsBeatCompleted("beat_00_valley_arrival") &&
                                        session.State.Progression.StartMode == GameStartMode.StoryCampaign &&
                                        session.State.Progression.CurrentStoryStage == 0 &&
                                        session.State.Party.Heroes.Count == 1;
            Check(report.Errors, preBeat00FreshStage0,
                $"Expected fresh pre-beat_00 Stage 0 campaign state before saving F1 snapshot (mode={session.State.Progression.StartMode}, stage={session.State.Progression.CurrentStoryStage}, party={session.State.Party.Heroes.Count}, beat00Done={session.State.Progression.IsBeatCompleted("beat_00_valley_arrival")}).");

            if (!_main.DebugOverlay.IsOpen)
            {
                await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
                await WaitFramesAsync(2);
            }

            bool f1OpenForPreBeat00Save = _main.DebugOverlay.IsOpen;
            Check(report.Errors, f1OpenForPreBeat00Save,
                "Real InputEventAction(toggle_playtest_debug) did not open F1 before saving pre-beat_00 snapshot.");

            // Regression check (M4-GL-R3-02): While F1 is open over active beat_00_valley_arrival,
            // real InputEventAction("interact") must be isolated by F1 and must NOT advance or close dialogue.
            DialogueBondOverlayController? beat00BehindF1 = _main.ActiveOverlay as DialogueBondOverlayController;
            bool beat00OpenBehindF1 = beat00BehindF1 is not null &&
                                      beat00BehindF1.IsOverlayOpen &&
                                      string.Equals(beat00BehindF1.ActiveStoryBeatId, "beat_00_valley_arrival", StringComparison.Ordinal);
            int lineIndexBeforeModalInteract = beat00BehindF1?.CurrentLineIndex ?? -1;
            await SendActionAsync(GameSession.InputActions.Interact);
            await WaitFramesAsync(2);
            bool f1StillOpenAfterModalInteract = _main.DebugOverlay.IsOpen;
            bool beat00IsolatedBehindF1 = beat00OpenBehindF1 &&
                                          f1StillOpenAfterModalInteract &&
                                          _main.ActiveOverlay is DialogueBondOverlayController beat00AfterModalInteract &&
                                          beat00AfterModalInteract.IsOverlayOpen &&
                                          string.Equals(beat00AfterModalInteract.ActiveStoryBeatId, "beat_00_valley_arrival", StringComparison.Ordinal) &&
                                          beat00AfterModalInteract.CurrentLineIndex == lineIndexBeforeModalInteract &&
                                          !beat00AfterModalInteract.IsSpotlightBannerVisible;
            Check(report.Errors, beat00IsolatedBehindF1,
                $"Modal F1 leaked Interact input into underlying beat_00_valley_arrival (f1Open={f1StillOpenAfterModalInteract}, overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}', beat='{(_main.ActiveOverlay as DialogueBondOverlayController)?.ActiveStoryBeatId ?? "null"}', lineBefore={lineIndexBeforeModalInteract}, lineAfter={(_main.ActiveOverlay as DialogueBondOverlayController)?.CurrentLineIndex ?? -1}).");

            (bool preSaveOk, string preSaveMsg) = _main.DebugOverlay.TriggerSaveSnapshot(PreBeat00SnapshotSlot);
            if (preSaveOk && !string.IsNullOrWhiteSpace(preSaveMsg))
            {
                preBeat00SnapshotPath = preSaveMsg;
            }

            bool preSnapshotFileNonEmpty = preSaveOk &&
                                           System.IO.File.Exists(preBeat00SnapshotPath) &&
                                           new System.IO.FileInfo(preBeat00SnapshotPath).Length > 0;
            Check(report.Errors, preSnapshotFileNonEmpty,
                $"Pre-beat_00 F1 snapshot save failed or produced empty file (ok={preSaveOk}, msg='{preSaveMsg}').");

            await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
            await WaitFramesAsync(2);
            bool f1ClosedAfterPreBeat00Save = !_main.DebugOverlay.IsOpen;
            Check(report.Errors, f1ClosedAfterPreBeat00Save,
                "Real InputEventAction(toggle_playtest_debug) did not close F1 after saving pre-beat_00 snapshot.");

            await CompleteActiveStoryDialogueViaInputAsync(report.Errors, "beat_00_valley_arrival");

            f1ResetStage0Verified = session.State.Party.Heroes.Count == 1 &&
                                    session.State.Progression.CurrentStoryStage == 0 &&
                                    session.State.Progression.StartMode == GameStartMode.StoryCampaign;
            Check(report.Errors, f1ResetStage0Verified, "Expected Stage 0 Solo Kael after F1 Reset to Stage 0 Campaign.");

            // Regression assertions: StoryTriggerArea3D re-armed on reused PastoralValley + unresolved ActionLabels intact!
            PastoralValleyController valleyAfterReset = RequirePastoralValley();
            StoryTriggerArea3D? torinTrigger = valleyAfterReset.FindStoryTrigger("beat_01_recruit_torin");
            storyTriggerRearmedAfterReset = torinTrigger is not null &&
                                            !torinTrigger.HasFired &&
                                            torinTrigger.Monitoring &&
                                            torinTrigger.Visible;
            Check(report.Errors, storyTriggerRearmedAfterReset,
                $"StoryTrigger_beat_01_recruit_torin failed to re-arm after Sandbox->Stage 0 reset (found={torinTrigger is not null}, hasFired={torinTrigger?.HasFired}, mon={torinTrigger?.Monitoring}, vis={torinTrigger?.Visible}).");
            Check(report.Errors, valleyAfterReset.FindInteractable("obs_valley_bramble_gate")?.ActionLabel == "Clear Obstacle",
                $"After F1 reset, obs_valley_bramble_gate ActionLabel expected 'Clear Obstacle', got '{valleyAfterReset.FindInteractable("obs_valley_bramble_gate")?.ActionLabel ?? "null"}'.");
            Check(report.Errors, valleyAfterReset.FindInteractable("forage_sun_hare")?.ActionLabel == "Gather Reagent",
                $"After F1 reset, forage_sun_hare ActionLabel expected 'Gather Reagent', got '{valleyAfterReset.FindInteractable("forage_sun_hare")?.ActionLabel ?? "null"}'.");

            // Open F1, advance out of Stage 0 (Stage 2, party >= 3, beat_00 completed), then load pre-beat_00 snapshot while F1 stays OPEN
            await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
            await WaitFramesAsync(2);
            bool f1OpenForPreBeat00Load = _main.DebugOverlay.IsOpen;
            Check(report.Errors, f1OpenForPreBeat00Load,
                "Real InputEventAction(toggle_playtest_debug) did not open F1 for pre-beat_00 snapshot load check.");

            await ActivateNamedButtonAsync(_main.DebugOverlay, "BtnDebugStage2", report.Errors);
            await WaitFramesAsync(2);
            bool advancedOutOfStage0 = session.State.Party.Heroes.Count >= 3 &&
                                       session.State.Progression.CurrentStoryStage == 2 &&
                                       session.State.Progression.IsBeatCompleted("beat_00_valley_arrival");
            Check(report.Errors, advancedOutOfStage0,
                $"Failed to advance out of Stage 0 before F1 pre-beat_00 load test (party={session.State.Party.Heroes.Count}, stage={session.State.Progression.CurrentStoryStage}, beat00Done={session.State.Progression.IsBeatCompleted("beat_00_valley_arrival")}).");

            (bool preLoadOk, string preLoadMsg) = _main.DebugOverlay.TriggerLoadSnapshot(PreBeat00SnapshotSlot);
            await WaitFramesAsync(4);
            bool f1RemainedOpenDuringLoad = _main.DebugOverlay.IsOpen;
            bool preBeat00RestoredQueuedState = preLoadOk &&
                                                session.State.Progression.StartMode == GameStartMode.StoryCampaign &&
                                                session.State.Progression.CurrentStoryStage == 0 &&
                                                session.State.Party.Heroes.Count == 1 &&
                                                !session.State.Progression.IsBeatCompleted("beat_00_valley_arrival") &&
                                                _main.ActiveOverlay is null;
            Check(report.Errors, f1RemainedOpenDuringLoad,
                "F1 Debug Overlay closed unexpectedly during TriggerLoadSnapshot; deferred EvaluateZoneEnterStoryBeats must run while F1 is open.");
            Check(report.Errors, preBeat00RestoredQueuedState,
                $"F1 TriggerLoadSnapshot('{PreBeat00SnapshotSlot}') did not restore pre-beat_00 Stage 0 state cleanly (ok={preLoadOk}, msg='{preLoadMsg}', stage={session.State.Progression.CurrentStoryStage}, party={session.State.Party.Heroes.Count}, beat00Done={session.State.Progression.IsBeatCompleted("beat_00_valley_arrival")}, overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}').");

            // Close F1 via real TogglePlaytestDebug and assert beat_00_valley_arrival dequeues & opens cleanly
            await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
            await WaitFramesAsync(3);
            bool f1ClosedAfterPreBeat00Load = !_main.DebugOverlay.IsOpen;
            bool beat00OpenedAfterF1Close = _main.ActiveOverlay is DialogueBondOverlayController preLoadedBeat00Dlg &&
                                            preLoadedBeat00Dlg.IsOverlayOpen &&
                                            string.Equals(preLoadedBeat00Dlg.ActiveStoryBeatId, "beat_00_valley_arrival", StringComparison.Ordinal);
            Check(report.Errors, f1ClosedAfterPreBeat00Load,
                "Real InputEventAction(toggle_playtest_debug) did not close F1 after loading pre-beat_00 snapshot.");
            Check(report.Errors, beat00OpenedAfterF1Close,
                $"Expected beat_00_valley_arrival to open upon closing F1 after pre-beat_00 snapshot load (overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}', beat='{(_main.ActiveOverlay as DialogueBondOverlayController)?.ActiveStoryBeatId ?? "null"}').");

            // Regression check (DEF-P5 / M4-GL-R3-01): Interrupting ACTIVE beat_00 via F1 "Open World Map"
            // must open World Map cleanly (zero collision) and resume beat_00 immediately when World Map closes via Cancel.
            await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
            await WaitFramesAsync(2);
            Button? openWorldMapBtnActive = FindButtonByTextPrefix(_main.DebugOverlay, "Open World Map");
            bool f1OpenForActiveShortcut = _main.DebugOverlay.IsOpen && openWorldMapBtnActive is not null;
            Check(report.Errors, f1OpenForActiveShortcut,
                "F1 'Open World Map' button unavailable while verifying active story-beat interruption.");
            if (openWorldMapBtnActive is not null)
            {
                await ActivateButtonControlAsync(openWorldMapBtnActive);
                await WaitFramesAsync(2);
            }

            bool worldMapOpenedFromActiveBeat = !_main.DebugOverlay.IsOpen &&
                                                _main.ActiveOverlay is WorldMapOverlayController wmFromActive &&
                                                wmFromActive.IsOverlayOpen &&
                                                !session.State.Progression.IsBeatCompleted("beat_00_valley_arrival");
            Check(report.Errors, worldMapOpenedFromActiveBeat,
                $"F1 'Open World Map' over active beat_00 failed (f1Open={_main.DebugOverlay.IsOpen}, overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}', beat00Done={session.State.Progression.IsBeatCompleted("beat_00_valley_arrival")}).");

            await SendActionAsync(GameSession.InputActions.Cancel);
            await WaitFramesAsync(3);
            bool beat00ResumedAfterActiveShortcut = _main.ActiveOverlay is DialogueBondOverlayController resumedActiveBeatDlg &&
                                                    resumedActiveBeatDlg.IsOverlayOpen &&
                                                    string.Equals(resumedActiveBeatDlg.ActiveStoryBeatId, "beat_00_valley_arrival", StringComparison.Ordinal);
            Check(report.Errors, beat00ResumedAfterActiveShortcut,
                $"beat_00_valley_arrival did not resume after closing F1-opened World Map over active beat (overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}', beat='{(_main.ActiveOverlay as DialogueBondOverlayController)?.ActiveStoryBeatId ?? "null"}').");

            // Regression check (DEF-P5 / M4-GL-R3-01): Reloading pre-beat_00 snapshot while F1 is open (queuing beat_00)
            // and immediately invoking F1 "Open World Map" must preserve queued beat_00 until World Map closes via Cancel.
            await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
            await WaitFramesAsync(2);
            (bool queuedReloadOk, string queuedReloadMsg) = _main.DebugOverlay.TriggerLoadSnapshot(PreBeat00SnapshotSlot);
            await WaitFramesAsync(4);
            Button? openWorldMapBtnQueued = FindButtonByTextPrefix(_main.DebugOverlay, "Open World Map");
            bool queuedReadyForShortcut = queuedReloadOk &&
                                          _main.DebugOverlay.IsOpen &&
                                          _main.ActiveOverlay is null &&
                                          !session.State.Progression.IsBeatCompleted("beat_00_valley_arrival") &&
                                          openWorldMapBtnQueued is not null;
            Check(report.Errors, queuedReadyForShortcut,
                $"Failed to stage queued pre-beat_00 state before F1 'Open World Map' shortcut (ok={queuedReloadOk}, msg='{queuedReloadMsg}', f1Open={_main.DebugOverlay.IsOpen}, overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}').");
            if (openWorldMapBtnQueued is not null)
            {
                await ActivateButtonControlAsync(openWorldMapBtnQueued);
                await WaitFramesAsync(2);
            }

            bool worldMapOpenedFromQueuedBeat = !_main.DebugOverlay.IsOpen &&
                                                _main.ActiveOverlay is WorldMapOverlayController wmFromQueued &&
                                                wmFromQueued.IsOverlayOpen &&
                                                !session.State.Progression.IsBeatCompleted("beat_00_valley_arrival");
            Check(report.Errors, worldMapOpenedFromQueuedBeat,
                $"F1 'Open World Map' with queued beat_00 failed (f1Open={_main.DebugOverlay.IsOpen}, overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}', beat00Done={session.State.Progression.IsBeatCompleted("beat_00_valley_arrival")}).");

            await SendActionAsync(GameSession.InputActions.Cancel);
            await WaitFramesAsync(3);
            bool beat00OpenedAfterQueuedShortcut = _main.ActiveOverlay is DialogueBondOverlayController queuedShortcutBeatDlg &&
                                                   queuedShortcutBeatDlg.IsOverlayOpen &&
                                                   string.Equals(queuedShortcutBeatDlg.ActiveStoryBeatId, "beat_00_valley_arrival", StringComparison.Ordinal);
            Check(report.Errors, beat00OpenedAfterQueuedShortcut,
                $"Queued beat_00_valley_arrival did not open after closing F1-opened World Map (overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}', beat='{(_main.ActiveOverlay as DialogueBondOverlayController)?.ActiveStoryBeatId ?? "null"}').");

            // Advance/dismiss beat_00_valley_arrival via real Interact inputs and assert completion + beat_01 trigger armed
            await CompleteActiveStoryDialogueViaInputAsync(report.Errors, "beat_00_valley_arrival");
            await WaitFramesAsync(2);
            bool beat00CompletedAfterPreLoad = session.State.Progression.IsBeatCompleted("beat_00_valley_arrival");
            PastoralValleyController valleyAfterPreLoad = RequirePastoralValley();
            StoryTriggerArea3D? torinTriggerAfterPreLoad = valleyAfterPreLoad.FindStoryTrigger("beat_01_recruit_torin");
            bool torinTriggerArmedAfterPreLoad = torinTriggerAfterPreLoad is not null &&
                                                 !torinTriggerAfterPreLoad.HasFired &&
                                                 torinTriggerAfterPreLoad.Monitoring &&
                                                 torinTriggerAfterPreLoad.Visible;
            Check(report.Errors, beat00CompletedAfterPreLoad,
                "beat_00_valley_arrival was not marked completed after dismissing dialogue from F1 pre-beat_00 snapshot load.");
            Check(report.Errors, torinTriggerArmedAfterPreLoad,
                $"StoryTrigger_beat_01_recruit_torin not armed after F1 pre-beat_00 snapshot load + beat_00 completion (found={torinTriggerAfterPreLoad is not null}, hasFired={torinTriggerAfterPreLoad?.HasFired}, mon={torinTriggerAfterPreLoad?.Monitoring}, vis={torinTriggerAfterPreLoad?.Visible}).");

            // Regression check (M4-GL-R4-02 / DEF-P8): Reload pre-beat_00 snapshot so beat_00_valley_arrival
            // is actively open behind F1, click F1 BtnDebugStage2, and verify stale beat_00 is dismissed and
            // world input restores cleanly when F1 closes.
            await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
            await WaitFramesAsync(2);
            (bool staleReloadOk, string staleReloadMsg) = _main.DebugOverlay.TriggerLoadSnapshot(PreBeat00SnapshotSlot);
            await WaitFramesAsync(4);
            await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
            await WaitFramesAsync(3);
            await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
            await WaitFramesAsync(2);
            staleBeat00OpenBehindF1 = staleReloadOk &&
                                      _main.DebugOverlay.IsOpen &&
                                      _main.ActiveOverlay is DialogueBondOverlayController staleBeatDlg &&
                                      staleBeatDlg.IsOverlayOpen &&
                                      string.Equals(staleBeatDlg.ActiveStoryBeatId, "beat_00_valley_arrival", StringComparison.Ordinal);
            Check(report.Errors, staleBeat00OpenBehindF1,
                $"Failed to stage active beat_00_valley_arrival behind F1 for stale-beat stage-jump check (reloadOk={staleReloadOk}, msg='{staleReloadMsg}', f1Open={_main.DebugOverlay.IsOpen}, overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}', beat='{(_main.ActiveOverlay as DialogueBondOverlayController)?.ActiveStoryBeatId ?? "null"}').");

            await ActivateNamedButtonAsync(_main.DebugOverlay, "BtnDebugStage2", report.Errors);
            await WaitFramesAsync(2);
            staleBeat00DismissedByStageJump = _main.ActiveOverlay is null &&
                                              session.State.Progression.CurrentStoryStage == 2 &&
                                              session.State.Party.Heroes.Count == 3 &&
                                              session.State.Progression.IsBeatCompleted("beat_00_valley_arrival");
            Check(report.Errors, staleBeat00DismissedByStageJump,
                $"F1 BtnDebugStage2 over active beat_00_valley_arrival did not dismiss stale cutscene (overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}', stage={session.State.Progression.CurrentStoryStage}, party={session.State.Party.Heroes.Count}, beat00Done={session.State.Progression.IsBeatCompleted("beat_00_valley_arrival")}).");

            await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
            await WaitFramesAsync(2);
            worldInputRestoredAfterStaleBeatClose = !_main.DebugOverlay.IsOpen &&
                                                    _main.ActiveOverlay is null &&
                                                    _main.ActiveZone?.InputActive == true;
            Check(report.Errors, worldInputRestoredAfterStaleBeatClose,
                $"Closing F1 after stale beat_00 dismissal did not restore world input cleanly (f1Open={_main.DebugOverlay.IsOpen}, overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}', inputActive={_main.ActiveZone?.InputActive}).");

            f1PreBeat00SnapshotLoadVerified = preBeat00FreshStage0 &&
                                              f1OpenForPreBeat00Save &&
                                              preSnapshotFileNonEmpty &&
                                              f1ClosedAfterPreBeat00Save &&
                                              f1OpenForPreBeat00Load &&
                                              advancedOutOfStage0 &&
                                              f1RemainedOpenDuringLoad &&
                                              preBeat00RestoredQueuedState &&
                                              f1ClosedAfterPreBeat00Load &&
                                              beat00OpenedAfterF1Close &&
                                              beat00CompletedAfterPreLoad &&
                                              torinTriggerArmedAfterPreLoad;

            f1ModalInputAndShortcutIsolationVerified = beat00IsolatedBehindF1 &&
                                                       f1OpenForActiveShortcut &&
                                                       worldMapOpenedFromActiveBeat &&
                                                       beat00ResumedAfterActiveShortcut &&
                                                       queuedReadyForShortcut &&
                                                       worldMapOpenedFromQueuedBeat &&
                                                       beat00OpenedAfterQueuedShortcut &&
                                                       beat00CompletedAfterPreLoad &&
                                                       torinTriggerArmedAfterPreLoad;
        }
        finally
        {
            session.DeleteSnapshotOnDisk(PreBeat00SnapshotSlot);
            if (System.IO.File.Exists(preBeat00SnapshotPath))
            {
                System.IO.File.Delete(preBeat00SnapshotPath);
            }
        }

        bool preBeat00SnapshotCleanedUp = !System.IO.File.Exists(preBeat00SnapshotPath) &&
                                          !session.ListSnapshotSlots().Contains(PreBeat00SnapshotSlot, StringComparer.Ordinal);
        Check(report.Errors, preBeat00SnapshotCleanedUp,
            $"Temporary snapshot '{PreBeat00SnapshotSlot}' was not cleanly deleted in finally.");
        f1PreBeat00SnapshotLoadVerified = f1PreBeat00SnapshotLoadVerified && preBeat00SnapshotCleanedUp;
        f1ModalInputAndShortcutIsolationVerified = f1ModalInputAndShortcutIsolationVerified && preBeat00SnapshotCleanedUp;

        // 3. Open F1 again via real InputEventAction & drive Stage Jump buttons (Stage 2 -> repeat Stage 2 idempotency -> Stage 3 -> Stage 5)
        await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
        await WaitFramesAsync(2);
        bool f1Reopened = _main.DebugOverlay.IsOpen;
        Check(report.Errors, f1Reopened, "Real InputEventAction(toggle_playtest_debug) did not re-open F1 Debug Overlay.");

        await ActivateNamedButtonAsync(_main.DebugOverlay, "BtnDebugStage2", report.Errors);
        Check(report.Errors, session.State.Party.Heroes.Count == 3 && session.State.Progression.CurrentStoryStage == 2, $"F1 Stage 2 jump expected 3 heroes/S2, got {session.State.Party.Heroes.Count}/S{session.State.Progression.CurrentStoryStage}.");

        await ActivateNamedButtonAsync(_main.DebugOverlay, "BtnDebugStage2", report.Errors);
        Check(report.Errors, session.State.Party.Heroes.Count == 3 && session.State.Party.Heroes.Select(h => h.HeroId).Distinct().Count() == 3, "Repeated F1 Stage 2 jump created duplicate heroes.");

        await ActivateNamedButtonAsync(_main.DebugOverlay, "BtnDebugStage3", report.Errors);
        Check(report.Errors, session.State.Party.Heroes.Count == 4 && session.IsZoneAccessible(MicroContinentEngine.HavenZoneId), "F1 Stage 3 jump did not recruit 4th hero & unlock Haven.");

        await ActivateNamedButtonAsync(_main.DebugOverlay, "BtnDebugStage5", report.Errors);
        Check(report.Errors, session.State.Party.Heroes.Count == 6 && session.IsZoneAccessible(MicroContinentEngine.RuinsZoneId), "F1 Stage 5 jump did not recruit all 6 heroes & unlock Ruins.");

        // 4. Click "Unlock Full 6-Hero Sandbox" TWICE and assert strict idempotency!
        await ActivateNamedButtonAsync(_main.DebugOverlay, "BtnDebugUnlockFullSandbox", report.Errors);
        int heroesAfter1 = session.State.Party.Heroes.Count;
        int distinctHeroes1 = session.State.Party.Heroes.Select(h => h.HeroId).Distinct(StringComparer.Ordinal).Count();
        var invSnapshot1 = new Dictionary<string, int>(session.State.Party.Inventory, StringComparer.Ordinal);
        int aspects1 = session.State.Party.UnlockedAspectIds.Count;
        int mentors1 = session.State.Mentors.UnlockedMentorIds.Count;
        int zenny1 = session.State.Zenny;
        int ticks1 = session.State.Haven.TotalBattleTicks;

        await ActivateNamedButtonAsync(_main.DebugOverlay, "BtnDebugUnlockFullSandbox", report.Errors);
        bool heroesIdempotent = session.State.Party.Heroes.Count == 6 && session.State.Party.Heroes.Count == heroesAfter1;
        bool distinctHeroesIdempotent = session.State.Party.Heroes.Select(h => h.HeroId).Distinct(StringComparer.Ordinal).Count() == distinctHeroes1;
        bool aspectsIdempotent = session.State.Party.UnlockedAspectIds.Count == aspects1;
        bool mentorsIdempotent = session.State.Mentors.UnlockedMentorIds.Count == mentors1;
        bool zennyIdempotent = session.State.Zenny == zenny1;
        bool ticksIdempotent = session.State.Haven.TotalBattleTicks == ticks1;
        Check(report.Errors, heroesIdempotent, "UnlockFullSandbox duplicated heroes on 2nd press.");
        Check(report.Errors, distinctHeroesIdempotent, "Distinct hero IDs changed on 2nd UnlockFullSandbox.");
        Check(report.Errors, aspectsIdempotent, "Aspect count changed on 2nd UnlockFullSandbox.");
        Check(report.Errors, mentorsIdempotent, "Mentor count changed on 2nd UnlockFullSandbox.");
        Check(report.Errors, zennyIdempotent, "Zenny changed on 2nd UnlockFullSandbox.");
        Check(report.Errors, ticksIdempotent, "Haven ticks changed on 2nd UnlockFullSandbox.");

        bool inventoryIdentical = invSnapshot1.Count == session.State.Party.Inventory.Count &&
                                  invSnapshot1.All(kv => session.State.Party.Inventory.TryGetValue(kv.Key, out int v) && v == kv.Value);
        Check(report.Errors, inventoryIdentical, "Inventory item counts mutated on 2nd UnlockFullSandbox press (not idempotent)!");
        bool unlockFullSandboxIdempotent = heroesIdempotent && distinctHeroesIdempotent && aspectsIdempotent &&
                                           mentorsIdempotent && zennyIdempotent && ticksIdempotent && inventoryIdentical;

        // Close F1 via REAL InputEventAction("toggle_playtest_debug")
        await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
        await WaitFramesAsync(2);
        bool f1Closed = !_main.DebugOverlay.IsOpen;
        Check(report.Errors, f1Closed, "Real InputEventAction(toggle_playtest_debug) did not close F1 Debug Overlay.");
        bool f1RealInputToggleVerified = f1OpenedFirst && f1Reopened && f1Closed;

        // 5. Traverse all 3 zones + verify 6 campfire billboards & 6-hero cycling
        PastoralValleyController valley = RequirePastoralValley();
        valley.RefreshWorldState();
        int campfireBillboardsAfterF1 = valley.VisibleCampfireCompanionCount;
        Check(report.Errors, campfireBillboardsAfterF1 == 6, $"Expected 6 campfire billboards after F1 unlock, got {campfireBillboardsAfterF1}.");

        var seenLeaders = new HashSet<string>(StringComparer.Ordinal) { session.ActiveFieldLeader.HeroId };
        for (int i = 0; i < 6; i++)
        {
            HeroRuntimeState? next = session.CycleFieldLeader(1);
            if (next is not null)
            {
                seenLeaders.Add(next.HeroId);
            }
        }

        Check(report.Errors, seenLeaders.Count == 6, $"Expected 6 cycled field leaders, got {seenLeaders.Count}.");

        _main.TransitionToZone(MicroContinentEngine.HavenZoneId, "default");
        await WaitFramesAsync(2);
        bool reachedHaven = _main.ActiveZone?.ZoneId == MicroContinentEngine.HavenZoneId;
        Check(report.Errors, reachedHaven, "Failed to traverse to StarterHaven.");

        _main.TransitionToZone(MicroContinentEngine.RuinsZoneId, "default");
        await WaitFramesAsync(2);
        bool reachedRuins = _main.ActiveZone?.ZoneId == MicroContinentEngine.RuinsZoneId;
        Check(report.Errors, reachedRuins, "Failed to traverse to AncientMiniRuins.");

        _main.TransitionToZone(MicroContinentEngine.ValleyZoneId, "default");
        await WaitFramesAsync(2);
        bool returnedValley = _main.ActiveZone?.ZoneId == MicroContinentEngine.ValleyZoneId;
        Check(report.Errors, returnedValley, "Failed to return to PastoralValley.");
        bool all3ZonesTraversed = reachedHaven && reachedRuins && returnedValley;

        // 6. Verify F1 mid-combat toggle & Combat HUD focus hygiene
        _main.StartBattleEncounter("pack_haven_golem", isAmbushEx: false, practiceGolemMode: "neutral");
        await WaitFramesAsync(3);
        IsometricCombatArenaController golemArena = RequireActiveArena();
        await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
        await WaitFramesAsync(2);
        bool f1OpenedInCombat = _main.DebugOverlay.IsOpen;
        Check(report.Errors, f1OpenedInCombat, "F1 did not open mid-combat.");
        await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
        await WaitFramesAsync(2);
        bool f1ClosedInCombatCleanly = !_main.DebugOverlay.IsOpen && golemArena.Hud.CurrentUiState == CombatUiState.CommandRoot;
        Control? restoredFocus = GetViewport()?.GuiGetFocusOwner();
        bool focusRestoredToHud = restoredFocus is not null && IsDescendantOfCombatHud(restoredFocus);
        Check(report.Errors, f1ClosedInCombatCleanly, "F1 close mid-combat did not preserve CommandRoot cleanly.");
        Check(report.Errors, focusRestoredToHud, $"F1 close mid-combat did not restore focus to CombatHud (focus={restoredFocus?.Name.ToString() ?? "null"}).");
        bool f1MidCombatFocusHygieneVerified = f1OpenedInCombat && f1ClosedInCombatCleanly && focusRestoredToHud;

        // Regression check (M4-GL-R4-01 / DEF-P6): Mid-combat F1 WarpAndClose must clear GameSession.ActiveCombat
        // so out-of-combat Party Lineup editing works immediately in the overworld.
        await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
        await WaitFramesAsync(2);
        Button? midCombatWarpBtn = FindButtonByTextPrefix(_main.DebugOverlay, "Campfire Hub");
        bool midCombatWarpBtnFound = _main.DebugOverlay.IsOpen && midCombatWarpBtn is not null;
        Check(report.Errors, midCombatWarpBtnFound,
            "F1 'Campfire Hub' warp button unavailable while verifying mid-combat WarpAndClose cleanup.");
        if (midCombatWarpBtn is not null)
        {
            await ActivateButtonControlAsync(midCombatWarpBtn);
            await WaitFramesAsync(3);
        }

        bool f1ClosedAfterMidCombatWarp = !_main.DebugOverlay.IsOpen;
        bool exitedCombatAfterWarp = !_main.IsInCombat &&
                                     session.ActiveCombat is null &&
                                     _main.ActiveZone?.ZoneId == MicroContinentEngine.ValleyZoneId &&
                                     _main.ActiveZone.InputActive;
        Check(report.Errors, f1ClosedAfterMidCombatWarp, "F1 did not close after mid-combat 'Campfire Hub' warp.");
        Check(report.Errors, exitedCombatAfterWarp,
            $"Mid-combat F1 WarpAndClose left stale combat state (inCombat={_main.IsInCombat}, activeCombatNull={session.ActiveCombat is null}, zone='{_main.ActiveZone?.ZoneId ?? "null"}', inputActive={_main.ActiveZone?.InputActive}).");

        int slot0BeforeSwap = session.State.Party.FrontIndices[0];
        int slot3BeforeSwap = session.State.Party.BackIndices[0];
        bool swapAfterWarpOk = session.TrySwapOutOfCombatPartySlots(0, 3, out string? swapAfterWarpErr);
        bool outOfCombatSwapAfterWarpOk = swapAfterWarpOk &&
                                          session.State.Party.FrontIndices[0] == slot3BeforeSwap &&
                                          session.State.Party.BackIndices[0] == slot0BeforeSwap;
        Check(report.Errors, outOfCombatSwapAfterWarpOk,
            $"Out-of-combat Party Lineup swap failed immediately after mid-combat F1 WarpAndClose (ok={swapAfterWarpOk}, err='{swapAfterWarpErr ?? string.Empty}').");

        bool swapBackOk = session.TrySwapOutOfCombatPartySlots(0, 3, out string? swapBackErr);
        bool outOfCombatSwapBackOk = swapBackOk &&
                                     session.State.Party.FrontIndices[0] == slot0BeforeSwap &&
                                     session.State.Party.BackIndices[0] == slot3BeforeSwap;
        Check(report.Errors, outOfCombatSwapBackOk,
            $"Out-of-combat Party Lineup swap-back failed after mid-combat F1 WarpAndClose (ok={swapBackOk}, err='{swapBackErr ?? string.Empty}').");

        if (_main.IsInCombat)
        {
            _main.ExitCombatCleanly();
            await WaitFramesAsync(2);
        }

        bool f1OverlayFocusIsolationAndRecoveryVerified =
            await VerifyF1OverlayFocusIsolationAndRecoveryAsync(session, report.Errors);

        bool f1CombatExitAndStaleBeatCleanupVerified = staleBeat00OpenBehindF1 &&
                                                       staleBeat00DismissedByStageJump &&
                                                       worldInputRestoredAfterStaleBeatClose &&
                                                       preBeat00SnapshotCleanedUp &&
                                                       midCombatWarpBtnFound &&
                                                       f1ClosedAfterMidCombatWarp &&
                                                       exitedCombatAfterWarp &&
                                                       outOfCombatSwapAfterWarpOk &&
                                                       outOfCombatSwapBackOk;

        PopulateProgressionFields(session.State, session.Db, report);
        PopulateOutOfCombatHudVisibilityFlags((Node?)GetTree()?.Root ?? _main, report);
        report.Details["title_sandbox_cta_verified"] = titleSandboxCtaVerified;
        report.Details["f1_reset_stage0_verified"] = f1ResetStage0Verified;
        report.Details["f1_pre_beat00_snapshot_load_verified"] = f1PreBeat00SnapshotLoadVerified;
        report.Details["f1_modal_input_and_shortcut_isolation_verified"] = f1ModalInputAndShortcutIsolationVerified;
        report.Details["f1_combat_exit_and_stale_beat_cleanup_verified"] = f1CombatExitAndStaleBeatCleanupVerified;
        report.Details["f1_overlay_focus_isolation_and_recovery_verified"] = f1OverlayFocusIsolationAndRecoveryVerified;
        report.Details["story_trigger_rearmed_after_reset"] = storyTriggerRearmedAfterReset;
        report.Details["f1_real_input_toggle_verified"] = f1RealInputToggleVerified;
        report.Details["f1_mid_combat_focus_hygiene_verified"] = f1MidCombatFocusHygieneVerified;
        report.Details["unlock_full_sandbox_idempotent"] = unlockFullSandboxIdempotent;
        report.Details["campfire_billboards_after_f1"] = campfireBillboardsAfterF1;
        report.Details["all_3_zones_traversed"] = all3ZonesTraversed;
    }

    private async Task<bool> VerifyF1OverlayFocusIsolationAndRecoveryAsync(GameSession session, List<string> errors)
    {
        // Regression check (M4-GL-R5-01 Part A): Opening F1 over DialogueBondOverlayController in moral_choice mode
        // and triggering a state-mutating F1 button must NEVER steal focus out of F1 onto hidden moral-choice buttons,
        // ui_accept while F1 is open must NEVER record the moral choice behind F1, and closing F1 must keep focus valid.
        await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
        await WaitFramesAsync(2);
        TabContainer? debugTabs = FindFirstTabContainer(_main.DebugOverlay);
        if (debugTabs is not null)
        {
            debugTabs.CurrentTab = 0;
            await NextFrameAsync();
        }

        Button? openMoralBtn = FindButtonByTextPrefix(_main.DebugOverlay, "Open Moral Choice UI");
        bool openMoralBtnFound = _main.DebugOverlay.IsOpen && openMoralBtn is not null;
        Check(errors, openMoralBtnFound, "F1 'Open Moral Choice UI' button unavailable during focus isolation check.");
        if (openMoralBtn is not null)
        {
            await ActivateButtonControlAsync(openMoralBtn);
            await WaitFramesAsync(3);
        }

        bool moralOpenedCleanly = !_main.DebugOverlay.IsOpen &&
                                  _main.ActiveOverlay is DialogueBondOverlayController moralDlg &&
                                  moralDlg.IsOverlayOpen &&
                                  !session.State.WorldSlice.MoralChoicesByNode.ContainsKey("choice_reliquary_seal");
        Check(errors, moralOpenedCleanly,
            $"DialogueBondOverlayController moral_choice did not open cleanly for focus isolation check (f1Open={_main.DebugOverlay.IsOpen}, overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}').");

        await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
        await WaitFramesAsync(2);
        if (debugTabs is not null && debugTabs.GetTabCount() > 1)
        {
            debugTabs.CurrentTab = 1;
            await NextFrameAsync();
        }

        Button? resetMoralBtn = FindButtonByTextPrefix(_main.DebugOverlay, "Reset Moral Choice");
        bool resetMoralBtnFound = _main.DebugOverlay.IsOpen && resetMoralBtn is not null;
        Check(errors, resetMoralBtnFound, "F1 'Reset Moral Choice' button unavailable during focus isolation check.");
        if (resetMoralBtn is not null)
        {
            await ActivateButtonControlAsync(resetMoralBtn);
            await WaitFramesAsync(4);
        }

        Control? focusDuringF1Moral = GetViewport()?.GuiGetFocusOwner();
        bool moralFocusStayedInF1 = _main.DebugOverlay.IsOpen &&
                                    IsFocusInside(focusDuringF1Moral, _main.DebugOverlay);
        Check(errors, moralFocusStayedInF1,
            $"State-mutating F1 button over moral_choice stole focus out of F1 (f1Open={_main.DebugOverlay.IsOpen}, focus='{focusDuringF1Moral?.Name.ToString() ?? "null"}').");

        await SendActionAsync("ui_accept");
        await WaitFramesAsync(2);
        Control? focusAfterAcceptInF1 = GetViewport()?.GuiGetFocusOwner();
        bool moralUntouchedAfterAccept = _main.DebugOverlay.IsOpen &&
                                         IsFocusInside(focusAfterAcceptInF1, _main.DebugOverlay) &&
                                         !session.State.WorldSlice.MoralChoicesByNode.ContainsKey("choice_reliquary_seal") &&
                                         _main.ActiveOverlay is DialogueBondOverlayController moralStillOpen &&
                                         moralStillOpen.IsOverlayOpen;
        Check(errors, moralUntouchedAfterAccept,
            $"ui_accept inside open F1 leaked into underlying moral_choice overlay (f1Open={_main.DebugOverlay.IsOpen}, choiceRecorded={session.State.WorldSlice.MoralChoicesByNode.ContainsKey("choice_reliquary_seal")}, overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}').");

        await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
        await WaitFramesAsync(2);
        Control? focusAfterF1MoralClose = GetViewport()?.GuiGetFocusOwner();
        bool moralFocusRestoredAfterF1 = !_main.DebugOverlay.IsOpen &&
                                         _main.ActiveOverlay is DialogueBondOverlayController moralAfterF1 &&
                                         moralAfterF1.IsOverlayOpen &&
                                         IsFocusInside(focusAfterF1MoralClose, moralAfterF1);
        Check(errors, moralFocusRestoredAfterF1,
            $"Closing F1 over moral_choice did not restore valid visible focus inside DialogueBondOverlayController (f1Open={_main.DebugOverlay.IsOpen}, focus='{focusAfterF1MoralClose?.Name.ToString() ?? "null"}').");

        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(2);
        bool moralClosedCleanly = _main.ActiveOverlay is null;
        Check(errors, moralClosedCleanly,
            $"Cancel did not close moral_choice overlay after focus isolation check (overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}').");

        // Regression check (M4-GL-R5-01 Part B): Opening F1 over CodexMentorOverlayController with dynamic hero button
        // focused, triggering +1000 Zenny so RefreshHeroStrip() frees the previously focused control, keeping focus in F1,
        // and verifying CloseDrawer() + EnsureFocusInsideOverlay() recovers valid visible focus inside CodexMentorOverlay.
        await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
        await WaitFramesAsync(2);
        if (debugTabs is not null)
        {
            debugTabs.CurrentTab = 0;
            await NextFrameAsync();
        }

        Button? openCodexBtn = FindButtonByTextPrefix(_main.DebugOverlay, "Open Codex & Mentors");
        bool openCodexBtnFound = _main.DebugOverlay.IsOpen && openCodexBtn is not null;
        Check(errors, openCodexBtnFound, "F1 'Open Codex & Mentors' button unavailable during focus recovery check.");
        if (openCodexBtn is not null)
        {
            await ActivateButtonControlAsync(openCodexBtn);
            await WaitFramesAsync(3);
        }

        Control? codexFocusBefore = GetViewport()?.GuiGetFocusOwner();
        bool codexInitialFocusOk = !_main.DebugOverlay.IsOpen &&
                                   _main.ActiveOverlay is CodexMentorOverlayController codexDlg &&
                                   codexDlg.IsOverlayOpen &&
                                   IsFocusInside(codexFocusBefore, codexDlg);
        Check(errors, codexInitialFocusOk,
            $"CodexMentorOverlayController did not start with valid visible focus inside overlay (focus='{codexFocusBefore?.Name.ToString() ?? "null"}').");

        await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
        await WaitFramesAsync(2);
        if (debugTabs is not null && debugTabs.GetTabCount() > 2)
        {
            debugTabs.CurrentTab = 2;
            await NextFrameAsync();
        }

        Button? addZennyBtn = FindButtonByTextPrefix(_main.DebugOverlay, "+1000 Zenny");
        bool addZennyBtnFound = _main.DebugOverlay.IsOpen && addZennyBtn is not null;
        Check(errors, addZennyBtnFound, "F1 '+1000 Zenny' button unavailable during Codex focus recovery check.");
        if (addZennyBtn is not null)
        {
            await ActivateButtonControlAsync(addZennyBtn);
            await WaitFramesAsync(4);
        }

        Control? focusDuringF1Codex = GetViewport()?.GuiGetFocusOwner();
        bool codexPriorControlRebuilt = codexFocusBefore is not null && !GodotObject.IsInstanceValid(codexFocusBefore);
        bool codexFocusStayedInF1 = _main.DebugOverlay.IsOpen &&
                                    IsFocusInside(focusDuringF1Codex, _main.DebugOverlay);
        Check(errors, codexPriorControlRebuilt,
            "CodexMentorOverlayController._heroStrip did not rebuild/free the prior focused hero button on F1 +1000 Zenny.");
        Check(errors, codexFocusStayedInF1,
            $"F1 +1000 Zenny over CodexMentorOverlayController lost focus from F1 (focus='{focusDuringF1Codex?.Name.ToString() ?? "null"}').");

        await SendActionAsync(GameSession.InputActions.TogglePlaytestDebug);
        await WaitFramesAsync(2);
        Control? focusAfterF1CodexClose = GetViewport()?.GuiGetFocusOwner();
        bool codexFocusRecoveredAfterF1 = !_main.DebugOverlay.IsOpen &&
                                         _main.ActiveOverlay is CodexMentorOverlayController codexAfterF1 &&
                                         codexAfterF1.IsOverlayOpen &&
                                         IsFocusInside(focusAfterF1CodexClose, codexAfterF1);
        Check(errors, codexFocusRecoveredAfterF1,
            $"Closing F1 after CodexMentorOverlayController dynamic rebuild dropped focus (focus='{focusAfterF1CodexClose?.Name.ToString() ?? "null"}').");

        await SendActionAsync(GameSession.InputActions.Cancel);
        await WaitFramesAsync(2);
        bool codexClosedCleanly = _main.ActiveOverlay is null && _main.ActiveZone?.InputActive == true;
        Check(errors, codexClosedCleanly,
            $"Cancel did not close CodexMentorOverlayController and restore world input cleanly (overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}', inputActive={_main.ActiveZone?.InputActive}).");

        if (debugTabs is not null)
        {
            debugTabs.CurrentTab = 0;
        }

        return openMoralBtnFound &&
               moralOpenedCleanly &&
               resetMoralBtnFound &&
               moralFocusStayedInF1 &&
               moralUntouchedAfterAccept &&
               moralFocusRestoredAfterF1 &&
               moralClosedCleanly &&
               openCodexBtnFound &&
               codexInitialFocusOk &&
               addZennyBtnFound &&
               codexPriorControlRebuilt &&
               codexFocusStayedInF1 &&
               codexFocusRecoveredAfterF1 &&
               codexClosedCleanly;
    }

    // =========================================================================
    // Shared Authentic Input, Telemetry & World Helpers
    // =========================================================================

    private async Task<bool> FastTravelViaWorldMapUiAsync(
        string targetZoneId,
        List<string> errors,
        string? verifyLockedZoneId = null,
        string? expectedStoryPinZoneId = null,
        bool assertStoryPinCleared = false)
    {
        ZoneBase3D? activeZone = _main.ActiveZone;
        if (activeZone is null || !GodotObject.IsInstanceValid(activeZone))
        {
            errors.Add($"No active zone available before opening World Map for '{targetZoneId}'.");
            return false;
        }

        await ActivateNamedButtonAsync(activeZone.Hud, "BtnHudMap", errors);
        await WaitFramesAsync(2);
        WorldMapOverlayController? map = _main.ActiveOverlay as WorldMapOverlayController;
        bool opened = map is not null;
        Check(errors, opened, $"BtnHudMap did not open WorldMapOverlayController before fast-travel to '{targetZoneId}'.");
        if (map is null)
        {
            return false;
        }

        bool targetPinUnlocked = map.IsZonePinUnlocked(targetZoneId);
        Check(errors, targetPinUnlocked, $"World Map pin '{targetZoneId}' should be unlocked.");

        bool storyPinOk = true;
        if (expectedStoryPinZoneId is not null)
        {
            storyPinOk = string.Equals(map.ActiveStoryPinZoneId, expectedStoryPinZoneId, StringComparison.Ordinal);
            Check(errors, storyPinOk, $"World Map expected ! story pin on '{expectedStoryPinZoneId}', got '{map.ActiveStoryPinZoneId}'.");
        }
        else if (assertStoryPinCleared)
        {
            storyPinOk = string.IsNullOrWhiteSpace(map.ActiveStoryPinZoneId);
            Check(errors, storyPinOk, $"World Map expected ! story pin cleared, got '{map.ActiveStoryPinZoneId}'.");
        }

        bool lockedCheckOk = true;
        if (verifyLockedZoneId is not null)
        {
            bool lockedPinState = !map.IsZonePinUnlocked(verifyLockedZoneId);
            Check(errors, lockedPinState, $"World Map pin '{verifyLockedZoneId}' should be locked.");
            string currentZoneId = activeZone.ZoneId;
            await ActivateNamedButtonAsync(map, $"WorldMapPin_{verifyLockedZoneId}", errors);
            await WaitFramesAsync(2);
            Button? lockedTravelBtn = map.FindChild("BtnWorldMapFastTravel", recursive: true, owned: false) as Button;
            bool disabledWhenLocked = lockedTravelBtn is not null && lockedTravelBtn.Disabled;
            bool stayedOpenInSameZone = ReferenceEquals(_main.ActiveOverlay, map) &&
                                        string.Equals(_main.ActiveZone?.ZoneId, currentZoneId, StringComparison.Ordinal);
            Check(errors, disabledWhenLocked, $"BtnWorldMapFastTravel must be disabled when locked pin '{verifyLockedZoneId}' is selected.");
            Check(errors, stayedOpenInSameZone, $"Clicking locked pin '{verifyLockedZoneId}' should keep World Map open in '{currentZoneId}'.");
            lockedCheckOk = lockedPinState && disabledWhenLocked && stayedOpenInSameZone;
        }

        Button? targetPin = map.FindChild($"WorldMapPin_{targetZoneId}", recursive: true, owned: false) as Button;
        bool pinFound = targetPin is not null && targetPin.IsVisibleInTree();
        Check(errors, pinFound, $"WorldMapPin_{targetZoneId} not found or hidden.");
        if (targetPin is not null && pinFound)
        {
            targetPin.GrabFocus();
            await WaitFramesAsync(2);
        }

        Button? fastTravelBtn = map.FindChild("BtnWorldMapFastTravel", recursive: true, owned: false) as Button;
        bool travelBtnReady = fastTravelBtn is not null && fastTravelBtn.IsVisibleInTree() && !fastTravelBtn.Disabled;
        Check(errors, travelBtnReady, $"BtnWorldMapFastTravel unavailable after selecting unlocked pin '{targetZoneId}'.");
        if (fastTravelBtn is not null && travelBtnReady)
        {
            await ActivateButtonControlAsync(fastTravelBtn);
        }

        await WaitFramesAsync(3);
        bool arrived = _main.ActiveOverlay is null &&
                       string.Equals(_main.ActiveZone?.ZoneId, targetZoneId, StringComparison.Ordinal);
        Check(errors, arrived,
            $"World Map UI Fast-Travel to '{targetZoneId}' failed (overlay='{_main.ActiveOverlay?.OverlayId ?? "null"}', zone='{_main.ActiveZone?.ZoneId ?? "null"}').");

        return opened && targetPinUnlocked && storyPinOk && lockedCheckOk && pinFound && travelBtnReady && arrived;
    }

    private static bool VerifyExplorationHudNoTopOverlap(ZoneBase3D zone, List<string> errors)
    {
        Control? topLeft = zone.Hud.FindChild("TopLeftLeaderCard", recursive: true, owned: false) as Control;
        Control? objective = zone.Hud.FindChild("CurrentObjectiveBanner", recursive: true, owned: false) as Control;
        Control? topRight = zone.Hud.FindChild("TopRightStatusCard", recursive: true, owned: false) as Control;

        if (topLeft is null || !topLeft.IsVisibleInTree() ||
            objective is null || !objective.IsVisibleInTree() ||
            topRight is null || !topRight.IsVisibleInTree())
        {
            errors.Add($"ExplorationHud top bar panels missing or hidden in '{zone.ZoneId}'.");
            return false;
        }

        Rect2 tlRect = topLeft.GetGlobalRect();
        Rect2 objRect = objective.GetGlobalRect();
        Rect2 trRect = topRight.GetGlobalRect();

        bool noOverlap = !tlRect.Intersects(objRect) &&
                         !objRect.Intersects(trRect) &&
                         !tlRect.Intersects(trRect);
        Check(errors, noOverlap,
            $"ExplorationHud top bar overlap in '{zone.ZoneId}': TopLeft={tlRect}, Objective={objRect}, TopRight={trRect}.");
        return noOverlap;
    }

    private async Task<(List<string> Expressions, double MaxFrameHeightPx, bool AllLinesFitViewport)> TriggerNpcRecruitBeatAsync(
        PastoralValleyController valley,
        string npcId,
        string expectedBeatId,
        List<string> errors)
    {
        InteractableNode3D? npc = valley.FindInteractable(npcId);
        Check(errors, npc is not null && npc.Visible && npc.IsEnabled, $"Pre-recruitment NPC '{npcId}' missing or disabled.");
        if (npc is not null)
        {
            npc.TriggerInteract();
            await WaitFramesAsync(2);
        }

        var dialogueResult = await CompleteActiveStoryDialogueViaInputAsync(errors, expectedBeatId);
        valley.RefreshWorldState();
        await WaitFramesAsync(1);
        Check(errors, npc is null || (!npc.Visible && !npc.IsEnabled), $"Pre-recruitment NPC '{npcId}' did not despawn after '{expectedBeatId}'.");
        return dialogueResult;
    }

    private async Task<(List<string> Expressions, double MaxFrameHeightPx, bool AllLinesFitViewport)> CompleteActiveStoryDialogueViaInputAsync(
        List<string> errors,
        string expectedBeatId)
    {
        var seenExpressions = new List<string>();
        double maxFrameHeightPx = 0.0;
        bool allLinesFitViewport = true;

        DialogueBondOverlayController? dlg = _main.ActiveOverlay as DialogueBondOverlayController;
        if (dlg is null || !dlg.IsOverlayOpen)
        {
            errors.Add($"Expected Story Beat dialogue '{expectedBeatId}' to be open, but ActiveOverlay was '{_main.ActiveOverlay?.OverlayId ?? "null"}'.");
            return (seenExpressions, maxFrameHeightPx, false);
        }

        Check(errors, string.Equals(dlg.ActiveStoryBeatId, expectedBeatId, StringComparison.Ordinal),
            $"Expected ActiveStoryBeatId '{expectedBeatId}', got '{dlg.ActiveStoryBeatId}'.");
        Check(errors, dlg.IsLiveWorldStoryMode, $"Story Beat '{expectedBeatId}' was not in live-world mode.");

        await WaitFramesAsync(1);

        // Advance every dialogue line + dismiss Recruit Banner / Mechanic Spotlight via REAL InputEventAction("interact")!
        int safety = 0;
        while (_main.ActiveOverlay is DialogueBondOverlayController activeDlg && activeDlg.IsOverlayOpen && safety < 24)
        {
            if (!activeDlg.IsSpotlightBannerVisible)
            {
                if (!string.IsNullOrWhiteSpace(activeDlg.CurrentSpeakerExpression))
                {
                    seenExpressions.Add(activeDlg.CurrentSpeakerExpression);
                }

                Control? frame = activeDlg.FindChild("StoryDialogueFrame", recursive: true, owned: false) as Control;
                Button? nextBtn = activeDlg.FindChild("BtnStoryNext", recursive: true, owned: false) as Button;
                Label? progressLbl = activeDlg.FindChild("StoryLineProgressLabel", recursive: true, owned: false) as Label;
                Vector2 vpSize = activeDlg.GetViewportRect().Size;
                if (vpSize.X <= 1.0f || vpSize.Y <= 1.0f)
                {
                    vpSize = new Vector2(1280.0f, 720.0f);
                }

                bool lineFits = true;
                if (frame is null || !frame.IsVisibleInTree())
                {
                    lineFits = false;
                    errors.Add($"Story Beat '{expectedBeatId}' line {activeDlg.CurrentLineIndex}: StoryDialogueFrame missing or hidden.");
                }
                else
                {
                    Rect2 frameRect = frame.GetGlobalRect();
                    if (frameRect.Size.Y > maxFrameHeightPx)
                    {
                        maxFrameHeightPx = frameRect.Size.Y;
                    }

                    if (frameRect.Size.Y <= 0.0f || frameRect.Size.Y > 240.0f ||
                        frameRect.Position.Y < 0.0f || frameRect.End.Y > vpSize.Y + 0.5f)
                    {
                        lineFits = false;
                        errors.Add($"Story Beat '{expectedBeatId}' line {activeDlg.CurrentLineIndex}: StoryDialogueFrame out of viewport budget (rect={frameRect}, vp={vpSize}).");
                    }
                }

                if (nextBtn is null || !nextBtn.IsVisibleInTree())
                {
                    lineFits = false;
                    errors.Add($"Story Beat '{expectedBeatId}' line {activeDlg.CurrentLineIndex}: BtnStoryNext missing or hidden.");
                }
                else
                {
                    Rect2 nextRect = nextBtn.GetGlobalRect();
                    if (nextRect.End.Y > vpSize.Y + 0.5f || nextRect.End.X > vpSize.X + 0.5f)
                    {
                        lineFits = false;
                        errors.Add($"Story Beat '{expectedBeatId}' line {activeDlg.CurrentLineIndex}: BtnStoryNext clipped off viewport (rect={nextRect}, vp={vpSize}).");
                    }
                }

                if (progressLbl is null || !progressLbl.IsVisibleInTree() || progressLbl.GetGlobalRect().Size.X < 30.0f)
                {
                    lineFits = false;
                    errors.Add($"Story Beat '{expectedBeatId}' line {activeDlg.CurrentLineIndex}: StoryLineProgressLabel missing or crushed (width={progressLbl?.GetGlobalRect().Size.X ?? 0.0f}).");
                }

                allLinesFitViewport &= lineFits;
            }

            await SendActionAsync(GameSession.InputActions.Interact);
            await WaitFramesAsync(1);
            safety++;
        }

        Check(errors, _main.ActiveOverlay is null, $"Story Beat '{expectedBeatId}' overlay did not close cleanly after interact presses.");
        return (seenExpressions, maxFrameHeightPx, allLinesFitViewport);
    }

    private void VerifyAll21SemanticControlNames(CombatHudController hud, List<string> errors)
    {
        for (int i = 0; i < Canonical21CombatControlNames.Length; i++)
        {
            string name = Canonical21CombatControlNames[i];
            if (hud.FindChild(name, recursive: true, owned: false) is not Control)
            {
                errors.Add($"Missing canonical Combat HUD control '{name}'.");
            }
        }
    }

    private void CaptureAndValidateCommandRootMetrics(CombatHudController hud, HeadlessE2eProbeReport report)
    {
        Check(report.Errors, hud.CurrentUiState == CombatUiState.CommandRoot, $"Expected CommandRoot when sampling HUD metrics, got {hud.CurrentUiState}.");

        report.UiStateRoot = hud.CurrentUiState.ToString();
        report.PrimaryRootButtons = hud.CountVisiblePrimaryCommandButtons();
        report.TotalRootButtons = hud.CountVisibleInteractiveButtons();
        report.OpenStageRatioRoot = Math.Round(1.0 - hud.ComputeOccludedScreenRatio(), 4);
        report.TopChromePx = Math.Round(hud.GetTopChromeHeight(), 2);
        report.BottomChromePx = Math.Round(hud.GetBottomChromeHeight(), 2);
        report.HasPermanentSidebars = hud.HasPermanentSidebars();
        report.BackRowVisible = hud.IsBackRowVisible();
        report.ReserveVentPillVisible = hud.IsReserveVentPillVisible();
        report.StrainPillVisible = hud.IsStrainPillVisible();
        report.DragonCmdVisible = hud.IsDragonCommandVisible();

        Check(report.Errors, report.PrimaryRootButtons is >= 1 and <= 5, $"primary_root_buttons out of range [1..5]: {report.PrimaryRootButtons}.");
        Check(report.Errors, report.TotalRootButtons is >= 1 and <= 10, $"total_root_buttons out of range [1..10]: {report.TotalRootButtons}.");
        Check(report.Errors, report.OpenStageRatioRoot >= 0.72, $"open_stage_ratio_root below 0.72: {report.OpenStageRatioRoot}.");
        Check(report.Errors, report.TopChromePx is > 0.0 and <= 54.0, $"top_chrome_px out of range (0..54]: {report.TopChromePx}.");
        Check(report.Errors, report.BottomChromePx is > 0.0 and <= 160.0, $"bottom_chrome_px out of range (0..160]: {report.BottomChromePx}.");
        Check(report.Errors, report.HasPermanentSidebars == false, "has_permanent_sidebars must be false.");
    }

    private async Task<double> AwaitRoundAndSampleExecutingAsync(
        IsometricCombatArenaController arena,
        Func<Task> triggerFinalConfirmAsync,
        double? rootOpenStageRatio,
        List<string> errors,
        int maxFrames = 900)
    {
        CombatHudController hud = arena.Hud;
        Control? bottomChrome = hud.FindChild("CombatBottomChrome", recursive: true, owned: false) as Control;
        Control? helpFooter = hud.FindChild("CombatHelpFooter", recursive: true, owned: false) as Control;

        int executingFrames = 0;
        int bottomVisibleViolations = 0;
        int helpFooterVisibleViolations = 0;
        double minOpenStage = 1.0;

        SceneTree tree = GetTree();
        Action onProcessFrame = () =>
        {
            if (!GodotObject.IsInstanceValid(hud) || hud.CurrentUiState != CombatUiState.Executing)
            {
                return;
            }

            executingFrames++;
            double open = Math.Round(1.0 - hud.ComputeOccludedScreenRatio(), 4);
            if (open < minOpenStage)
            {
                minOpenStage = open;
            }

            if (bottomChrome is not null && GodotObject.IsInstanceValid(bottomChrome) && bottomChrome.IsVisibleInTree())
            {
                bottomVisibleViolations++;
            }

            if (helpFooter is not null && GodotObject.IsInstanceValid(helpFooter) && helpFooter.IsVisibleInTree())
            {
                helpFooterVisibleViolations++;
            }

            if (executingFrames == 2)
            {
                GameSession.Instance.DebugSetCombatSpeed(4);
            }
        };

        GameSession.Instance.DebugSetCombatSpeed(1);
        tree.ProcessFrame += onProcessFrame;
        try
        {
            await triggerFinalConfirmAsync();

            int frame = 0;
            while ((arena.IsResolvingRound || hud.CurrentUiState == CombatUiState.Executing) && frame < maxFrames)
            {
                await NextFrameAsync();
                frame++;
            }
        }
        finally
        {
            tree.ProcessFrame -= onProcessFrame;
            GameSession.Instance.DebugSetCombatSpeed(1);
        }

        Check(errors, executingFrames >= 1, "Never sampled a rendered CombatUiState.Executing frame during round resolution.");
        Check(errors, bottomVisibleViolations == 0, $"CombatBottomChrome remained visible on {bottomVisibleViolations} Executing frame(s).");
        Check(errors, helpFooterVisibleViolations == 0, $"CombatHelpFooter remained visible on {helpFooterVisibleViolations} Executing frame(s).");
        double resultRatio = executingFrames >= 1 ? minOpenStage : 0.0;
        Check(errors, resultRatio >= 0.88, $"open_stage_ratio_executing fell below 0.88: {resultRatio:0.0000}.");
        if (rootOpenStageRatio.HasValue)
        {
            Check(errors, resultRatio > rootOpenStageRatio.Value,
                $"open_stage_ratio_executing ({resultRatio:0.0000}) must strictly exceed open_stage_ratio_root ({rootOpenStageRatio.Value:0.0000}).");
        }

        return resultRatio;
    }

    private async Task AwaitRoundCompletionFastAsync(
        IsometricCombatArenaController arena,
        Func<Task> triggerFinalConfirmAsync,
        int maxFrames = 600)
    {
        GameSession.Instance.DebugSetCombatSpeed(4);
        try
        {
            await triggerFinalConfirmAsync();
            await ConfirmSafeguardOrManualPromptIfActiveAsync(arena.Hud);

            int frame = 0;
            while ((arena.IsResolvingRound || arena.Hud.CurrentUiState == CombatUiState.Executing) && frame < maxFrames)
            {
                await NextFrameAsync();
                frame++;
            }
        }
        finally
        {
            GameSession.Instance.DebugSetCombatSpeed(1);
        }
    }

    private async Task ConfirmSafeguardOrManualPromptIfActiveAsync(CombatHudController hud)
    {
        if (hud.IsVentSafeguardActive || hud.IsManualReadyPromptActive)
        {
            Button? fightBtn = hud.FindChild("BtnFightNow", recursive: true, owned: false) as Button;
            if (fightBtn is not null && fightBtn.IsVisibleInTree())
            {
                await ActivateButtonControlAsync(fightBtn);
            }
            else
            {
                await SendActionAsync(GameSession.InputActions.Interact);
            }
        }
    }

    private async Task QueueSkillByNameAsync(
        CombatHudController hud,
        string skillName,
        List<string> errors,
        bool confirmTarget)
    {
        await ActivateNamedButtonAsync(hud, "BtnCmdSkills", errors);
        Button? skillBtn = FindVisibleSubDrawerButton(hud, skillName);
        Check(errors, skillBtn is not null && !skillBtn.Disabled, $"Skill button '{skillName}' not found or disabled in SubDrawer.");
        if (skillBtn is not null)
        {
            await ActivateButtonControlAsync(skillBtn);
        }

        if (confirmTarget && hud.CurrentUiState == CombatUiState.TargetSelect)
        {
            await SendActionAsync(GameSession.InputActions.Interact);
            await WaitFramesAsync(2);
        }
    }

    private async Task SelectFrontSlotAsync(CombatHudController hud, int targetSlot)
    {
        for (int attempt = 0; attempt < 4 && hud.ActiveHeroPartySlot != targetSlot; attempt++)
        {
            await SendActionAsync(GameSession.InputActions.CycleLeaderPrev);
            await WaitFramesAsync(1);
        }
    }

    private async Task SendActionAsync(string action)
    {
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = true, Strength = 1.0f });
        await NextFrameAsync();
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = false, Strength = 0.0f });
        await NextFrameAsync();
    }

    private async Task SendTabKeyAsync()
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Tab, PhysicalKeycode = Key.Tab, Pressed = true });
        await NextFrameAsync();
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Tab, PhysicalKeycode = Key.Tab, Pressed = false });
        await NextFrameAsync();
    }

    private async Task ActivateNamedButtonAsync(Node root, string controlName, List<string> errors)
    {
        Button? btn = root.FindChild(controlName, recursive: true, owned: false) as Button;
        if (btn is null || !btn.IsVisibleInTree() || btn.Disabled)
        {
            errors.Add($"Button '{controlName}' not found, hidden, or disabled under '{root.Name}'.");
            return;
        }

        await ActivateButtonControlAsync(btn);
    }

    private async Task ActivateButtonControlAsync(Button btn)
    {
        if (btn.FocusMode != Control.FocusModeEnum.None)
        {
            btn.GrabFocus();
            await NextFrameAsync();
            // For CombatHud buttons, _UnhandledInput bridges interact -> Pressed; for general UI Buttons, emit Pressed if interact doesn't trigger ui_accept.
            bool inCombatHud = IsDescendantOfCombatHud(btn);
            if (inCombatHud)
            {
                await SendActionAsync(GameSession.InputActions.Interact);
                return;
            }
        }

        btn.EmitSignal(BaseButton.SignalName.Pressed);
        await WaitFramesAsync(2);
    }

    private static bool IsDescendantOfCombatHud(Node node)
    {
        Node? cur = node;
        while (cur is not null)
        {
            if (cur is CombatHudController)
            {
                return true;
            }

            cur = cur.GetParent();
        }

        return false;
    }

    private static Button? FindVisibleSubDrawerButton(CombatHudController hud, string textContains)
    {
        for (int i = 0; i < 40; i++)
        {
            if (hud.FindChild($"SubDrawerRow_{i}", recursive: true, owned: false) is Button btn &&
                btn.IsVisibleInTree() &&
                btn.Text.Contains(textContains, StringComparison.OrdinalIgnoreCase))
            {
                return btn;
            }
        }

        return null;
    }

    private static Button? FindButtonByTextPrefix(Node root, string prefix)
    {
        var queue = new Queue<Node>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            Node cur = queue.Dequeue();
            if (cur is Button btn && btn.IsVisibleInTree() &&
                btn.Text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return btn;
            }

            int count = cur.GetChildCount();
            for (int i = 0; i < count; i++)
            {
                queue.Enqueue(cur.GetChild(i));
            }
        }

        return null;
    }

    private static bool IsFocusInside(Control? focus, Control container) =>
        focus is not null &&
        GodotObject.IsInstanceValid(focus) &&
        focus.IsInsideTree() &&
        focus.IsVisibleInTree() &&
        (ReferenceEquals(focus, container) || container.IsAncestorOf(focus));

    private static TabContainer? FindFirstTabContainer(Node root)
    {
        var queue = new Queue<Node>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            Node cur = queue.Dequeue();
            if (cur is TabContainer tabs)
            {
                return tabs;
            }

            int count = cur.GetChildCount();
            for (int i = 0; i < count; i++)
            {
                queue.Enqueue(cur.GetChild(i));
            }
        }

        return null;
    }

    private static void PopulateProgressionFields(GameState state, BalanceDatabase db, HeadlessE2eProbeReport report)
    {
        report.PartyCount = state.Party.Heroes.Count;
        report.StageIndex = state.Progression.CurrentStoryStage;
        report.CompletedBeats = db.OrderedStoryBeats
            .Where(b => state.Progression.IsBeatCompleted(b.Id))
            .Select(b => b.Id)
            .ToList();
        report.UnlockedFeatures = state.Progression.UnlockedFeatureFlags
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
        report.UnlockedZones = state.Progression.UnlockedZoneIds
            .OrderBy(z => z, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Samples the 5 Combat HUD visibility booleans from the live Godot scene tree for
    /// out-of-combat probes (<c>campaign_full_arc</c>, <c>sandbox_and_f1_jump</c>).
    /// If any <see cref="CombatHudController"/> is mounted and currently visible in the tree
    /// (catching any leaked-combat-HUD defect), aggregates its live telemetry getters; otherwise
    /// records truthful <see langword="false"/> visibility flags while keeping the 7 combat-layout
    /// metrics (<c>UiStateRoot</c>..<c>BottomChromePx</c>) unset (<see langword="null"/>).
    /// </summary>
    private static void PopulateOutOfCombatHudVisibilityFlags(Node? root, HeadlessE2eProbeReport report)
    {
        bool hasPermanentSidebars = false;
        bool backRowVisible = false;
        bool reserveVentPillVisible = false;
        bool strainPillVisible = false;
        bool dragonCmdVisible = false;

        if (root is not null && GodotObject.IsInstanceValid(root))
        {
            var queue = new Queue<Node>();
            queue.Enqueue(root);
            while (queue.Count > 0)
            {
                Node current = queue.Dequeue();
                if (!GodotObject.IsInstanceValid(current) || current.IsQueuedForDeletion())
                {
                    continue;
                }

                if (current is CombatHudController hud && IsControlEffectivelyVisibleInTree(hud))
                {
                    hasPermanentSidebars |= hud.HasPermanentSidebars();
                    backRowVisible |= hud.IsBackRowVisible();
                    reserveVentPillVisible |= hud.IsReserveVentPillVisible();
                    strainPillVisible |= hud.IsStrainPillVisible();
                    dragonCmdVisible |= hud.IsDragonCommandVisible();
                }

                int childCount = current.GetChildCount();
                for (int i = 0; i < childCount; i++)
                {
                    queue.Enqueue(current.GetChild(i));
                }
            }
        }

        report.HasPermanentSidebars = hasPermanentSidebars;
        report.BackRowVisible = backRowVisible;
        report.ReserveVentPillVisible = reserveVentPillVisible;
        report.StrainPillVisible = strainPillVisible;
        report.DragonCmdVisible = dragonCmdVisible;
    }

    internal static bool IsControlEffectivelyVisibleInTree(Control control)
    {
        if (!GodotObject.IsInstanceValid(control) ||
            control.IsQueuedForDeletion() ||
            !control.IsInsideTree() ||
            !control.IsVisibleInTree())
        {
            return false;
        }

        CanvasLayer? ownerLayer = control.GetCanvasLayerNode();
        if (ownerLayer is not null &&
            (!GodotObject.IsInstanceValid(ownerLayer) ||
             ownerLayer.IsQueuedForDeletion() ||
             !ownerLayer.Visible))
        {
            return false;
        }

        Node? ancestor = control.GetParent();
        while (ancestor is not null)
        {
            if (!GodotObject.IsInstanceValid(ancestor) || ancestor.IsQueuedForDeletion())
            {
                return false;
            }

            if (ancestor is Window win && !win.Visible)
            {
                return false;
            }

            ancestor = ancestor.GetParent();
        }

        return true;
    }

    private GameSession RequireInitializedSession()
    {
        GameSession? session = GameSession.Instance;
        if (session is null || !session.IsInitialized)
        {
            throw new InvalidOperationException("GameSession is not initialized.");
        }

        return session;
    }

    private IsometricCombatArenaController RequireActiveArena()
    {
        IsometricCombatArenaController? arena = _main.ActiveCombatArena;
        if (arena is null || !GodotObject.IsInstanceValid(arena) || !arena.IsEncounterActive)
        {
            throw new InvalidOperationException("IsometricCombatArenaController is not active.");
        }

        return arena;
    }

    private PastoralValleyController RequirePastoralValley()
    {
        if (_main.ActiveZone is PastoralValleyController valley && GodotObject.IsInstanceValid(valley))
        {
            return valley;
        }

        throw new InvalidOperationException($"Expected PastoralValleyController active, got '{_main.ActiveZone?.ZoneId ?? "null"}'.");
    }

    private static bool TryValidateOutputPath(string outputPath, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            error = "Output path is empty.";
            return false;
        }

        try
        {
            string fullPath = System.IO.Path.GetFullPath(outputPath);
            if (System.IO.Directory.Exists(fullPath))
            {
                error = "Output path points to an existing directory.";
                return false;
            }

            string? dir = System.IO.Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(dir))
            {
                error = "Could not resolve parent directory.";
                return false;
            }

            System.IO.Directory.CreateDirectory(dir);
            if (System.IO.File.Exists(fullPath))
            {
                using (System.IO.FileStream existingFs = new(
                    fullPath,
                    System.IO.FileMode.Open,
                    System.IO.FileAccess.Write,
                    System.IO.FileShare.ReadWrite))
                {
                }

                return true;
            }

            string probeFile = System.IO.Path.Combine(dir, $".dracokith_probe_write_check_{Guid.NewGuid():N}.tmp");
            using (System.IO.FileStream fs = System.IO.File.Create(probeFile))
            {
                fs.WriteByte(0x20);
            }

            System.IO.File.Delete(probeFile);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static void Check(List<string> errors, bool condition, string failureMessage)
    {
        if (!condition)
        {
            errors.Add(failureMessage);
        }
    }

    private async Task WaitFramesAsync(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await NextFrameAsync();
        }
    }

    private async Task NextFrameAsync()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
