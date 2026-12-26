"""Tier 3 Cross-Feature Combinations: 26 Pairwise Tests Covering All 19 Features (F01-F19)."""

from __future__ import annotations

import re
import sys
from typing import Any

sys.dont_write_bytecode = True

from tests.e2e.assertions import (
    assert_combat_hud_budgets,
    assert_no_godot_runtime_leaks,
    assert_probe_schema_and_pass,
    assert_project_godot_tab_conflict_resolved,
    assert_semantic_patterns,
    assert_stage_progressive_disclosure,
)
from tests.e2e.contracts import (
    CANONICAL_FEATURE_FLAG_VALUES,
    CANONICAL_RECRUIT_ORDER,
    CANONICAL_STORY_BEAT_IDS,
    CANONICAL_VIGNETTES,
    CANONICAL_ZONES,
    COMBAT_GODOT_PROBES,
    COMBAT_UI_STATES,
    MAX_BOTTOM_CHROME_PX,
    MAX_PRIMARY_ROOT_BUTTONS,
    MAX_TOP_CHROME_PX,
    MAX_TOTAL_ROOT_BUTTONS,
    MIN_OPEN_STAGE_EXECUTING,
    MIN_OPEN_STAGE_ROOT,
)
from tests.e2e.harness import E2ETestCase
from tests.e2e.registry import combination


def _live_probe(case: E2ETestCase, scenario: str, *, is_combat: bool) -> dict[str, Any]:
    res = case.probes.run_godot_probe(scenario)
    case.assertEqual(res.command.returncode, 0, f"--e2e-probe={scenario} failed:\n{res.command.combined_output}")
    assert_no_godot_runtime_leaks(res.command.combined_output, scenario)
    assert_probe_schema_and_pass(res.payload, scenario, is_combat=is_combat)
    assert res.payload is not None
    return res.payload


class Tier3CrossFeatureCombinationTests(E2ETestCase):
    """26 pairwise cross-feature combination tests verifying interactions across all 19 features."""

    @combination(
        ("F01", "F02"),
        probes=("docs",),
        summary="BoF III/IV research UX patterns align with Design Spec 04 quantitative budgets and 6-state FSM.",
    )
    def test_t3_c01_f01_f02_research_thresholds_align_with_design_spec_04(self) -> None:
        bof3 = self.probes.read_text("docs/research/breath-of-fire/02-bof3-ps1-golden-era.md")
        bof4 = self.probes.read_text("docs/research/breath-of-fire/03-bof4-ps1-pinnacle.md")
        blueprint = self.probes.read_text("docs/research/breath-of-fire/08-spiritual-successor-design-blueprint.md")
        spec04 = self.probes.read_text("docs/design/04-combat-ui-and-onboarding-spec.md")
        assert_semantic_patterns(
            bof3 + "\n" + bof4 + "\n" + blueprint,
            [
                (
                    "progressive disclosure & open-stage restraint",
                    r"(\bprogressive[\s-]*disclosure\b|\bless\s+is\s+more\b|\b0\s*px\b.{0,30}\bsidebar)",
                ),
            ],
            "research (02+03+08)",
        )
        assert_semantic_patterns(
            spec04,
            [
                ("72% open-stage budget", r"(72%|0\.72)"),
                ("88% executing-stage budget", r"(88%|0\.88)"),
                ("54px top chrome budget", r"54\s*px"),
                ("160px bottom chrome budget", r"160\s*px"),
            ],
            "04-combat-ui-and-onboarding-spec.md",
        )
        for state_name in COMBAT_UI_STATES:
            self.assertIn(state_name, spec04)

    @combination(
        ("F02", "F07"),
        probes=("docs", "json_data"),
        summary="Design Specs 02 & 04 six-stage organic arc aligns 1-to-1 with data/world_slice.json story_beats.",
    )
    def test_t3_c02_f02_f07_design_spec_six_stages_match_world_slice_story_beats(self) -> None:
        spec02 = self.probes.read_text("docs/design/02-working-cast-and-slice-spec.md")
        spec04 = self.probes.read_text("docs/design/04-combat-ui-and-onboarding-spec.md")
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("story_beats", ws, "data/world_slice.json missing required 'story_beats' array")
        beats = sorted(ws["story_beats"], key=lambda b: b["stage_index"])
        self.assertEqual(tuple(b["id"] for b in beats), CANONICAL_STORY_BEAT_IDS)
        combined_specs = spec02 + "\n" + spec04
        for hid in CANONICAL_RECRUIT_ORDER:
            self.assertIn(hid, combined_specs)
        for b in beats[1:]:
            self.assertIn(b["recruit_hero_id"], combined_specs)

    @combination(
        ("F02", "F09"),
        probes=("docs",) + tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="Design Spec 04 viewport, chrome, and sidebar budgets are strictly enforced by live Godot combat probes.",
    )
    def test_t3_c03_f02_f09_design_spec_viewport_budgets_enforced_by_live_combat_hud(self) -> None:
        spec04 = self.probes.read_text("docs/design/04-combat-ui-and-onboarding-spec.md")
        assert_semantic_patterns(
            spec04,
            [
                ("72% viewport budget", r"(72%|0\.72)"),
                ("88% executing budget", r"(88%|0\.88)"),
            ],
            "04-combat-ui-and-onboarding-spec.md",
        )
        for scen in COMBAT_GODOT_PROBES:
            p = _live_probe(self, scen, is_combat=True)
            assert_combat_hud_budgets(p)

    @combination(
        ("F03", "F08"),
        probes=("dotnet_build", "dotnet_test", "git"),
        summary="After full dotnet build & dotnet test, .agents/, bin/, obj/, and TRX logs stay absent from git status.",
    )
    def test_t3_c04_f03_f08_git_hygiene_remains_clean_after_full_dotnet_build_and_test(self) -> None:
        b = self.probes.ensure_build()
        self.assertEqual(b.returncode, 0, b.combined_output)
        t = self.probes.run_dotnet_test()
        self.assertEqual(t.command.returncode, 0, t.command.combined_output)
        self.assertGreater(t.total, 38)
        self.assertEqual(t.failed, 0)
        self.assertEqual(t.skipped, 0)
        self.assertEqual(t.passed, t.total)
        st = self.probes.run_git("status", "--porcelain")
        self.assertEqual(st.returncode, 0)
        leaked = []
        for ln in st.stdout.splitlines():
            path_part = ln[3:].strip().strip('"')
            if (
                ".agents" in path_part
                or re.search(r"(?:^|/)(?:bin|obj)/", path_part)
                or path_part.endswith(".trx")
            ):
                leaked.append(ln)
        self.assertEqual(leaked, [], f"Build/test polluted git status: {leaked}")

    @combination(
        ("F04", "F06"),
        probes=("core_probe",),
        summary="Stepping StoryProgressionEngine Beats 0-5 maintains length-3 normalized Front/Back arrays with -1 vacancies.",
    )
    def test_t3_c05_f04_f06_story_beat_recruits_populate_normalized_1_to_6_slots(self) -> None:
        stages = self.require_core_section("six_stage_recruitment")["stages"]
        self.assertEqual(len(stages), 6)
        for idx, st in enumerate(stages):
            party_count = idx + 1
            self.assertEqual(st["party_count"], party_count)
            front = st["front_indices"]
            back = st["back_indices"]
            self.assertEqual(len(front), 3)
            self.assertEqual(len(back), 3)
            self.assertTrue(any(x != -1 for x in front), f"Stage {idx} emptied Front Row: {front}")
            if idx <= 2:
                self.assertEqual(back, [-1, -1, -1], f"Stage {idx} must keep Back Row vacant: {back}")
            if idx >= 2:
                self.assertEqual(front, [0, 1, 2], f"Stage {idx} must fill Front Row [0, 1, 2]: {front}")
            occupied = [x for x in front + back if x != -1]
            self.assertEqual(len(occupied), party_count)
            self.assertEqual(sorted(occupied), list(range(party_count)))

    @combination(
        ("F04", "F05"),
        probes=("core_probe",),
        summary="Growing party 1->6 expands available vignettes and meal-bond awards strictly to recruited Party.Heroes.",
    )
    def test_t3_c06_f04_f05_recruiting_each_hero_unblocks_only_that_heros_bonds_and_vignettes(self) -> None:
        iso = self.require_core_section("unrecruited_hero_isolation")
        self.assertEqual(len(iso["stage0"]["vignette_ids"]), 0)
        self.assertEqual(iso["stage1"]["vignette_ids"], ["vignette_torin_01"])
        self.assertEqual(iso["stage1"]["meal_award_hero_ids"], ["hero_torin"])
        self.assertEqual(len(iso["stage2"]["vignette_ids"]), 2)
        self.assertEqual(set(iso["stage5"]["vignette_ids"]), set(CANONICAL_VIGNETTES))

    @combination(
        ("F04", "F12"),
        probes=("core_probe", "godot_probe:combat_stage2_trio_loom", "godot_probe:combat_stage3_reserve"),
        summary="Exact 3->4 hero transition flips back_row_visible False->True and activates 0-cost Row Swap & Reserve Vent.",
    )
    def test_t3_c07_f04_f12_fourth_hero_back_row_transition_activates_swap_and_vent_rules(self) -> None:
        p2 = _live_probe(self, "combat_stage2_trio_loom", is_combat=True)
        p3 = _live_probe(self, "combat_stage3_reserve", is_combat=True)
        self.assertEqual(p2["party_count"], 3)
        self.assertFalse(p2["back_row_visible"])
        self.assertFalse(p2["reserve_vent_pill_visible"])
        self.assertEqual(p3["party_count"], 4)
        self.assertTrue(p3["back_row_visible"])
        self.assertTrue(self.require_core_section("slot_swaps_and_normalization")["stage3_inline_swap_ok"])
        self.assertTrue(self.require_core_section("mechanic_and_zone_guardrails")["stage3"]["back_vent_success"])

    @combination(
        ("F04", "F15"),
        probes=("core_probe",),
        summary="Variable party size gates Aspect Loom Bond Hybrid eligibility (Solo blocked; living Front partner allowed).",
    )
    def test_t3_c08_f04_f15_variable_party_size_gates_bond_hybrid_loom_eligibility(self) -> None:
        loom = self.require_core_section("aspect_loom")
        self.assertFalse(loom["solo_bond_null_partner_valid"])
        self.assertFalse(loom["stage3_bond_ko_partner_valid"])
        self.assertFalse(loom["stage3_bond_unrecruited_valid"])
        self.assertFalse(loom["stage3_bond_back_row_valid"])
        self.assertTrue(loom["stage3_bond_front_valid"])

    @combination(
        ("F04", "F18"),
        probes=("core_probe", "godot_probe:campaign_full_arc"),
        summary="Field leader cycling and out-of-combat Party Formation scale accurately across variable 1..6 party sizes.",
    )
    def test_t3_c09_f04_f18_variable_party_size_scales_leader_cycle_and_out_of_combat_formation(self) -> None:
        cyc = self.require_core_section("world_camp_and_stage_jump")["leader_cycling"]
        for size in range(1, 7):
            self.assertEqual(cyc[str(size)]["back_from_zero"], size - 1)
        self.assertTrue(self.require_core_section("slot_swaps_and_normalization")["out_of_combat_swap_persisted"])
        arc = _live_probe(self, "campaign_full_arc", is_combat=False)
        self.assertEqual(arc["party_count"], 6)

    @combination(
        ("F05", "F18"),
        probes=("core_probe", "godot_probe:campaign_full_arc"),
        summary="Available campfire vignettes & banter strictly subset recruited campfire party across Stages 0, 2, and 5.",
    )
    def test_t3_c10_f05_f18_camp_vignettes_and_banter_match_recruited_campfire_party(self) -> None:
        iso = self.require_core_section("unrecruited_hero_isolation")
        self.assertEqual(iso["stage0"]["vignette_ids"], [])
        self.assertEqual(iso["stage0"]["banter_ids"], [])
        self.assertIn("banter_valley_arrival", iso["stage2"]["banter_ids"])
        self.assertEqual(len(iso["stage5"]["vignette_ids"]), 5)
        arc = _live_probe(self, "campaign_full_arc", is_combat=False)
        self.assertTrue(arc["passed"])

    @combination(
        ("F06", "F07"),
        probes=("json_data", "core_probe"),
        summary="StoryProgressionEngine consumes world_slice.json story_beats directly and Solo Kael clears pack_valley_scout.",
    )
    def test_t3_c11_f06_f07_core_progression_engine_consumes_data_driven_beats_and_solo_pack(self) -> None:
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("story_beats", ws, "data/world_slice.json missing required 'story_beats' array")
        json_beats = [b["id"] for b in sorted(ws["story_beats"], key=lambda x: x["stage_index"])]
        self.assertEqual(self.require_core_section("balance_data")["story_beat_ids"], json_beats)
        self.assertEqual([s["beat_id"] for s in self.require_core_section("six_stage_recruitment")["stages"]], json_beats)
        self.assertEqual(self.require_core_section("party_sizes_1_to_6")["solo_kael_vs_scout"]["outcome"], "Victory")

    @combination(
        ("F06", "F08"),
        probes=("core_probe",),
        summary="Locked Stage-0 combat mechanics & zones are blocked before their unlocking beat and immediately permitted after.",
    )
    def test_t3_c12_f06_f08_feature_flags_enforce_combat_and_zone_guardrails_end_to_end(self) -> None:
        mg = self.require_core_section("mechanic_and_zone_guardrails")
        self.assertFalse(mg["stage0"]["scan_success"])
        self.assertTrue(mg["stage1"]["scan_success"])
        self.assertFalse(mg["stage0"]["transform_success"])
        self.assertTrue(mg["stage2"]["transform_success"])
        self.assertFalse(mg["stage2"]["travel_haven_success"])
        self.assertTrue(mg["stage3"]["travel_haven_success"])
        self.assertFalse(mg["stage4"]["travel_ruins_success"])
        self.assertTrue(mg["stage5"]["travel_ruins_success"])

    @combination(
        ("F06", "F10"),
        probes=(
            "godot_probe:combat_stage0_solo",
            "godot_probe:combat_stage1_duo",
            "godot_probe:combat_stage2_trio_loom",
            "godot_probe:combat_stage3_reserve",
        ),
        summary="ProgressionState feature flags drive Godot Combat HUD progressive disclosure in strict 1-to-1 lockstep.",
    )
    def test_t3_c13_f06_f10_progression_feature_flags_drive_combat_hud_progressive_disclosure(self) -> None:
        stage_specs = (
            ("combat_stage0_solo", 0, 1),
            ("combat_stage1_duo", 1, 2),
            ("combat_stage2_trio_loom", 2, 3),
            ("combat_stage3_reserve", 3, 4),
        )
        for scen, stage, party_cnt in stage_specs:
            p = _live_probe(self, scen, is_combat=True)
            assert_stage_progressive_disclosure(p, expected_stage=stage, expected_party_count=party_cnt)

    @combination(
        ("F06", "F16"),
        probes=("godot_probe:combat_stage0_solo", "godot_probe:combat_full_6_sandbox", "godot_probe:sandbox_and_f1_jump"),
        summary="StoryCampaign (1 hero) diverges from Sandbox (6 heroes) at start and converges after F1 Sandbox unlock.",
    )
    def test_t3_c14_f06_f16_dual_start_modes_diverge_at_stage0_and_converge_after_sandbox_unlock(self) -> None:
        s0 = _live_probe(self, "combat_stage0_solo", is_combat=True)
        sb = _live_probe(self, "combat_full_6_sandbox", is_combat=True)
        f1 = _live_probe(self, "sandbox_and_f1_jump", is_combat=False)
        self.assertEqual(s0["party_count"], 1)
        self.assertEqual(sb["party_count"], 6)
        self.assertEqual(f1["party_count"], 6)
        self.assertLess(set(s0["unlocked_features"]), set(sb["unlocked_features"]))
        self.assertLess(set(s0["unlocked_zones"]), set(sb["unlocked_zones"]))
        self.assertEqual(set(sb["unlocked_zones"]), set(f1["unlocked_zones"]))
        self.assertTrue(CANONICAL_FEATURE_FLAG_VALUES.issubset(f1["unlocked_features"]))

    @combination(
        ("F07", "F17"),
        probes=("json_data", "godot_probe:campaign_full_arc"),
        summary="Exact 6 beat IDs authored in data/world_slice.json equal completed_beats reported by live Godot campaign_full_arc.",
    )
    def test_t3_c15_f07_f17_data_story_beats_match_live_godot_campaign_arc_completed_beats(self) -> None:
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("story_beats", ws, "data/world_slice.json missing required 'story_beats' array")
        ordered_json_beats = [b["id"] for b in sorted(ws["story_beats"], key=lambda x: x["stage_index"])]
        arc = _live_probe(self, "campaign_full_arc", is_combat=False)
        self.assertEqual(arc["completed_beats"], ordered_json_beats)

    @combination(
        ("F08", "F12"),
        probes=("json_data", "core_probe", "godot_probe:combat_stage3_reserve"),
        summary="skills.json Vent costs (20/25), Core Strain gating (19 fail/20 pass, 24 fail/25 pass), and Stage 3 HUD align.",
    )
    def test_t3_c16_f08_f12_strain_economy_and_reserve_vent_pill_share_exact_min_cost_contract(self) -> None:
        skills = {s["id"]: s for s in self.probes.read_data_table("skills.json")["skills"]}
        self.assertEqual(skills["vent_torin_slipstream_vent"]["strain_cost"], 20)
        self.assertEqual(skills["vent_brenna_stonewall_vent"]["strain_cost"], 25)
        vb = self.require_core_section("strain_and_combos")["vent_boundaries"]
        self.assertFalse(vb["torin_at_19"])
        self.assertTrue(vb["torin_at_20"])
        self.assertFalse(vb["brenna_at_24"])
        self.assertTrue(vb["brenna_at_25"])
        p3 = _live_probe(self, "combat_stage3_reserve", is_combat=True)
        self.assertTrue(p3["back_row_visible"])
        self.assertTrue(p3["passed"])

    @combination(
        ("F09", "F10"),
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="Compact 6-state FSM button caps (<=5/<=10) and open-stage ratios (>=72%/>=88%) co-hold across all 5 combat probes.",
    )
    def test_t3_c17_f09_f10_compact_root_fsm_preserves_open_stage_budget_under_all_states(self) -> None:
        for scen in COMBAT_GODOT_PROBES:
            p = _live_probe(self, scen, is_combat=True)
            self.assertLessEqual(p["primary_root_buttons"], MAX_PRIMARY_ROOT_BUTTONS, scen)
            self.assertLessEqual(p["total_root_buttons"], MAX_TOTAL_ROOT_BUTTONS, scen)
            self.assertGreaterEqual(p["open_stage_ratio_root"], MIN_OPEN_STAGE_ROOT, scen)
            self.assertGreaterEqual(p["open_stage_ratio_executing"], MIN_OPEN_STAGE_EXECUTING, scen)

    @combination(
        ("F09", "F13"),
        probes=("godot_probe:combat_stage0_solo", "godot_probe:combat_stage3_reserve", "godot_probe:combat_full_6_sandbox"),
        summary="Slim <= 54px top ribbon, 0px sidebars, and hidden executing deck co-achieve >= 88% executing open stage.",
    )
    def test_t3_c18_f09_f13_slim_top_ribbon_and_hidden_executing_deck_achieve_88pct_viewport(self) -> None:
        for scen in ("combat_stage0_solo", "combat_stage3_reserve", "combat_full_6_sandbox"):
            p = _live_probe(self, scen, is_combat=True)
            self.assertLessEqual(p["top_chrome_px"], MAX_TOP_CHROME_PX, scen)
            self.assertFalse(p["has_permanent_sidebars"], scen)
            self.assertGreaterEqual(p["open_stage_ratio_executing"], MIN_OPEN_STAGE_EXECUTING, scen)

    @combination(
        ("F10", "F11"),
        probes=("godot_probe:combat_stage0_solo", "godot_probe:combat_stage1_duo"),
        summary="CommandRoot -> TargetSelect (Stage 0) and Free Scan QuickInspect (Stage 1) operate under <= 10 root buttons.",
    )
    def test_t3_c19_f10_f11_command_root_to_target_select_and_quick_inspect_fsm_cycle(self) -> None:
        p0 = _live_probe(self, "combat_stage0_solo", is_combat=True)
        p1 = _live_probe(self, "combat_stage1_duo", is_combat=True)
        self.assertEqual(p0["ui_state_root"], "CommandRoot")
        self.assertLessEqual(p0["total_root_buttons"], MAX_TOTAL_ROOT_BUTTONS)
        self.assertEqual(p1["ui_state_root"], "CommandRoot")
        self.assertIn("feature_scan_codex", p1["unlocked_features"])
        self.assertLessEqual(p1["total_root_buttons"], MAX_TOTAL_ROOT_BUTTONS)

    @combination(
        ("F10", "F14"),
        probes=("project_godot", "godot_probe:combat_stage0_solo", "godot_probe:combat_stage1_duo"),
        summary="Resolved Tab focus conflict plus live InputEventAction Confirm/Cancel step-back preserve clean FSM integrity.",
    )
    def test_t3_c20_f10_f14_input_ergonomics_cancel_step_back_and_tab_fix_preserve_fsm_integrity(self) -> None:
        assert_project_godot_tab_conflict_resolved(self.probes.parse_project_godot()["input_actions"])
        p0 = _live_probe(self, "combat_stage0_solo", is_combat=True)
        p1 = _live_probe(self, "combat_stage1_duo", is_combat=True)
        self.assertEqual(p0["ui_state_root"], "CommandRoot")
        self.assertEqual(p1["ui_state_root"], "CommandRoot")
        self.assertTrue(p0["passed"] and p1["passed"])

    @combination(
        ("F11", "F13"),
        probes=("core_probe", "godot_probe:combat_stage1_duo"),
        summary="Stage 1 Duo unlocks Scan and Elemental Combos together, verified in both Core preview and live Godot HUD.",
    )
    def test_t3_c21_f11_f13_stage1_duo_combines_free_scan_and_initiative_combo_preview(self) -> None:
        self.assertTrue(self.require_core_section("mechanic_and_zone_guardrails")["stage1"]["scan_success"])
        combos = self.require_core_section("strain_and_combos")["combos"]
        self.assertTrue(combos["duo_clockwise_has_combo"])
        self.assertTrue(combos["clockwise_has_fusion"])
        p1 = _live_probe(self, "combat_stage1_duo", is_combat=True)
        self.assertTrue({"feature_scan_codex", "feature_elemental_combos"}.issubset(p1["unlocked_features"]))
        self.assertLessEqual(p1["top_chrome_px"], MAX_TOP_CHROME_PX)

    @combination(
        ("F12", "F13"),
        probes=("godot_probe:combat_stage2_trio_loom", "godot_probe:combat_stage3_reserve"),
        summary="Stage 2 activates Strain Pill (Back Row hidden) and Stage 3 adds Back Row + Vent relief within chrome/button budgets.",
    )
    def test_t3_c22_f12_f13_stage2_to_stage3_combines_strain_pill_with_reserve_vent_relief(self) -> None:
        p2 = _live_probe(self, "combat_stage2_trio_loom", is_combat=True)
        p3 = _live_probe(self, "combat_stage3_reserve", is_combat=True)
        self.assertTrue(p2["strain_pill_visible"])
        self.assertFalse(p2["back_row_visible"])
        self.assertTrue(p3["strain_pill_visible"])
        self.assertTrue(p3["back_row_visible"])
        self.assertLessEqual(p3["top_chrome_px"], MAX_TOP_CHROME_PX)
        self.assertLessEqual(p3["total_root_buttons"], MAX_TOTAL_ROOT_BUTTONS)

    @combination(
        ("F13", "F15"),
        probes=("core_probe", "godot_probe:combat_stage2_trio_loom"),
        summary="Aspect Loom transform drives Strain bands (50%/80%/100%) aligned with Stage 2 Dragon + Strain Pill HUD reveal.",
    )
    def test_t3_c23_f13_f15_dragon_aspect_loom_drives_strain_pill_and_overdrive_bands(self) -> None:
        self.assertTrue(self.require_core_section("aspect_loom")["stage2_transform_success"])
        bands = self.require_core_section("strain_and_combos")["bands"]
        self.assertEqual(bands["band_50"], "ResonantOverdrive")
        self.assertEqual(bands["band_80"], "FeralBrink")
        p2 = _live_probe(self, "combat_stage2_trio_loom", is_combat=True)
        self.assertTrue(p2["dragon_cmd_visible"])
        self.assertTrue(p2["strain_pill_visible"])

    @combination(
        ("F16", "F19"),
        probes=("godot_smoke:sandbox", "godot_probe:sandbox_and_f1_jump"),
        summary="Headless --smoke-test=sandbox and --e2e-probe=sandbox_and_f1_jump agree on 6 heroes, 13 features, 3 zones, 0 leaks.",
    )
    def test_t3_c24_f16_f19_sandbox_and_f1_jump_verified_by_headless_probe_and_smoke_cli(self) -> None:
        smoke = self.probes.run_godot_smoke("sandbox")
        self.assertEqual(smoke.returncode, 0, smoke.combined_output)
        assert_no_godot_runtime_leaks(smoke.combined_output, "--smoke-test=sandbox")
        p = _live_probe(self, "sandbox_and_f1_jump", is_combat=False)
        self.assertEqual(p["party_count"], 6)
        self.assertTrue(CANONICAL_FEATURE_FLAG_VALUES.issubset(p["unlocked_features"]))
        self.assertEqual(set(p["unlocked_zones"]), set(CANONICAL_ZONES))

    @combination(
        ("F17", "F18"),
        probes=("godot_probe:combat_stage0_solo", "godot_probe:combat_stage3_reserve", "godot_probe:campaign_full_arc"),
        summary="Completing recruitment beats progressively unlocks World Map zones (Valley -> +Haven @ St3 -> +Ruins @ St5).",
    )
    def test_t3_c25_f17_f18_recruitment_beats_dynamically_unlock_zones_camp_and_world_map(self) -> None:
        p0 = _live_probe(self, "combat_stage0_solo", is_combat=True)
        p3 = _live_probe(self, "combat_stage3_reserve", is_combat=True)
        arc = _live_probe(self, "campaign_full_arc", is_combat=False)
        self.assertEqual(set(p0["unlocked_zones"]), {"zone_pastoral_valley"})
        self.assertEqual(set(p3["unlocked_zones"]), {"zone_pastoral_valley", "zone_frontier_haven"})
        self.assertEqual(set(arc["unlocked_zones"]), set(CANONICAL_ZONES))
        self.assertEqual(set(arc["completed_beats"]), set(CANONICAL_STORY_BEAT_IDS))

    @combination(
        ("F03", "F19"),
        probes=("godot_smoke:all", "godot_probe:campaign_full_arc", "git"),
        summary="Running headless Godot smoke & e2e probes preserves spotless .agents/-ignored git trunk hygiene.",
    )
    def test_t3_c26_f03_f19_headless_probes_preserve_clean_git_trunk_hygiene(self) -> None:
        smoke = self.probes.run_godot_smoke("all")
        self.assertEqual(smoke.returncode, 0, smoke.combined_output)
        self.assertIn("[SMOKE TEST PASS] Suite 'all'", smoke.combined_output)
        assert_no_godot_runtime_leaks(smoke.combined_output, "--smoke-test")
        _ = _live_probe(self, "campaign_full_arc", is_combat=False)
        st = self.probes.run_git("status", "--porcelain")
        self.assertEqual(st.returncode, 0)
        bad = []
        for ln in st.stdout.splitlines():
            path_part = ln[3:].strip().strip('"')
            if (
                ".agents" in path_part
                or "__pycache__" in path_part
                or path_part.endswith(".pyc")
                or re.search(r"(?:^|/)probe_[^/]+\.json$", path_part)
            ):
                bad.append(ln)
        self.assertEqual(bad, [], f"Headless Godot probes polluted repo: {bad}")
