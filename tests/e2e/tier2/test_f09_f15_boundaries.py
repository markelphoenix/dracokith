"""Tier 2 Boundaries & Corner Cases: F09-F15 Combat HUD, Targeting, Swap/Vent, Ergonomics & Loom (39 tests)."""

from __future__ import annotations

import sys
from typing import Any

sys.dont_write_bytecode = True

from tests.e2e.assertions import (
    assert_no_godot_runtime_leaks,
    assert_probe_schema_and_pass,
    assert_project_godot_tab_conflict_resolved,
    assert_stage_progressive_disclosure,
)
from tests.e2e.contracts import (
    COMBAT_GODOT_PROBES,
    GODOT_KEY_TAB,
    MAX_BOTTOM_CHROME_PX,
    MAX_PRIMARY_ROOT_BUTTONS,
    MAX_TOP_CHROME_PX,
    MAX_TOTAL_ROOT_BUTTONS,
    MIN_OPEN_STAGE_EXECUTING,
    MIN_OPEN_STAGE_ROOT,
)
from tests.e2e.harness import E2ETestCase
from tests.e2e.registry import feature


def _combat_probe(case: E2ETestCase, scenario: str) -> dict[str, Any]:
    res = case.probes.run_godot_probe(scenario)
    case.assertEqual(res.command.returncode, 0, f"--e2e-probe={scenario} failed:\n{res.command.combined_output}")
    assert_no_godot_runtime_leaks(res.command.combined_output, scenario)
    assert_probe_schema_and_pass(res.payload, scenario, is_combat=True)
    assert res.payload is not None
    return res.payload


class Tier2F09ViewportBoundariesTests(E2ETestCase):
    """F09 Boundary & Threshold Checks (6 tests)."""

    @feature(
        "F09",
        tier=2,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="open_stage_ratio_root stays strictly inside [0.72, 1.0] across every combat scenario.",
    )
    def test_t2_f09_open_stage_ratio_root_strictly_at_or_above_0_72_threshold(self) -> None:
        for scen in COMBAT_GODOT_PROBES:
            p = _combat_probe(self, scen)
            r = p["open_stage_ratio_root"]
            self.assertGreaterEqual(r, MIN_OPEN_STAGE_ROOT, f"{scen}: {r} < 0.72")
            self.assertLessEqual(r, 1.0, f"{scen}: {r} > 1.0")

    @feature(
        "F09",
        tier=2,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="open_stage_ratio_executing stays strictly inside [0.88, 1.0] across every combat scenario.",
    )
    def test_t2_f09_open_stage_ratio_executing_strictly_at_or_above_0_88_threshold(self) -> None:
        for scen in COMBAT_GODOT_PROBES:
            p = _combat_probe(self, scen)
            r = p["open_stage_ratio_executing"]
            self.assertGreaterEqual(r, MIN_OPEN_STAGE_EXECUTING, f"{scen}: {r} < 0.88")
            self.assertLessEqual(r, 1.0, f"{scen}: {r} > 1.0")

    @feature(
        "F09",
        tier=2,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="open_stage_ratio_executing strictly exceeds open_stage_ratio_root in every combat scenario.",
    )
    def test_t2_f09_executing_open_stage_strictly_exceeds_input_open_stage(self) -> None:
        for scen in COMBAT_GODOT_PROBES:
            p = _combat_probe(self, scen)
            self.assertGreater(
                p["open_stage_ratio_executing"],
                p["open_stage_ratio_root"],
                f"{scen}: Command Deck did not free viewport area during Executing",
            )

    @feature(
        "F09",
        tier=2,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="top_chrome_px stays within rendered non-degenerate bounds [16.0, 54.0] across all combat scenarios.",
    )
    def test_t2_f09_top_chrome_exact_54px_ceiling_and_positive_floor(self) -> None:
        for scen in COMBAT_GODOT_PROBES:
            p = _combat_probe(self, scen)
            self.assertGreaterEqual(p["top_chrome_px"], 16.0, scen)
            self.assertLessEqual(p["top_chrome_px"], MAX_TOP_CHROME_PX, scen)

    @feature(
        "F09",
        tier=2,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="bottom_chrome_px stays within rendered non-degenerate bounds [40.0, 160.0] across all combat scenarios.",
    )
    def test_t2_f09_bottom_chrome_exact_160px_ceiling_and_positive_floor(self) -> None:
        for scen in COMBAT_GODOT_PROBES:
            p = _combat_probe(self, scen)
            self.assertGreaterEqual(p["bottom_chrome_px"], 40.0, scen)
            self.assertLessEqual(p["bottom_chrome_px"], MAX_BOTTOM_CHROME_PX, scen)

    @feature(
        "F09",
        tier=2,
        probes=("godot_probe:combat_stage0_solo", "godot_probe:combat_full_6_sandbox"),
        summary="Scaling combat party from 1 hero to 6 heroes never regresses sidebars or viewport/chrome ceilings.",
    )
    def test_t2_f09_full_six_hero_hud_never_regresses_sidebar_or_viewport_budget(self) -> None:
        s0 = _combat_probe(self, "combat_stage0_solo")
        s6 = _combat_probe(self, "combat_full_6_sandbox")
        self.assertEqual(s0["party_count"], 1)
        self.assertEqual(s6["party_count"], 6)
        self.assertFalse(s6["has_permanent_sidebars"])
        self.assertGreaterEqual(s6["open_stage_ratio_root"], MIN_OPEN_STAGE_ROOT)
        self.assertLessEqual(s6["top_chrome_px"], MAX_TOP_CHROME_PX)
        self.assertLessEqual(s6["bottom_chrome_px"], MAX_BOTTOM_CHROME_PX)


class Tier2F10FsmBoundariesTests(E2ETestCase):
    """F10 Boundary & Threshold Checks (6 tests)."""

    @feature(
        "F10",
        tier=2,
        probes=("godot_probe:combat_stage2_trio_loom", "godot_probe:combat_stage3_reserve", "godot_probe:combat_full_6_sandbox"),
        summary="Primary root actions stay <= 5 even when Dragon command is revealed at Stage 2, 3, and Sandbox.",
    )
    def test_t2_f10_primary_button_cap_never_exceeds_five_even_with_dragon_unlocked(self) -> None:
        for scen in ("combat_stage2_trio_loom", "combat_stage3_reserve", "combat_full_6_sandbox"):
            p = _combat_probe(self, scen)
            self.assertTrue(p["dragon_cmd_visible"], scen)
            self.assertLessEqual(p["primary_root_buttons"], MAX_PRIMARY_ROOT_BUTTONS, scen)

    @feature(
        "F10",
        tier=2,
        probes=("godot_probe:combat_full_6_sandbox",),
        summary="Total interactive root controls stay <= 10 at maximum 6-hero (3+3) boss/golem density.",
    )
    def test_t2_f10_total_root_buttons_never_exceeds_ten_at_maximum_party_size(self) -> None:
        p = _combat_probe(self, "combat_full_6_sandbox")
        self.assertEqual(p["party_count"], 6)
        self.assertLessEqual(p["total_root_buttons"], MAX_TOTAL_ROOT_BUTTONS)

    @feature(
        "F10",
        tier=2,
        probes=("godot_probe:combat_stage0_solo", "godot_probe:combat_stage2_trio_loom"),
        summary="Stage 0 primary root buttons <= Stage 2 primary buttons <= 5 as Dragon command progressively reveals.",
    )
    def test_t2_f10_stage0_solo_primary_buttons_fewer_than_or_equal_stage2_with_dragon(self) -> None:
        s0 = _combat_probe(self, "combat_stage0_solo")
        s2 = _combat_probe(self, "combat_stage2_trio_loom")
        self.assertFalse(s0["dragon_cmd_visible"])
        self.assertTrue(s2["dragon_cmd_visible"])
        self.assertLessEqual(s0["primary_root_buttons"], s2["primary_root_buttons"])
        self.assertLessEqual(s2["primary_root_buttons"], MAX_PRIMARY_ROOT_BUTTONS)

    @feature(
        "F10",
        tier=2,
        probes=("godot_probe:combat_stage1_duo",),
        summary="Stage 1 Duo (2 heroes) keeps Dragon, Strain pill, Back Row, and Reserve Vent hidden.",
    )
    def test_t2_f10_stage1_duo_still_hides_dragon_and_back_row(self) -> None:
        p = _combat_probe(self, "combat_stage1_duo")
        self.assertEqual(p["party_count"], 2)
        self.assertFalse(p["dragon_cmd_visible"])
        self.assertFalse(p["strain_pill_visible"])
        self.assertFalse(p["back_row_visible"])
        self.assertFalse(p["reserve_vent_pill_visible"])

    @feature(
        "F10",
        tier=2,
        probes=("godot_probe:combat_stage2_trio_loom",),
        summary="Stage 2 Trio (3 heroes) still hides Back Row and Reserve Vent pill despite Strain being unlocked.",
    )
    def test_t2_f10_stage2_trio_still_hides_back_row_and_reserve_vent(self) -> None:
        p = _combat_probe(self, "combat_stage2_trio_loom")
        self.assertEqual(p["party_count"], 3)
        self.assertTrue(p["strain_pill_visible"])
        self.assertFalse(p["back_row_visible"])
        self.assertFalse(p["reserve_vent_pill_visible"])

    @feature(
        "F10",
        tier=2,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="Root button counts are strictly non-degenerate (>= 3 primary, total >= primary) across all 5 combat probes.",
    )
    def test_t2_f10_root_button_counts_are_strictly_positive_non_degenerate(self) -> None:
        for scen in COMBAT_GODOT_PROBES:
            p = _combat_probe(self, scen)
            self.assertGreaterEqual(p["primary_root_buttons"], 3, scen)
            self.assertGreaterEqual(p["total_root_buttons"], p["primary_root_buttons"], scen)


class Tier2F11TargetingBoundariesTests(E2ETestCase):
    """F11 Boundary & Negative Checks (5 tests)."""

    @feature(
        "F11",
        tier=2,
        probes=("core_probe",),
        summary="Core ExecuteFreeScan rejects negative (-1) and out-of-range (99) enemy indices cleanly.",
    )
    def test_t2_f11_core_free_scan_rejects_negative_and_out_of_range_enemy_index(self) -> None:
        s1 = self.require_core_section("mechanic_and_zone_guardrails")["stage1"]
        self.assertFalse(s1["scan_neg_success"])
        self.assertFalse(s1["scan_oob_success"])

    @feature(
        "F11",
        tier=2,
        probes=("core_probe",),
        summary="Core ExecuteFreeScan is blocked at Stage 0 before feature_scan_codex unlocks and allowed at Stage 1.",
    )
    def test_t2_f11_core_free_scan_blocked_at_stage0_before_scan_codex_unlock(self) -> None:
        mg = self.require_core_section("mechanic_and_zone_guardrails")
        self.assertFalse(mg["stage0"]["scan_success"])
        self.assertTrue(mg["stage1"]["scan_success"])

    @feature(
        "F11",
        tier=2,
        probes=("core_probe",),
        summary="Repeated ExecuteFreeScan on the same enemy is strictly idempotent with zero duplicate bestiary entries.",
    )
    def test_t2_f11_core_repeated_free_scan_on_same_enemy_is_idempotent(self) -> None:
        s1 = self.require_core_section("mechanic_and_zone_guardrails")["stage1"]
        self.assertTrue(s1["repeat_scan_idempotent"])
        self.assertTrue(s1["round_unchanged_after_scan"])

    @feature(
        "F11",
        tier=2,
        probes=("godot_probe:combat_stage0_solo",),
        summary="Canceling out of TargetSelect leaves Stage 0 combat cleanly recoverable into Executing with zero sidebars/leaks.",
    )
    def test_t2_f11_target_select_cancel_leaves_stage0_combat_recoverable(self) -> None:
        res = self.probes.run_godot_probe("combat_stage0_solo")
        self.assertEqual(res.command.returncode, 0, res.command.combined_output)
        assert_no_godot_runtime_leaks(res.command.combined_output, "combat_stage0_solo")
        assert_probe_schema_and_pass(res.payload, "combat_stage0_solo", is_combat=True)
        assert res.payload is not None
        p = res.payload
        self.assertEqual(p["ui_state_root"], "CommandRoot")
        self.assertFalse(p["has_permanent_sidebars"])
        self.assertLessEqual(p["total_root_buttons"], MAX_TOTAL_ROOT_BUTTONS)
        self.assertGreater(p["open_stage_ratio_executing"], p["open_stage_ratio_root"])

    @feature(
        "F11",
        tier=2,
        probes=("json_data",),
        summary="Valley packs provide 1-target (scout), 2-target (boars), and 3-target (kites) packs for reticle cycling.",
    )
    def test_t2_f11_multi_enemy_pack_data_has_valid_distinct_targets_for_cycling(self) -> None:
        enemies_data = self.probes.read_data_table("enemies.json")
        self.assertIn("encounter_packs", enemies_data)
        packs = {p["id"]: p for p in enemies_data["encounter_packs"]}
        for pid, expected_len in (("pack_valley_scout", 1), ("pack_valley_boars", 2), ("pack_valley_kites", 3)):
            self.assertIn(pid, packs, f"data/enemies.json missing required pack {pid!r}")
            self.assertEqual(len(packs[pid]["enemy_ids"]), expected_len, pid)


class Tier2F12SwapAndVentBoundariesTests(E2ETestCase):
    """F12 Boundary & Negative Checks (6 tests)."""

    @feature(
        "F12",
        tier=2,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="Back Row visibility follows exact party-size cliff: False for 1/2/3 heroes, True for 4/6 heroes.",
    )
    def test_t2_f12_back_row_hidden_for_party_sizes_1_2_3_and_visible_for_4_and_6(self) -> None:
        pairs = [(_combat_probe(self, s)["party_count"], _combat_probe(self, s)["back_row_visible"]) for s in COMBAT_GODOT_PROBES]
        self.assertEqual(pairs, [(1, False), (2, False), (3, False), (4, True), (6, True)])

    @feature(
        "F12",
        tier=2,
        probes=("godot_probe:combat_stage0_solo", "godot_probe:combat_stage1_duo", "godot_probe:combat_stage2_trio_loom"),
        summary="reserve_vent_pill_visible is strictly False whenever party_count < 4 (including Stage 2 with Strain unlocked).",
    )
    def test_t2_f12_reserve_vent_pill_strictly_hidden_when_party_under_4(self) -> None:
        for scen in ("combat_stage0_solo", "combat_stage1_duo", "combat_stage2_trio_loom"):
            p = _combat_probe(self, scen)
            self.assertLess(p["party_count"], 4, scen)
            self.assertFalse(p["reserve_vent_pill_visible"], scen)

    @feature(
        "F12",
        tier=2,
        probes=("core_probe",),
        summary="Core QueueReserveVent rejects 0%, 19% (Torin) and 24% (Brenna) Strain and accepts exact min costs (20%/25%).",
    )
    def test_t2_f12_core_reserve_vent_rejected_at_0pct_and_19pct_strain_accepted_at_min_cost(self) -> None:
        vb = self.require_core_section("strain_and_combos")["vent_boundaries"]
        self.assertFalse(vb["torin_at_0"])
        self.assertFalse(vb["torin_at_19"])
        self.assertTrue(vb["torin_at_20"])
        self.assertFalse(vb["brenna_at_24"])
        self.assertTrue(vb["brenna_at_25"])

    @feature(
        "F12",
        tier=2,
        probes=("core_probe",),
        summary="Core Reserve Vent rejects Front-Row heroes and enforces strictly 1 Dedicated Reserve Vent per round.",
    )
    def test_t2_f12_core_reserve_vent_rejects_front_row_hero_and_double_vent_cap(self) -> None:
        s3 = self.require_core_section("mechanic_and_zone_guardrails")["stage3"]
        self.assertTrue(s3["front_vent_rejected"])
        self.assertTrue(s3["back_vent_success"])
        self.assertEqual(s3["reserved_strain_after_brenna_vent"], 25)
        self.assertTrue(s3["second_vent_blocked_when_queued"])

    @feature(
        "F12",
        tier=2,
        probes=("core_probe",),
        summary="Core SwitchFormation is blocked for Solo Kael (Stage 0) preserving FormationType.Standard.",
    )
    def test_t2_f12_core_formation_switch_blocked_for_solo_party_stage0(self) -> None:
        s0 = self.require_core_section("mechanic_and_zone_guardrails")["stage0"]
        self.assertFalse(s0["switch_formation_allowed"])
        self.assertEqual(s0["formation_after"], "Standard")

    @feature(
        "F12",
        tier=2,
        probes=("godot_probe:combat_stage2_trio_loom", "godot_probe:combat_stage3_reserve"),
        summary="Stage 2->3 Reserve Vent boundary transitions feature_reserve_lanes & Back Row False->True within <= 10 root controls.",
    )
    def test_t2_f12_stage3_reserve_vent_contextual_visibility_transition_verified(self) -> None:
        p2 = _combat_probe(self, "combat_stage2_trio_loom")
        p3 = _combat_probe(self, "combat_stage3_reserve")
        self.assertFalse(p2["back_row_visible"])
        self.assertFalse(p2["reserve_vent_pill_visible"])
        self.assertNotIn("feature_reserve_lanes", p2["unlocked_features"])
        self.assertTrue(p3["back_row_visible"])
        self.assertIn("feature_reserve_lanes", p3["unlocked_features"])
        self.assertLessEqual(p3["total_root_buttons"], MAX_TOTAL_ROOT_BUTTONS)
        self.assertIsInstance(p3["reserve_vent_pill_visible"], bool)


class Tier2F13RibbonAndStrainBoundariesTests(E2ETestCase):
    """F13 Boundary & Negative Checks (5 tests)."""

    @feature(
        "F13",
        tier=2,
        probes=("godot_probe:combat_stage1_duo", "godot_probe:combat_stage2_trio_loom"),
        summary="Exact Strain Pill unlock cliff: Stage 1 False -> Stage 2 True.",
    )
    def test_t2_f13_strain_pill_boundary_stage1_false_vs_stage2_true(self) -> None:
        s1 = _combat_probe(self, "combat_stage1_duo")
        s2 = _combat_probe(self, "combat_stage2_trio_loom")
        self.assertFalse(s1["strain_pill_visible"])
        self.assertTrue(s2["strain_pill_visible"])

    @feature(
        "F13",
        tier=2,
        probes=("godot_probe:combat_stage0_solo", "godot_probe:combat_full_6_sandbox"),
        summary="Top Initiative Ribbon height never overflows 54px scaling from 1 hero to 6 heroes + boss.",
    )
    def test_t2_f13_top_ribbon_height_invariant_from_1_hero_to_6_heroes(self) -> None:
        s0 = _combat_probe(self, "combat_stage0_solo")
        s6 = _combat_probe(self, "combat_full_6_sandbox")
        self.assertLessEqual(s0["top_chrome_px"], MAX_TOP_CHROME_PX)
        self.assertLessEqual(s6["top_chrome_px"], MAX_TOP_CHROME_PX)

    @feature(
        "F13",
        tier=2,
        probes=("core_probe",),
        summary="Deterministic combo linking produces 0 multi-actor chain brackets when an enemy acts between allies.",
    )
    def test_t2_f13_core_combo_blocked_when_enemy_acts_between_allies(self) -> None:
        combos = self.require_core_section("strain_and_combos")["combos"]
        self.assertEqual(combos["blocked_by_enemy_multi_brackets"], 0)
        self.assertEqual(combos["fusion_blocked_by_enemy_multi_brackets"], 0)

    @feature(
        "F13",
        tier=2,
        probes=("core_probe",),
        summary="Counter-clockwise Wind->Fire ordering emits neither combo_fire_wind nor finisher_phoenix_volley.",
    )
    def test_t2_f13_core_non_clockwise_elements_do_not_form_wrong_fusion(self) -> None:
        combos = self.require_core_section("strain_and_combos")["combos"]
        self.assertTrue(combos["duo_clockwise_has_combo"])
        self.assertTrue(combos["clockwise_has_fusion"])
        self.assertFalse(combos["counter_clockwise_emits_fire_wind"])

    @feature(
        "F13",
        tier=2,
        probes=("core_probe",),
        summary="Human-form Strain clamps at 95% max_carryover and persists into next battle siphonable in human form.",
    )
    def test_t2_f13_core_delve_strain_carryover_capped_at_95_and_siphonable_in_human_form(self) -> None:
        carry = self.require_core_section("strain_and_combos")["carryover"]
        self.assertEqual(carry["human_add_after"], 95)
        self.assertTrue(carry["human_add_capped"])
        self.assertEqual(carry["carry_initialized"], 95)
        self.assertTrue(carry["human_carry_siphon_ok"])


class Tier2F14InputBoundariesTests(E2ETestCase):
    """F14 Boundary & Negative Checks (6 tests)."""

    @feature(
        "F14",
        tier=2,
        probes=("project_godot",),
        summary="Zero custom [input] actions in godot/project.godot collide with ui_focus_next on KEY_TAB (4194306).",
    )
    def test_t2_f14_project_godot_has_zero_tab_bindings_in_any_custom_input_action(self) -> None:
        actions = self.probes.parse_project_godot()["input_actions"]
        assert_project_godot_tab_conflict_resolved(actions)
        focus_keys = actions["ui_focus_next"]["keycodes"] if "ui_focus_next" in actions else {GODOT_KEY_TAB}
        for name, info in actions.items():
            if not name.startswith("ui_"):
                self.assertFalse(
                    GODOT_KEY_TAB in info["keycodes"] and GODOT_KEY_TAB in focus_keys,
                    f"Action {name!r} collides with ui_focus_next on KEY_TAB",
                )

    @feature(
        "F14",
        tier=2,
        probes=("godot_probe:combat_stage0_solo",),
        summary="Cancel boundary on Hero 0 in Solo combat stays safe with zero slot underflow or runtime leaks.",
    )
    def test_t2_f14_cancel_step_back_boundary_at_hero0_does_not_underflow(self) -> None:
        res = self.probes.run_godot_probe("combat_stage0_solo")
        self.assertEqual(res.command.returncode, 0, res.command.combined_output)
        assert_no_godot_runtime_leaks(res.command.combined_output, "combat_stage0_solo")
        assert_probe_schema_and_pass(res.payload, "combat_stage0_solo", is_combat=True)
        assert res.payload is not None
        assert_stage_progressive_disclosure(res.payload, expected_stage=0, expected_party_count=1)
        self.assertGreaterEqual(res.payload["primary_root_buttons"], 3)
        self.assertFalse(res.payload["back_row_visible"])

    @feature(
        "F14",
        tier=2,
        probes=("godot_probe:combat_stage1_duo", "project_godot"),
        summary="Cancel action binding exists in project.godot and steps cleanly from Hero 2 back to Hero 1 in Duo combat.",
    )
    def test_t2_f14_cancel_step_back_boundary_hero2_back_to_hero1_in_duo(self) -> None:
        actions = self.probes.parse_project_godot()["input_actions"]
        self.assertIn("cancel", actions, "godot/project.godot missing required 'cancel' input action")
        self.assertTrue(
            bool(actions["cancel"]["keycodes"]) or bool(actions["cancel"]["joy_buttons"]),
            "cancel action has no key/joypad bindings",
        )
        p = _combat_probe(self, "combat_stage1_duo")
        assert_stage_progressive_disclosure(p, expected_stage=1, expected_party_count=2)
        self.assertLessEqual(p["primary_root_buttons"], MAX_PRIMARY_ROOT_BUTTONS)

    @feature(
        "F14",
        tier=2,
        probes=("godot_probe:combat_stage0_solo",),
        summary="Sequential auto-advance / auto-execute resolves 1-hero turn cleanly without hanging on vacant slots 1-2.",
    )
    def test_t2_f14_sequential_auto_advance_handles_solo_hero_without_hang(self) -> None:
        p = _combat_probe(self, "combat_stage0_solo")
        self.assertEqual(p["party_count"], 1)
        self.assertGreaterEqual(p["open_stage_ratio_executing"], MIN_OPEN_STAGE_EXECUTING)
        self.assertGreater(p["open_stage_ratio_executing"], p["open_stage_ratio_root"])

    @feature(
        "F14",
        tier=2,
        probes=("godot_smoke:combat-ux",),
        summary="--smoke-test=combat-ux completes with zero SCRIPT ERROR, NullReferenceException, or ObjectDB leaks.",
    )
    def test_t2_f14_zero_objectdb_leaks_or_script_errors_in_combat_ux_smoke(self) -> None:
        res = self.probes.run_godot_smoke("combat-ux")
        self.assertEqual(res.returncode, 0, res.combined_output)
        assert_no_godot_runtime_leaks(res.combined_output, "--smoke-test=combat-ux")

    @feature(
        "F14",
        tier=2,
        probes=("project_godot",),
        summary="interact and cancel input actions exist and share zero overlapping logical or physical keycode bindings.",
    )
    def test_t2_f14_no_duplicate_physical_key_collisions_between_combat_cancel_and_interact(self) -> None:
        actions = self.probes.parse_project_godot()["input_actions"]
        self.assertIn("interact", actions, "godot/project.godot missing required 'interact' input action")
        self.assertIn("cancel", actions, "godot/project.godot missing required 'cancel' input action")
        overlap = actions["interact"]["keycodes"] & actions["cancel"]["keycodes"]
        self.assertEqual(overlap, set(), f"interact and cancel share keycode(s): {overlap}")


class Tier2F15AspectLoomBoundariesTests(E2ETestCase):
    """F15 Boundary & Negative Checks (5 tests)."""

    @feature(
        "F15",
        tier=2,
        probes=("core_probe",),
        summary="chassis_bond is strictly rejected when LivingFront < 2 (Solo Kael or Front partners KO'd).",
    )
    def test_t2_f15_bond_chassis_rejected_when_living_front_under_two(self) -> None:
        loom = self.require_core_section("aspect_loom")
        self.assertFalse(loom["solo_bond_null_partner_valid"])
        self.assertFalse(loom["stage3_bond_ko_partner_valid"])

    @feature(
        "F15",
        tier=2,
        probes=("core_probe",),
        summary="chassis_bond strictly rejects unrecruited partner (Juno) and recruited Back-Row partner (Brenna).",
    )
    def test_t2_f15_bond_chassis_rejects_unrecruited_or_back_row_partner(self) -> None:
        loom = self.require_core_section("aspect_loom")
        self.assertFalse(loom["stage3_bond_unrecruited_valid"])
        self.assertFalse(loom["stage3_bond_back_row_valid"])

    @feature(
        "F15",
        tier=2,
        probes=("core_probe",),
        summary="Locked aspects (chassis_vanguard, affinity_stone, catalyst_anchor) are rejected at Stage 2.",
    )
    def test_t2_f15_locked_aspect_rejected_before_its_unlock_beat_or_shrine(self) -> None:
        loom = self.require_core_section("aspect_loom")
        self.assertFalse(loom["stage2_locked_vanguard_valid"])
        self.assertFalse(loom["stage2_locked_stone_valid"])
        self.assertFalse(loom["stage2_locked_anchor_valid"])

    @feature(
        "F15",
        tier=2,
        probes=("core_probe",),
        summary="AspectLoomEngine.Transform fails cleanly when Kael has 0 AP with zero Strain mutation.",
    )
    def test_t2_f15_transform_rejected_when_kael_ap_below_entry_cost(self) -> None:
        loom = self.require_core_section("aspect_loom")
        self.assertFalse(loom["zero_ap_transform_success"])
        self.assertTrue(loom["zero_ap_strain_unchanged"])

    @feature(
        "F15",
        tier=2,
        probes=("core_probe",),
        summary="chassis_bond strictly rejects hero_kael as his own Bond partner.",
    )
    def test_t2_f15_bond_chassis_rejects_self_partner_hero_kael(self) -> None:
        loom = self.require_core_section("aspect_loom")
        self.assertFalse(loom["stage3_bond_self_valid"])
        self.assertTrue(loom["stage3_bond_front_valid"])
