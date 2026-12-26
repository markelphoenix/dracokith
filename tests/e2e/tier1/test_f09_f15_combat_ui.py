"""Tier 1 Feature Coverage (Happy Path): F09-F15 Combat UI, 3D Targeting, Ergonomics & Aspect Loom (39 tests)."""

from __future__ import annotations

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
    assert_stage_progressive_disclosure,
)
from tests.e2e.contracts import (
    CANONICAL_COMPANION_IDS,
    COMBAT_GODOT_PROBES,
    MAX_BOTTOM_CHROME_PX,
    MAX_PRIMARY_ROOT_BUTTONS,
    MAX_TOP_CHROME_PX,
    MAX_TOTAL_ROOT_BUTTONS,
    MIN_OPEN_STAGE_EXECUTING,
    MIN_OPEN_STAGE_ROOT,
)
from tests.e2e.harness import E2ETestCase
from tests.e2e.registry import feature


def _require_probe_payload(case: E2ETestCase, scenario: str, *, is_combat: bool = True) -> dict[str, Any]:
    res = case.probes.run_godot_probe(scenario)
    case.assertEqual(res.command.returncode, 0, f"--e2e-probe={scenario} failed:\n{res.command.combined_output}")
    assert_no_godot_runtime_leaks(res.command.combined_output, scenario)
    assert_probe_schema_and_pass(res.payload, scenario, is_combat=is_combat)
    assert res.payload is not None
    return res.payload


class Tier1F09OpenStageDeclutterTests(E2ETestCase):
    """F09: Open-Stage Viewport Budget & Visual Declutter (6 tests)."""

    @feature(
        "F09",
        tier=1,
        probes=("godot_probe:combat_stage0_solo",),
        summary="CommandRoot open-stage ratio meets >= 0.72 in Stage 0 Solo Kael combat.",
    )
    def test_t1_f09_command_root_open_stage_meets_72pct_in_solo_combat(self) -> None:
        p = _require_probe_payload(self, "combat_stage0_solo")
        self.assertGreaterEqual(p["open_stage_ratio_root"], MIN_OPEN_STAGE_ROOT)
        self.assertLessEqual(1.0 - p["open_stage_ratio_root"], 0.28 + 1e-6)

    @feature(
        "F09",
        tier=1,
        probes=("godot_probe:combat_full_6_sandbox",),
        summary="CommandRoot open-stage ratio meets >= 0.72 even at full 6-hero (3+3) sandbox density.",
    )
    def test_t1_f09_command_root_open_stage_meets_72pct_in_full_6_sandbox(self) -> None:
        p = _require_probe_payload(self, "combat_full_6_sandbox")
        self.assertEqual(p["party_count"], 6)
        self.assertGreaterEqual(p["open_stage_ratio_root"], MIN_OPEN_STAGE_ROOT)

    @feature(
        "F09",
        tier=1,
        probes=("godot_probe:combat_stage0_solo", "godot_probe:combat_stage3_reserve", "godot_probe:combat_full_6_sandbox"),
        summary="Executing open-stage ratio meets >= 0.88 across Solo, Reserve, and 6-Hero Sandbox.",
    )
    def test_t1_f09_executing_open_stage_meets_88pct_across_stages(self) -> None:
        for scen in ("combat_stage0_solo", "combat_stage3_reserve", "combat_full_6_sandbox"):
            p = _require_probe_payload(self, scen)
            self.assertGreaterEqual(p["open_stage_ratio_executing"], MIN_OPEN_STAGE_EXECUTING, scen)

    @feature(
        "F09",
        tier=1,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="Zero permanent enemy/log sidebars exist across all 5 combat scenarios.",
    )
    def test_t1_f09_zero_permanent_sidebars_in_all_combat_stages(self) -> None:
        for scen in COMBAT_GODOT_PROBES:
            p = _require_probe_payload(self, scen)
            self.assertFalse(p["has_permanent_sidebars"], f"{scen} reported permanent sidebars")

    @feature(
        "F09",
        tier=1,
        probes=("godot_probe:combat_stage0_solo", "godot_probe:combat_stage3_reserve", "godot_probe:combat_full_6_sandbox"),
        summary="Top chrome height <= 54px and bottom chrome height <= 160px across Solo, Reserve, and Sandbox.",
    )
    def test_t1_f09_top_and_bottom_chrome_heights_within_pixel_budgets(self) -> None:
        for scen in ("combat_stage0_solo", "combat_stage3_reserve", "combat_full_6_sandbox"):
            p = _require_probe_payload(self, scen)
            self.assertGreater(p["top_chrome_px"], 0.0, scen)
            self.assertLessEqual(p["top_chrome_px"], MAX_TOP_CHROME_PX, scen)
            self.assertGreater(p["bottom_chrome_px"], 0.0, scen)
            self.assertLessEqual(p["bottom_chrome_px"], MAX_BOTTOM_CHROME_PX, scen)

    @feature(
        "F09",
        tier=1,
        probes=("godot_smoke:combat-ux",),
        summary="Headless --smoke-test=combat-ux suite passes visual declutter checks with exit code 0.",
    )
    def test_t1_f09_combat_ux_smoke_suite_passes_declutter_checks(self) -> None:
        res = self.probes.run_godot_smoke("combat-ux")
        self.assertEqual(res.returncode, 0, f"--smoke-test=combat-ux failed:\n{res.combined_output}")
        self.assertIn("[SMOKE TEST PASS] Suite 'combat-ux'", res.combined_output)
        assert_no_godot_runtime_leaks(res.combined_output, "--smoke-test=combat-ux")


class Tier1F10SixStateFsmTests(E2ETestCase):
    """F10: 6-State Progressive Disclosure Combat FSM & Compact Root Command Menu (6 tests)."""

    @feature(
        "F10",
        tier=1,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="Every combat scenario opens in CommandRoot FSM state and passes cleanly.",
    )
    def test_t1_f10_battle_starts_in_command_root_fsm_state(self) -> None:
        for scen in COMBAT_GODOT_PROBES:
            p = _require_probe_payload(self, scen)
            self.assertEqual(p["ui_state_root"], "CommandRoot", scen)
            self.assertTrue(p["passed"], scen)

    @feature(
        "F10",
        tier=1,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="Primary root action buttons stay within [1..5] across Stages 0, 1, 2, 3, and Sandbox.",
    )
    def test_t1_f10_primary_root_buttons_within_five_cap_across_all_stages(self) -> None:
        for scen in COMBAT_GODOT_PROBES:
            p = _require_probe_payload(self, scen)
            self.assertGreaterEqual(p["primary_root_buttons"], 1, scen)
            self.assertLessEqual(p["primary_root_buttons"], MAX_PRIMARY_ROOT_BUTTONS, scen)

    @feature(
        "F10",
        tier=1,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="Total interactive root controls stay within [primary..10] across all 5 combat scenarios.",
    )
    def test_t1_f10_total_root_interactive_controls_within_ten_cap(self) -> None:
        for scen in COMBAT_GODOT_PROBES:
            p = _require_probe_payload(self, scen)
            self.assertGreaterEqual(p["total_root_buttons"], p["primary_root_buttons"], scen)
            self.assertLessEqual(p["total_root_buttons"], MAX_TOTAL_ROOT_BUTTONS, scen)

    @feature(
        "F10",
        tier=1,
        probes=("godot_probe:combat_stage0_solo",),
        summary="Stage 0 Solo Kael hides Dragon, Strain pill, Back Row, and Reserve Vent prematurely.",
    )
    def test_t1_f10_stage0_hides_dragon_strain_and_back_row_prematurely(self) -> None:
        p = _require_probe_payload(self, "combat_stage0_solo")
        self.assertFalse(p["dragon_cmd_visible"])
        self.assertFalse(p["strain_pill_visible"])
        self.assertFalse(p["back_row_visible"])
        self.assertFalse(p["reserve_vent_pill_visible"])

    @feature(
        "F10",
        tier=1,
        probes=("godot_probe:combat_stage2_trio_loom",),
        summary="Stage 2 reveals Dragon command & Strain pill while keeping Back Row hidden and buttons <= 5.",
    )
    def test_t1_f10_stage2_reveals_dragon_cmd_while_keeping_back_row_hidden(self) -> None:
        p = _require_probe_payload(self, "combat_stage2_trio_loom")
        self.assertEqual(p["party_count"], 3)
        self.assertTrue(p["dragon_cmd_visible"])
        self.assertTrue(p["strain_pill_visible"])
        self.assertFalse(p["back_row_visible"])
        self.assertLessEqual(p["primary_root_buttons"], MAX_PRIMARY_ROOT_BUTTONS)

    @feature(
        "F10",
        tier=1,
        probes=("godot_probe:combat_stage0_solo",),
        summary="Stage 0 Attack -> TargetSelect -> Confirm -> Executing cycle resolves 1-hero combat cleanly.",
    )
    def test_t1_f10_stage0_attack_to_target_select_confirm_resolves_cleanly(self) -> None:
        p = _require_probe_payload(self, "combat_stage0_solo")
        assert_stage_progressive_disclosure(p, expected_stage=0, expected_party_count=1)
        self.assertEqual(p["ui_state_root"], "CommandRoot")
        self.assertGreater(p["open_stage_ratio_executing"], p["open_stage_ratio_root"])
        self.assertGreaterEqual(p["open_stage_ratio_executing"], MIN_OPEN_STAGE_EXECUTING)


class Tier1F11TargetingAndQuickInspectTests(E2ETestCase):
    """F11: Direct On-Stage 3D Target Reticle, Raycast Picking & Free QuickInspect (5 tests)."""

    @feature(
        "F11",
        tier=1,
        probes=("godot_probe:combat_stage0_solo",),
        summary="Stage 0 post-action TargetSelect flow completes cleanly without pre-action Foe:/Ally: button clutter.",
    )
    def test_t1_f11_stage0_target_select_flow_completes_without_preaction_foe_buttons(self) -> None:
        p = _require_probe_payload(self, "combat_stage0_solo")
        self.assertTrue(p["passed"])
        self.assertLessEqual(p["total_root_buttons"], MAX_TOTAL_ROOT_BUTTONS)
        self.assertFalse(p["has_permanent_sidebars"])

    @feature(
        "F11",
        tier=1,
        probes=("godot_probe:combat_stage1_duo",),
        summary="Stage 1 Duo combat unlocks feature_scan_codex and verifies live QuickInspect (Free Scan) popover.",
    )
    def test_t1_f11_stage1_duo_free_scan_quick_inspect_succeeds(self) -> None:
        p = _require_probe_payload(self, "combat_stage1_duo")
        self.assertEqual(p["party_count"], 2)
        self.assertEqual(p["stage_index"], 1)
        self.assertIn("feature_scan_codex", p["unlocked_features"])
        self.assertTrue(p["passed"])

    @feature(
        "F11",
        tier=1,
        probes=("core_probe",),
        summary="Core CombatEngine.ExecuteFreeScan populates ScannedEnemyIds at Stage 1+ with 0 turn cost.",
    )
    def test_t1_f11_core_free_scan_populates_bestiary_and_enemy_metadata(self) -> None:
        s1 = self.require_core_section("mechanic_and_zone_guardrails")["stage1"]
        self.assertTrue(s1["scan_success"])
        self.assertTrue(s1["round_unchanged_after_scan"])
        self.assertTrue(s1["scanned_enemy_recorded"])

    @feature(
        "F11",
        tier=1,
        probes=("json_data",),
        summary="All enemies in data/enemies.json expose QuickInspect metadata fields (affinities, pips, barrier, disrupt, runes).",
    )
    def test_t1_f11_enemies_data_exposes_quick_inspect_metadata_fields(self) -> None:
        enemies = self.probes.read_data_table("enemies.json")["enemies"]
        self.assertGreaterEqual(len(enemies), 9)
        required_keys = (
            "element_affinities",
            "phase_pips",
            "flat_barrier_by_phase",
            "disrupt_threshold",
            "azure_rune_skill_ids",
        )
        for enemy in enemies:
            for k in required_keys:
                self.assertIn(k, enemy, f"Enemy {enemy.get('id')} missing QuickInspect key '{k}'")

    @feature(
        "F11",
        tier=1,
        probes=("godot_probe:combat_full_6_sandbox", "godot_smoke:combat-ux"),
        summary="Full 6-hero boss/golem combat reticle and QuickInspect smoke suite pass with zero permanent sidebars.",
    )
    def test_t1_f11_sandbox_boss_combat_reticle_and_inspect_pass_smoke(self) -> None:
        p = _require_probe_payload(self, "combat_full_6_sandbox")
        smoke = self.probes.run_godot_smoke("combat-ux")
        self.assertEqual(smoke.returncode, 0, smoke.combined_output)
        self.assertIn("[SMOKE TEST PASS] Suite 'combat-ux'", smoke.combined_output)
        assert_no_godot_runtime_leaks(smoke.combined_output, "--smoke-test=combat-ux")
        self.assertFalse(p["has_permanent_sidebars"])
        self.assertTrue(p["passed"])


class Tier1F12InlineSwapVentAndTacticsTests(E2ETestCase):
    """F12: Inline BoF IV Row Swapping, Contextual Reserve Vent Pill & Unified Tactics Drawer (6 tests)."""

    @feature(
        "F12",
        tier=1,
        probes=("godot_probe:combat_stage3_reserve",),
        summary="Stage 3 (4th hero Brenna) reveals Back-Row mini-chips and unlocks feature_reserve_lanes.",
    )
    def test_t1_f12_stage3_fourth_hero_reveals_back_row_mini_chips(self) -> None:
        p = _require_probe_payload(self, "combat_stage3_reserve")
        self.assertEqual(p["party_count"], 4)
        self.assertEqual(p["stage_index"], 3)
        self.assertTrue(p["back_row_visible"])
        self.assertIn("feature_reserve_lanes", p["unlocked_features"])

    @feature(
        "F12",
        tier=1,
        probes=("godot_probe:combat_stage3_reserve",),
        summary="Stage 3 inline 0-cost Row Swap and contextual Reserve Vent pill pass within <= 10 root controls.",
    )
    def test_t1_f12_stage3_inline_row_swap_and_contextual_vent_pill_pass(self) -> None:
        res = self.probes.run_godot_probe("combat_stage3_reserve")
        self.assertEqual(res.command.returncode, 0, res.command.combined_output)
        assert_no_godot_runtime_leaks(res.command.combined_output, "combat_stage3_reserve")
        assert_probe_schema_and_pass(res.payload, "combat_stage3_reserve", is_combat=True)
        assert res.payload is not None
        assert_stage_progressive_disclosure(res.payload, expected_stage=3, expected_party_count=4)
        self.assertLessEqual(res.payload["total_root_buttons"], MAX_TOTAL_ROOT_BUTTONS)
        assert_bool(res.payload["reserve_vent_pill_visible"], "combat_stage3_reserve.reserve_vent_pill_visible")

    @feature(
        "F12",
        tier=1,
        probes=("godot_probe:combat_stage2_trio_loom",),
        summary="Stage 2 unlocks Formations inside Tactics without bloating root controls or exposing Back Row.",
    )
    def test_t1_f12_stage2_unlocks_formations_inside_tactics_without_root_bloat(self) -> None:
        p = _require_probe_payload(self, "combat_stage2_trio_loom")
        self.assertIn("feature_formations", p["unlocked_features"])
        self.assertLessEqual(p["primary_root_buttons"], MAX_PRIMARY_ROOT_BUTTONS)
        self.assertLessEqual(p["total_root_buttons"], MAX_TOTAL_ROOT_BUTTONS)
        self.assertFalse(p["back_row_visible"])

    @feature(
        "F12",
        tier=1,
        probes=("godot_probe:combat_full_6_sandbox",),
        summary="Sandbox tucks Golem drill controls and on-demand log inside Tactics while honoring <= 5 / <= 10 caps.",
    )
    def test_t1_f12_sandbox_tucks_golem_drill_and_log_into_tactics_drawer(self) -> None:
        p = _require_probe_payload(self, "combat_full_6_sandbox")
        self.assertTrue(p["passed"])
        self.assertLessEqual(p["primary_root_buttons"], MAX_PRIMARY_ROOT_BUTTONS)
        self.assertLessEqual(p["total_root_buttons"], MAX_TOTAL_ROOT_BUTTONS)
        self.assertFalse(p["has_permanent_sidebars"])

    @feature(
        "F12",
        tier=1,
        probes=("core_probe",),
        summary="Core CombatEngine.SwapSlots swaps Front<->Back at 0 AP cost during Phase 0 CommandInput.",
    )
    def test_t1_f12_core_inline_row_swap_is_zero_cost_in_phase0(self) -> None:
        sec = self.require_core_section("slot_swaps_and_normalization")
        self.assertTrue(sec["stage3_inline_swap_ok"])
        self.assertTrue(sec["stage3_inline_swap_zero_ap"])
        self.assertEqual(sec["stage3_phase_after_swap"], "CommandInput")
        self.assertEqual(sec["stage3_front0_after_swap"], 3)
        self.assertEqual(sec["stage3_back0_after_swap"], 0)

    @feature(
        "F12",
        tier=1,
        probes=("core_probe",),
        summary="Core CombatEngine.QueueReserveVent validates Back-Row hero and reserves exact min Strain cost.",
    )
    def test_t1_f12_core_reserve_vent_validates_and_consumes_strain_at_min_cost(self) -> None:
        vb = self.require_core_section("strain_and_combos")["vent_boundaries"]
        self.assertTrue(vb["torin_at_20"])
        self.assertEqual(vb["torin_reserved_at_20"], 20)
        self.assertTrue(vb["brenna_at_25"])


class Tier1F13TopRibbonAndStrainPillTests(E2ETestCase):
    """F13: Slim Top Initiative Ribbon, Color-Coded Rim, Live Chain Preview & Progressive Strain Pill (5 tests)."""

    @feature(
        "F13",
        tier=1,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="Top Initiative Ribbon chrome stays strictly within (0, 54px] across 1, 2, 3, 4, and 6 hero combats.",
    )
    def test_t1_f13_top_chrome_ribbon_stays_within_54px_across_all_stages(self) -> None:
        for scen in COMBAT_GODOT_PROBES:
            p = _require_probe_payload(self, scen)
            self.assertGreater(p["top_chrome_px"], 0.0, scen)
            self.assertLessEqual(p["top_chrome_px"], MAX_TOP_CHROME_PX, scen)

    @feature(
        "F13",
        tier=1,
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="Progressive Strain Pill visibility matches exact [False, False, True, True, True] stage curve.",
    )
    def test_t1_f13_strain_pill_hidden_stages_0_and_1_revealed_stage_2_onward(self) -> None:
        observed = [_require_probe_payload(self, scen)["strain_pill_visible"] for scen in COMBAT_GODOT_PROBES]
        self.assertEqual(observed, [False, False, True, True, True])

    @feature(
        "F13",
        tier=1,
        probes=("godot_probe:combat_stage1_duo",),
        summary="Stage 1 Duo combat unlocks feature_elemental_combos and passes live Chain Bracket preview within 54px.",
    )
    def test_t1_f13_stage1_duo_combo_chain_preview_succeeds(self) -> None:
        p = _require_probe_payload(self, "combat_stage1_duo")
        self.assertIn("feature_elemental_combos", p["unlocked_features"])
        self.assertLessEqual(p["top_chrome_px"], MAX_TOP_CHROME_PX)
        self.assertTrue(p["passed"])

    @feature(
        "F13",
        tier=1,
        probes=("core_probe",),
        summary="Core PreviewRound computes deterministic Stage 1 Duo SignatureFinisher and Stage 2 DirectionalFusion brackets.",
    )
    def test_t1_f13_core_initiative_preview_computes_deterministic_combo_chain(self) -> None:
        combos = self.require_core_section("strain_and_combos")["combos"]
        self.assertTrue(combos["duo_clockwise_has_combo"], combos)
        self.assertEqual(combos["duo_clockwise_output_id"], "finisher_phoenix_volley")
        self.assertGreaterEqual(combos["duo_clockwise_bracket_count"], 1)
        self.assertTrue(combos["clockwise_has_fusion"], combos)
        self.assertEqual(combos["clockwise_fusion_output_id"], "combo_fire_wind")
        self.assertGreaterEqual(combos["clockwise_bracket_count"], 1)

    @feature(
        "F13",
        tier=1,
        probes=("godot_probe:combat_stage2_trio_loom", "godot_probe:combat_full_6_sandbox"),
        summary="Executing phase hides Command Deck leaving slim Action Callout Banner and >= 88% open stage.",
    )
    def test_t1_f13_executing_phase_hides_deck_leaving_slim_banner_and_open_stage(self) -> None:
        for scen in ("combat_stage2_trio_loom", "combat_full_6_sandbox"):
            p = _require_probe_payload(self, scen)
            self.assertGreater(p["open_stage_ratio_executing"], p["open_stage_ratio_root"], scen)
            self.assertGreaterEqual(p["open_stage_ratio_executing"], MIN_OPEN_STAGE_EXECUTING, scen)


class Tier1F14InputErgonomicsAndFocusTests(E2ETestCase):
    """F14: Combat Input Ergonomics, Sequential Auto-Advance/Auto-Execute & Focus Hygiene (6 tests)."""

    @feature(
        "F14",
        tier=1,
        probes=("project_godot",),
        summary="godot/project.godot resolves Tab (4194306) collision between ui_focus_next and cycle_leader_next.",
    )
    def test_t1_f14_project_godot_resolves_tab_vs_ui_focus_next_conflict(self) -> None:
        cfg = self.probes.parse_project_godot()
        assert_project_godot_tab_conflict_resolved(cfg["input_actions"])

    @feature(
        "F14",
        tier=1,
        probes=("project_godot",),
        summary="godot/project.godot preserves all core exploration and combat actions with valid key/joypad bindings.",
    )
    def test_t1_f14_project_godot_preserves_core_exploration_and_combat_actions(self) -> None:
        actions = self.probes.parse_project_godot()["input_actions"]
        required = (
            "move_up",
            "move_down",
            "move_left",
            "move_right",
            "interact",
            "cancel",
            "cycle_leader_prev",
            "cycle_leader_next",
            "toggle_playtest_debug",
        )
        for act in required:
            self.assertIn(act, actions, f"Missing [input] action '{act}'")
            self.assertTrue(
                bool(actions[act]["keycodes"]) or bool(actions[act]["joy_buttons"]),
                f"[input] action '{act}' has no key/joypad bindings",
            )

    @feature(
        "F14",
        tier=1,
        probes=("godot_probe:combat_stage0_solo",),
        summary="Stage 0 simulated InputEventAction Attack -> TargetSelect -> Confirm and Cancel work cleanly.",
    )
    def test_t1_f14_stage0_simulated_input_attack_confirm_and_cancel_pass(self) -> None:
        res = self.probes.run_godot_probe("combat_stage0_solo")
        self.assertEqual(res.command.returncode, 0, res.command.combined_output)
        assert_no_godot_runtime_leaks(res.command.combined_output, "combat_stage0_solo")
        assert_probe_schema_and_pass(res.payload, "combat_stage0_solo", is_combat=True)
        assert res.payload is not None
        self.assertEqual(res.payload["ui_state_root"], "CommandRoot")
        self.assertLessEqual(res.payload["primary_root_buttons"], MAX_PRIMARY_ROOT_BUTTONS)

    @feature(
        "F14",
        tier=1,
        probes=("godot_probe:combat_stage1_duo",),
        summary="Stage 1 Duo combat passes Hero 2 -> Hero 1 Cancel step-back ergonomics with zero runtime leaks.",
    )
    def test_t1_f14_stage1_hero2_to_hero1_cancel_step_back_passes(self) -> None:
        res = self.probes.run_godot_probe("combat_stage1_duo")
        self.assertEqual(res.command.returncode, 0, res.command.combined_output)
        assert_no_godot_runtime_leaks(res.command.combined_output, "combat_stage1_duo")
        assert_probe_schema_and_pass(res.payload, "combat_stage1_duo", is_combat=True)
        assert res.payload is not None
        assert_stage_progressive_disclosure(res.payload, expected_stage=1, expected_party_count=2)
        self.assertGreater(res.payload["open_stage_ratio_executing"], res.payload["open_stage_ratio_root"])

    @feature(
        "F14",
        tier=1,
        probes=("godot_probe:combat_full_6_sandbox",),
        summary="HUD telemetry reports exact non-bool numeric, string, bool, and dict types in Sandbox combat.",
    )
    def test_t1_f14_hud_telemetry_reports_all_required_numeric_and_bool_fields(self) -> None:
        p = _require_probe_payload(self, "combat_full_6_sandbox")
        assert_int_not_bool(p["primary_root_buttons"], "primary_root_buttons")
        assert_int_not_bool(p["total_root_buttons"], "total_root_buttons")
        assert_number_not_bool(p["open_stage_ratio_root"], "open_stage_ratio_root")
        assert_number_not_bool(p["open_stage_ratio_executing"], "open_stage_ratio_executing")
        assert_number_not_bool(p["top_chrome_px"], "top_chrome_px")
        assert_number_not_bool(p["bottom_chrome_px"], "bottom_chrome_px")
        assert_bool(p["has_permanent_sidebars"], "has_permanent_sidebars")
        self.assertIsInstance(p["details"], dict)

    @feature(
        "F14",
        tier=1,
        probes=("project_godot",),
        summary="godot/project.godot preserves 1280x720 viewport, Main.tscn entry, and GameSession autoload.",
    )
    def test_t1_f14_viewport_stretch_and_resolution_config_preserved(self) -> None:
        sections = self.probes.parse_project_godot()["sections"]
        self.assertEqual(sections["display"].get("window/size/viewport_width"), "1280")
        self.assertEqual(sections["display"].get("window/size/viewport_height"), "720")
        self.assertIn("res://scenes/Main.tscn", sections["application"].get("run/main_scene", ""))
        self.assertIn("GameSession.cs", sections["autoload"].get("GameSession", ""))


class Tier1F15AspectLoomTests(E2ETestCase):
    """F15: Progressive AspectLoomModalController (5 tests)."""

    @feature(
        "F15",
        tier=1,
        probes=("core_probe", "godot_probe:combat_stage2_trio_loom"),
        summary="Stage 2 unlocks Stage-1 Aspects (chassis_whelp, affinity_ember, affinity_gale) and enables Transform.",
    )
    def test_t1_f15_stage2_unlocks_stage1_aspects_and_enables_dragon_loom(self) -> None:
        loom = self.require_core_section("aspect_loom")
        self.assertTrue({"chassis_whelp", "affinity_ember", "affinity_gale"}.issubset(loom["stage2_unlocked"]))
        self.assertTrue(loom["stage2_1slot_valid"])
        self.assertTrue(loom["stage2_2slot_valid"])
        self.assertTrue(loom["stage2_transform_success"])
        p2 = _require_probe_payload(self, "combat_stage2_trio_loom")
        self.assertTrue(p2["dragon_cmd_visible"])

    @feature(
        "F15",
        tier=1,
        probes=("core_probe",),
        summary="Stage 3 unlocks chassis_vanguard and chassis_bond, validating living recruited Front-Row Bond partners.",
    )
    def test_t1_f15_stage3_unlocks_vanguard_and_bond_chassis_for_living_front_partner(self) -> None:
        loom = self.require_core_section("aspect_loom")
        self.assertTrue({"chassis_vanguard", "chassis_bond"}.issubset(loom["stage3_unlocked"]))
        self.assertTrue(loom["stage3_bond_front_valid"])

    @feature(
        "F15",
        tier=1,
        probes=("core_probe",),
        summary="Stage 4 unlocks catalysts (valid 3-slot splice) and Stage 5 unlocks affinity_tide.",
    )
    def test_t1_f15_stage4_and_5_unlock_catalysts_and_tide_affinity(self) -> None:
        loom = self.require_core_section("aspect_loom")
        self.assertTrue({"catalyst_invert", "catalyst_ascend"}.issubset(loom["stage4_unlocked"]))
        self.assertTrue(loom["stage4_3slot_valid"])
        self.assertIn("affinity_tide", loom["stage5_unlocked"])

    @feature(
        "F15",
        tier=1,
        probes=("json_data",),
        summary="data/aspects.json defines exact 5 ally_hybrids mapping 1-to-1 to the 5 companion heroes.",
    )
    def test_t1_f15_all_five_ally_hybrids_match_five_companion_heroes_in_data(self) -> None:
        aspects = self.probes.read_data_table("aspects.json")
        heroes = {h["id"] for h in self.probes.read_data_table("heroes.json")["heroes"]}
        hybrids = aspects["ally_hybrids"]
        self.assertEqual(len(hybrids), 5)
        partners = {h["partner_hero_id"] for h in hybrids}
        self.assertEqual(partners, set(CANONICAL_COMPANION_IDS))
        self.assertTrue(partners.issubset(heroes))

    @feature(
        "F15",
        tier=1,
        probes=("godot_probe:combat_stage2_trio_loom", "godot_probe:combat_full_6_sandbox"),
        summary="Stage 2 and Sandbox Godot combat probes verify Dragon Loom command & Strain pill availability.",
    )
    def test_t1_f15_stage2_and_sandbox_combat_probes_verify_loom_availability(self) -> None:
        for scen in ("combat_stage2_trio_loom", "combat_full_6_sandbox"):
            p = _require_probe_payload(self, scen)
            self.assertTrue(p["dragon_cmd_visible"], scen)
            self.assertTrue(p["strain_pill_visible"], scen)
            self.assertEqual(p["errors"], [], scen)
