"""Tier 5 White-Box Adversarial Hardening Suite: 50/50 Live Probe Details, Negative CLI, M3 Hotkeys & Core Regressions."""

from __future__ import annotations

import pathlib
import sys
from typing import Any

sys.dont_write_bytecode = True

from tests.e2e.assertions import (
    assert_bool,
    assert_int_not_bool,
    assert_no_godot_runtime_leaks,
    assert_number_not_bool,
    assert_probe_schema_and_pass,
    assert_project_godot_tab_conflict_resolved,
)
from tests.e2e.contracts import (
    GODOT_KEY_TAB,
    MAX_TOTAL_ROOT_BUTTONS,
    MIN_OPEN_STAGE_ROOT,
)
from tests.e2e.harness import E2ETestCase
from tests.e2e.registry import adversarial


def _require_whitebox_probe(case: E2ETestCase, scenario: str, *, is_combat: bool) -> dict[str, Any]:
    res = case.probes.run_godot_probe(scenario)
    case.assertEqual(res.command.returncode, 0, f"--e2e-probe={scenario} failed:\n{res.command.combined_output}")
    assert_no_godot_runtime_leaks(res.command.combined_output, scenario)
    assert_probe_schema_and_pass(res.payload, scenario, is_combat=is_combat)
    assert res.payload is not None
    return res.payload


class Tier5WhiteBoxAdversarialTests(E2ETestCase):
    """Permanent white-box adversarial regression checks closing Challenger A & B blind spots."""

    @adversarial(
        ("F10", "F11", "F13", "F14", "F19"),
        probes=("godot_probe:combat_stage0_solo", "godot_probe:combat_stage1_duo"),
        summary="White-box audit of all 9 live details telemetry keys across combat_stage0_solo and combat_stage1_duo.",
    )
    def test_t5_01_solo_and_duo_probe_details_targeting_quick_inspect_and_cancel_step_back(self) -> None:
        s0 = _require_whitebox_probe(self, "combat_stage0_solo", is_combat=True)
        d0 = s0["details"]
        self.assertEqual(d0["targeted_enemy_name"], "Briar Tusk")
        rounds_to_win = assert_int_not_bool(d0["rounds_to_victory"], "combat_stage0_solo.details.rounds_to_victory")
        self.assertGreaterEqual(rounds_to_win, 1)
        self.assertLessEqual(rounds_to_win, 6)
        self.assertIs(assert_bool(d0["battle_summary_visible"], "combat_stage0_solo.details.battle_summary_visible"), True)
        self.assertEqual(d0["solo_battle_outcome"], "Victory")

        s1 = _require_whitebox_probe(self, "combat_stage1_duo", is_combat=True)
        d1 = s1["details"]
        self.assertIs(assert_bool(d1["quick_inspect_scanned"], "combat_stage1_duo.details.quick_inspect_scanned"), True)
        self.assertIs(assert_bool(d1["quick_inspect_cycled"], "combat_stage1_duo.details.quick_inspect_cycled"), True)
        brackets = assert_int_not_bool(d1["preview_chain_brackets"], "combat_stage1_duo.details.preview_chain_brackets")
        self.assertGreaterEqual(brackets, 1)
        self.assertIs(assert_bool(d1["cancel_step_back_verified"], "combat_stage1_duo.details.cancel_step_back_verified"), True)
        combo_events = assert_int_not_bool(d1["combo_telemetry_events"], "combat_stage1_duo.details.combo_telemetry_events")
        self.assertGreaterEqual(combo_events, 1)

    @adversarial(
        ("F12", "F13", "F15", "F19"),
        probes=("godot_probe:combat_stage2_trio_loom",),
        summary="White-box audit of all 4 live details telemetry keys in combat_stage2_trio_loom (Tactics, Kith, Dragon, Strain).",
    )
    def test_t5_02_stage2_trio_loom_probe_details_tactics_kith_and_dragon_strain(self) -> None:
        s2 = _require_whitebox_probe(self, "combat_stage2_trio_loom", is_combat=True)
        d2 = s2["details"]
        self.assertIs(assert_bool(d2["formation_toggled_in_tactics"], "stage2.details.formation_toggled_in_tactics"), True)
        self.assertIs(assert_bool(d2["kith_tab_verified"], "stage2.details.kith_tab_verified"), True)
        self.assertIs(assert_bool(d2["dragon_active_after_round1"], "stage2.details.dragon_active_after_round1"), True)
        strain_r1 = assert_int_not_bool(d2["active_strain_after_round1"], "stage2.details.active_strain_after_round1")
        self.assertGreaterEqual(strain_r1, 10)
        self.assertLessEqual(strain_r1, 100)

    @adversarial(
        ("F12", "F13", "F15", "F19"),
        probes=("godot_probe:combat_stage3_reserve",),
        summary="White-box audit of all 6 live details keys + True reserve_vent_pill_visible polarity in combat_stage3_reserve.",
    )
    def test_t5_03_stage3_reserve_probe_details_inline_swap_vent_thresholds_and_f15_filter(self) -> None:
        s3 = _require_whitebox_probe(self, "combat_stage3_reserve", is_combat=True)
        self.assertIs(s3["reserve_vent_pill_visible"], True)
        d3 = s3["details"]
        self.assertIs(assert_bool(d3["inline_row_swap_verified"], "stage3.details.inline_row_swap_verified"), True)
        self.assertIs(assert_bool(d3["vent_pill_at_0_strain"], "stage3.details.vent_pill_at_0_strain"), False)
        strain_r1 = assert_int_not_bool(d3["strain_after_round1"], "stage3.details.strain_after_round1")
        self.assertEqual(strain_r1, 15)
        self.assertIs(assert_bool(d3["vent_pill_at_15_strain"], "stage3.details.vent_pill_at_15_strain"), False)
        strain_r3 = assert_int_not_bool(d3["strain_at_round3"], "stage3.details.strain_at_round3")
        self.assertGreaterEqual(strain_r3, 25)
        self.assertIs(
            assert_bool(d3["f15_bond_partner_filtering_verified"], "stage3.details.f15_bond_partner_filtering_verified"),
            True,
        )

    @adversarial(
        ("F09", "F10", "F12", "F14", "F19"),
        probes=("godot_probe:combat_full_6_sandbox",),
        summary="White-box audit of all 7 live details keys + False 0%-Strain Vent polarity in combat_full_6_sandbox.",
    )
    def test_t5_04_sandbox_6hero_probe_details_worst_case_3plus3_tab_golem_and_log(self) -> None:
        sb = _require_whitebox_probe(self, "combat_full_6_sandbox", is_combat=True)
        self.assertIs(sb["reserve_vent_pill_visible"], False)
        ds = sb["details"]
        self.assertIs(assert_bool(ds["tab_focus_suppressed"], "sandbox.details.tab_focus_suppressed"), True)
        self.assertIs(assert_bool(ds["golem_tactics_verified"], "sandbox.details.golem_tactics_verified"), True)
        self.assertIs(assert_bool(ds["log_drawer_toggle_verified"], "sandbox.details.log_drawer_toggle_verified"), True)
        self.assertIs(
            assert_bool(ds["six_press_attack_round_verified"], "sandbox.details.six_press_attack_round_verified"),
            True,
        )
        self.assertIs(
            assert_bool(ds["worst_case_3plus3_vent_visible"], "sandbox.details.worst_case_3plus3_vent_visible"),
            True,
        )
        worst_btns = assert_int_not_bool(
            ds["worst_case_3plus3_total_buttons"], "sandbox.details.worst_case_3plus3_total_buttons"
        )
        self.assertGreaterEqual(worst_btns, 1)
        self.assertLessEqual(worst_btns, MAX_TOTAL_ROOT_BUTTONS)
        worst_ratio = assert_number_not_bool(
            ds["worst_case_3plus3_open_ratio"], "sandbox.details.worst_case_3plus3_open_ratio"
        )
        self.assertGreaterEqual(worst_ratio, MIN_OPEN_STAGE_ROOT)
        self.assertLessEqual(worst_ratio, 1.0)

    @adversarial(
        ("F16", "F17", "F18", "F19"),
        probes=("godot_probe:campaign_full_arc",),
        summary="White-box audit of all 12 live details keys in campaign_full_arc (progression vectors, dialogue fit, HUD, reload).",
    )
    def test_t5_05_campaign_full_arc_probe_details_progression_dialogue_hud_and_reload(self) -> None:
        arc = _require_whitebox_probe(self, "campaign_full_arc", is_combat=False)
        da = arc["details"]
        self.assertIs(assert_bool(da["title_split_verified"], "campaign.details.title_split_verified"), True)
        self.assertIs(
            assert_bool(da["live_world_story_dialogue_verified"], "campaign.details.live_world_story_dialogue_verified"),
            True,
        )
        self.assertEqual(da["party_progression"], [1, 2, 3, 4, 5, 6])
        self.assertEqual(da["campfire_billboard_progression"], [1, 2, 3, 4, 5, 6])
        self.assertEqual(da["vignette_progression"], [0, 1, 2, 3, 4, 5])
        self.assertIs(
            assert_bool(da["out_of_combat_formation_verified"], "campaign.details.out_of_combat_formation_verified"),
            True,
        )
        self.assertIs(
            assert_bool(da["world_map_ui_travel_verified"], "campaign.details.world_map_ui_travel_verified"),
            True,
        )
        self.assertIs(
            assert_bool(da["battle_summary_ui_confirm_verified"], "campaign.details.battle_summary_ui_confirm_verified"),
            True,
        )
        max_dlg_h = assert_number_not_bool(
            da["story_dialogue_max_height_px"], "campaign.details.story_dialogue_max_height_px"
        )
        self.assertGreater(max_dlg_h, 0.0)
        self.assertLessEqual(max_dlg_h, 240.0)
        self.assertIs(
            assert_bool(da["story_dialogue_fits_viewport"], "campaign.details.story_dialogue_fits_viewport"),
            True,
        )
        self.assertIs(
            assert_bool(da["exploration_hud_zero_overlap"], "campaign.details.exploration_hud_zero_overlap"),
            True,
        )
        self.assertIs(
            assert_bool(da["save_reload_roundtrip_verified"], "campaign.details.save_reload_roundtrip_verified"),
            True,
        )

    @adversarial(
        ("F16", "F18", "F19"),
        probes=("godot_probe:sandbox_and_f1_jump",),
        summary="White-box audit of all 12 live details keys in sandbox_and_f1_jump (F1 modal/focus isolation, cleanup, idempotency).",
    )
    def test_t5_06_sandbox_and_f1_jump_probe_details_modal_focus_cleanup_and_idempotency(self) -> None:
        f1 = _require_whitebox_probe(self, "sandbox_and_f1_jump", is_combat=False)
        df = f1["details"]
        for bool_key in (
            "title_sandbox_cta_verified",
            "f1_reset_stage0_verified",
            "f1_pre_beat00_snapshot_load_verified",
            "f1_modal_input_and_shortcut_isolation_verified",
            "f1_combat_exit_and_stale_beat_cleanup_verified",
            "f1_overlay_focus_isolation_and_recovery_verified",
            "story_trigger_rearmed_after_reset",
            "f1_real_input_toggle_verified",
            "f1_mid_combat_focus_hygiene_verified",
            "unlock_full_sandbox_idempotent",
            "all_3_zones_traversed",
        ):
            self.assertIs(assert_bool(df[bool_key], f"sandbox_f1.details.{bool_key}"), True, bool_key)
        billboards = assert_int_not_bool(df["campfire_billboards_after_f1"], "sandbox_f1.details.campfire_billboards_after_f1")
        self.assertEqual(billboards, 6)

    @adversarial(
        ("F19",),
        probes=("godot_cli_raw",),
        summary="All 6 adversarial negative Godot CLI invocations fail closed with rc==2, zero leaks, and zero leaked files.",
    )
    def test_t5_07_adversarial_negative_godot_cli_traversal_missing_dir_unwritable_conflict_and_empty(self) -> None:
        cli_scratch = self.probes.cache_dir / "t5_cli_neg"
        cli_scratch.mkdir(parents=True, exist_ok=True)
        existing_dir = cli_scratch / "existing_dir"
        existing_dir.mkdir(exist_ok=True)
        traversal_out = cli_scratch / "traversal_out.json"
        conflict_out = cli_scratch / "conflict_out.json"

        cases: list[tuple[str, tuple[str, ...], pathlib.Path | None, tuple[str, ...]]] = [
            (
                "traversal_scenario",
                ("--e2e-probe=../escape_attempt", f"--e2e-out={traversal_out}"),
                traversal_out,
                ("[HEADLESS CLI ERROR]",),
            ),
            (
                "missing_e2e_out",
                ("--e2e-probe=combat_stage0_solo",),
                None,
                ("[HEADLESS CLI ERROR]",),
            ),
            (
                "dir_as_e2e_out",
                ("--e2e-probe=combat_stage0_solo", f"--e2e-out={existing_dir}"),
                None,
                ("[HEADLESS CLI ERROR]", "[HEADLESS E2E PROBE ERROR]"),
            ),
            (
                "unwritable_e2e_out",
                ("--e2e-probe=combat_stage0_solo", "--e2e-out=/dev/null/impossible.json"),
                None,
                ("[HEADLESS CLI ERROR]", "[HEADLESS E2E PROBE ERROR]"),
            ),
            (
                "conflicting_smoke_and_probe",
                ("--smoke-test=sandbox", "--e2e-probe=combat_stage0_solo", f"--e2e-out={conflict_out}"),
                conflict_out,
                ("[HEADLESS CLI ERROR]",),
            ),
            (
                "empty_smoke_suite",
                ("--smoke-test=",),
                None,
                ("[HEADLESS CLI ERROR]",),
            ),
        ]

        for label, cli_args, forbidden_file, expected_markers in cases:
            res = self.probes.run_godot_cli_raw(label, cli_args, timeout=30)
            self.assertEqual(res.returncode, 2, f"{label}: expected rc==2, got {res.returncode}:\n{res.combined_output}")
            self.assertTrue(
                any(marker in res.combined_output for marker in expected_markers),
                f"{label}: expected one of {expected_markers} in output:\n{res.combined_output}",
            )
            assert_no_godot_runtime_leaks(res.combined_output, f"t5_cli_neg:{label}")
            if forbidden_file is not None:
                self.assertFalse(forbidden_file.exists(), f"{label}: leaked output file {forbidden_file}")

    @adversarial(
        ("F12", "F14"),
        probes=("project_godot",),
        summary="All 7 M3 combat hotkey actions exist in godot/project.godot with pairwise-disjoint keyboard bindings and zero Tab collision.",
    )
    def test_t5_08_project_godot_m3_combat_hotkeys_and_pairwise_collision_freedom(self) -> None:
        actions = self.probes.parse_project_godot()["input_actions"]
        assert_project_godot_tab_conflict_resolved(actions)

        m3_combat_actions = (
            "combat_tactics",
            "combat_vent",
            "combat_inspect",
            "combat_charge",
            "combat_log",
            "combat_swap_prev",
            "combat_swap_next",
        )
        for act in m3_combat_actions:
            self.assertIn(act, actions, f"godot/project.godot missing M3 combat action '{act}'")
            self.assertTrue(actions[act]["keycodes"], f"M3 combat action '{act}' has no keyboard bindings")
            self.assertNotIn(GODOT_KEY_TAB, actions[act]["keycodes"], f"M3 action '{act}' collides with KEY_TAB")

        combat_context_actions = (
            "interact",
            "cancel",
            "cycle_leader_prev",
            "cycle_leader_next",
            "toggle_playtest_debug",
            *m3_combat_actions,
        )
        key_owners: dict[int, str] = {}
        for act in combat_context_actions:
            self.assertIn(act, actions, f"Missing combat-context action '{act}'")
            for kc in sorted(actions[act]["keycodes"]):
                self.assertNotIn(
                    kc,
                    key_owners,
                    f"Combat-context hotkey collision on keycode {kc}: '{key_owners.get(kc)}' vs '{act}'",
                )
                key_owners[kc] = act

    @adversarial(
        ("F08", "F17", "F19"),
        probes=("dotnet_test", "godot_smoke:sandbox", "godot_smoke:campaign"),
        summary="All 13 Core Tier5AdversarialHardeningTests pass in TRX (Round 1 + Round 2 C2-H01/H02/M02) plus sandbox CanvasLayer & campaign Instant-Clear OnPackDefeated smoke.",
    )
    def test_t5_09_core_tier5_adversarial_regression_suite_and_canvas_layer_smoke_pass(self) -> None:
        test_res = self.probes.run_dotnet_test()
        self.assertEqual(test_res.command.returncode, 0, test_res.command.combined_output)
        self.assertGreaterEqual(test_res.total, 86)
        self.assertEqual(test_res.failed, 0)
        self.assertEqual(test_res.skipped, 0)
        self.assertEqual(test_res.passed, test_res.total)

        expected_core_tier5_tests = (
            "High1_OverburnShockwave_CrossingSwarmqueenPhasePip_TriggersPhase2SummonAndLog",
            "High1_DragonKoAt100StrainByPhase3Dot_CrossingWardenPhasePip_TransitionsPhaseAndUpgradesFlatBarrier",
            "High1_DragonKoAt100StrainByEnemyAttack_CrossingWardenPhasePip_TransitionsPhaseAndUpgradesFlatBarrier",
            "High2_GaleTempo_BoostsSlowerFrontAllyAheadOfInterveningEnemy_AndMatchesPreview",
            "High3_SelectMoralChoice_TogglingOrEquippingRelic_NeverDuplicatesRelicsOrRepeatsBondXp",
            "High4_MidCombatDebugSetDifficulty_SyncsActiveCombat_AndTriggersIronboundCollapse",
            "High4_MidCombatDebugFullRestoreParty_ClearsDrainedAndNeverReinfectsOnFinalize",
            "High4_MidCombatDebugSetPartyLevelAndRosterSync_UpdatesCombatStatsAndAppendsRecruits",
            "Medium1_SpeedExTurnSelector_RejectsForeignSkillUnequippedCodexAndCooldownSkill",
            "Low1_GameStateFromJson_NormalizesNullSubstatesAndClampsOutOfRangeLeaderIndex",
            "Round2_C2H01_MidCombatSetActiveStrainBelowReserved_ClearsUnpayableOrdersAndRestoresAvailableStrain",
            "Round2_C2H02_MidCombatFullRestoreAndSetLevel_WhileBondMerged_PreservesFullPartnerHpOnRevert",
            "Round2_C2M02_GameStateFromJson_NormalizesInnerNullCollectionsWithoutThrowing",
        )
        for short_name in expected_core_tier5_tests:
            self.assertTrue(
                any(full_name.endswith(short_name) for full_name in test_res.test_names),
                f"Expected Core Tier 5 test {short_name!r} missing from TRX ({len(test_res.test_names)} tests)",
            )

        smoke = self.probes.run_godot_smoke("sandbox")
        self.assertEqual(smoke.returncode, 0, smoke.combined_output)
        self.assertIn("[SMOKE TEST PASS] Suite 'sandbox'", smoke.combined_output)
        assert_no_godot_runtime_leaks(smoke.combined_output, "--smoke-test=sandbox")

        campaign_smoke = self.probes.run_godot_smoke("campaign")
        self.assertEqual(campaign_smoke.returncode, 0, campaign_smoke.combined_output)
        self.assertIn("[SMOKE TEST PASS] Suite 'campaign'", campaign_smoke.combined_output)
        assert_no_godot_runtime_leaks(campaign_smoke.combined_output, "--smoke-test=campaign")
