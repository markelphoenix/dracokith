"""Tier 2 Boundaries & Corner Cases: F16-F19 Title/Sandbox, Overworld, Camp/Map & Harness (23 tests)."""

from __future__ import annotations

import pathlib
import re
import sys
from typing import Any

sys.dont_write_bytecode = True

from tests.e2e.assertions import (
    assert_no_godot_runtime_leaks,
    assert_probe_schema_and_pass,
)
from tests.e2e.contracts import (
    CANONICAL_FEATURE_FLAG_VALUES,
    CANONICAL_GODOT_PROBES,
    CANONICAL_ZONES,
    COMBAT_GODOT_PROBES,
)
from tests.e2e.harness import E2ETestCase
from tests.e2e.registry import feature


def _valid_probe(case: E2ETestCase, scenario: str, *, is_combat: bool) -> dict[str, Any]:
    res = case.probes.run_godot_probe(scenario)
    case.assertEqual(res.command.returncode, 0, f"--e2e-probe={scenario} failed:\n{res.command.combined_output}")
    assert_no_godot_runtime_leaks(res.command.combined_output, scenario)
    assert_probe_schema_and_pass(res.payload, scenario, is_combat=is_combat)
    assert res.payload is not None
    return res.payload


class Tier2F16TitleAndSandboxBoundariesTests(E2ETestCase):
    """F16 Boundary & Negative Checks (5 tests)."""

    @feature(
        "F16",
        tier=2,
        probes=("godot_probe:sandbox_and_f1_jump", "core_probe"),
        summary="Repeated F1 stage jumps and Full 6-Hero Sandbox unlock stay idempotent with zero duplicate heroes/features/zones.",
    )
    def test_t2_f16_f1_sandbox_jump_idempotent_zero_duplicate_heroes(self) -> None:
        p = _valid_probe(self, "sandbox_and_f1_jump", is_combat=False)
        self.assertEqual(p["party_count"], 6)
        self.assertEqual(len(p["unlocked_features"]), len(set(p["unlocked_features"])))
        self.assertEqual(len(p["unlocked_zones"]), len(set(p["unlocked_zones"])))
        self.assertEqual(len(p["completed_beats"]), len(set(p["completed_beats"])))
        self.assertTrue(CANONICAL_FEATURE_FLAG_VALUES.issubset(p["unlocked_features"]))
        self.assertEqual(set(p["unlocked_zones"]), set(CANONICAL_ZONES))
        ua = self.require_core_section("world_camp_and_stage_jump")["unlock_all_twice"]
        self.assertEqual(ua["unique_hero_count"], 6)
        self.assertEqual(ua["front_len"], 3)
        self.assertEqual(ua["back_len"], 3)

    @feature(
        "F16",
        tier=2,
        probes=("godot_probe:combat_stage0_solo", "core_probe"),
        summary="StoryCampaign Stage 0 never leaks Sandbox 6-hero roster or Haven/Ruins zone access.",
    )
    def test_t2_f16_story_campaign_does_not_leak_sandbox_roster_at_stage0(self) -> None:
        s0 = _valid_probe(self, "combat_stage0_solo", is_combat=True)
        camp = self.require_core_section("story_campaign_vs_sandbox")["campaign"]
        self.assertEqual(s0["party_count"], 1)
        self.assertEqual(s0["unlocked_zones"], ["zone_pastoral_valley"])
        self.assertEqual(camp["party_count"], 1)
        self.assertEqual(camp["hero_ids"], ["hero_kael"])

    @feature(
        "F16",
        tier=2,
        probes=("godot_probe:combat_full_6_sandbox", "core_probe"),
        summary="VerticalSliceSandbox bypasses Stage 0 gates with 6 heroes, all 13 features, and all 3 zones immediately.",
    )
    def test_t2_f16_sandbox_mode_does_not_get_blocked_by_campaign_stage0_gates(self) -> None:
        sb_godot = _valid_probe(self, "combat_full_6_sandbox", is_combat=True)
        sb_core = self.require_core_section("story_campaign_vs_sandbox")["sandbox"]
        self.assertEqual(sb_godot["party_count"], 6)
        self.assertTrue(sb_godot["dragon_cmd_visible"])
        self.assertTrue(sb_godot["back_row_visible"])
        self.assertEqual(sb_core["party_count"], 6)
        self.assertTrue(all(sb_core["features"][f] is True for f in CANONICAL_FEATURE_FLAG_VALUES))

    @feature(
        "F16",
        tier=2,
        probes=("godot_smoke:sandbox",),
        summary="--smoke-test=sandbox runs cleanly with zero SCRIPT ERROR or ObjectDB leaks.",
    )
    def test_t2_f16_sandbox_smoke_suite_has_zero_leaks_or_script_errors(self) -> None:
        res = self.probes.run_godot_smoke("sandbox")
        self.assertEqual(res.returncode, 0, res.combined_output)
        assert_no_godot_runtime_leaks(res.combined_output, "--smoke-test=sandbox")

    @feature(
        "F16",
        tier=2,
        probes=("core_probe",),
        summary="Repeated Core AdvanceToStoryStage(3) -> (3) -> (5) keeps exact 4 -> 4 -> 6 unique heroes.",
    )
    def test_t2_f16_core_stage_jump_backward_or_repeated_keeps_valid_state(self) -> None:
        rj = self.require_core_section("world_camp_and_stage_jump")["repeated_jump"]
        self.assertEqual(rj["after_first_3"], 4)
        self.assertEqual(rj["after_second_3"], 4)
        self.assertEqual(rj["after_5"], 6)
        self.assertEqual(rj["unique_after_5"], 6)


class Tier2F17OverworldStoryBoundariesTests(E2ETestCase):
    """F17 Boundary & Negative Checks (6 tests)."""

    @feature(
        "F17",
        tier=2,
        probes=("godot_smoke:campaign",),
        summary="--smoke-test=campaign runs cleanly with zero SCRIPT ERROR or ObjectDB leaks.",
    )
    def test_t2_f17_campaign_smoke_suite_has_zero_leaks_or_script_errors(self) -> None:
        res = self.probes.run_godot_smoke("campaign")
        self.assertEqual(res.returncode, 0, res.combined_output)
        assert_no_godot_runtime_leaks(res.combined_output, "--smoke-test=campaign")

    @feature(
        "F17",
        tier=2,
        probes=("core_probe",),
        summary="At Stage 0, Kael's obs_valley_bramble_gate succeeds while all 5 companion Valley obstacles block with clear errors.",
    )
    def test_t2_f17_unrecruited_companion_obstacle_blocks_cleanly_at_early_stages(self) -> None:
        s0 = self.require_core_section("mechanic_and_zone_guardrails")["stage0"]
        self.assertTrue(s0["bramble_gate_success"])
        comp_obs = s0["companion_obstacles"]
        self.assertEqual(len(comp_obs), 5)
        for obs_id, result in comp_obs.items():
            self.assertFalse(result["success"], f"{obs_id} unexpectedly cleared at Stage 0")
            self.assertTrue(result["has_error"], f"{obs_id} failed without an error hint")

    @feature(
        "F17",
        tier=2,
        probes=("godot_probe:campaign_full_arc",),
        summary="completed_beats emitted by campaign_full_arc contains strictly unique beat IDs (zero duplicates).",
    )
    def test_t2_f17_beat_completed_twice_never_duplicates_completed_beats_list(self) -> None:
        arc = _valid_probe(self, "campaign_full_arc", is_combat=False)
        beats = arc["completed_beats"]
        self.assertEqual(len(beats), len(set(beats)), f"Duplicate completed_beats: {beats}")
        self.assertGreaterEqual(len(beats), 6)

    @feature(
        "F17",
        tier=2,
        probes=("core_probe",),
        summary="EvaluatePendingStoryBeats with a non-matching target ID returns empty list cleanly.",
    )
    def test_t2_f17_beat_eval_with_wrong_target_id_returns_no_spurious_beats(self) -> None:
        rec = self.require_core_section("six_stage_recruitment")
        self.assertEqual(rec["wrong_target_pending"], [])

    @feature(
        "F17",
        tier=2,
        probes=("core_probe",),
        summary="After all 6 beats complete, EvaluatePendingStoryBeats returns empty across all 7 trigger types.",
    )
    def test_t2_f17_beat_eval_after_all_six_beats_complete_returns_empty(self) -> None:
        rec = self.require_core_section("six_stage_recruitment")
        self.assertEqual(rec["post_all_pending_count"], 0)

    @feature(
        "F17",
        tier=2,
        probes=("godot_probe:campaign_full_arc",),
        summary="unlocked_features and unlocked_zones in campaign_full_arc contain strictly unique entries.",
    )
    def test_t2_f17_unlocked_features_and_zones_contain_zero_duplicates(self) -> None:
        arc = _valid_probe(self, "campaign_full_arc", is_combat=False)
        feats = arc["unlocked_features"]
        zones = arc["unlocked_zones"]
        self.assertEqual(len(feats), len(set(feats)), f"Duplicate unlocked_features: {feats}")
        self.assertEqual(len(zones), len(set(zones)), f"Duplicate unlocked_zones: {zones}")


class Tier2F18WorldCampBoundariesTests(E2ETestCase):
    """F18 Boundary & Negative Checks (6 tests)."""

    @feature(
        "F18",
        tier=2,
        probes=("core_probe",),
        summary="CycleFieldLeader(game, -1) wraps cleanly 0->0 (1 hero), 0->3 (4 heroes), and 0->5 (6 heroes).",
    )
    def test_t2_f18_leader_cycle_backward_negative_delta_wraps_safely_for_1_and_4_heroes(self) -> None:
        cyc = self.require_core_section("world_camp_and_stage_jump")["leader_cycling"]
        for size in range(1, 7):
            self.assertEqual(cyc[str(size)]["back_from_zero"], size - 1, f"size={size}")

    @feature(
        "F18",
        tier=2,
        probes=("godot_probe:combat_stage0_solo",),
        summary="Stage 0 Solo Kael has strictly one unlocked zone: ['zone_pastoral_valley'].",
    )
    def test_t2_f18_stage0_solo_party_has_strictly_one_unlocked_zone(self) -> None:
        s0 = _valid_probe(self, "combat_stage0_solo", is_combat=True)
        self.assertEqual(s0["unlocked_zones"], ["zone_pastoral_valley"])

    @feature(
        "F18",
        tier=2,
        probes=("godot_probe:combat_stage3_reserve",),
        summary="Stage 3 unlocks zone_frontier_haven while strictly keeping zone_ancient_ruins locked.",
    )
    def test_t2_f18_stage3_unlocks_haven_but_keeps_ancient_ruins_locked(self) -> None:
        s3 = _valid_probe(self, "combat_stage3_reserve", is_combat=True)
        self.assertIn("zone_frontier_haven", s3["unlocked_zones"])
        self.assertNotIn("zone_ancient_ruins", s3["unlocked_zones"])

    @feature(
        "F18",
        tier=2,
        probes=("core_probe",),
        summary="Out-of-combat party formation normalization forbids an empty Front Row.",
    )
    def test_t2_f18_out_of_combat_formation_forbids_emptying_front_row(self) -> None:
        sw = self.require_core_section("slot_swaps_and_normalization")
        self.assertTrue(sw["solo_empty_front_repaired"])
        self.assertFalse(sw["solo_can_swap_front_to_empty_back"])

    @feature(
        "F18",
        tier=2,
        probes=("core_probe",),
        summary="RestAtCamp at 0% Strain and full HP is a safe no-op keeping Strain == 0.",
    )
    def test_t2_f18_camp_rest_at_zero_strain_and_full_hp_is_safe_noop(self) -> None:
        camp = self.require_core_section("world_camp_and_stage_jump")["camp_rest"]
        self.assertEqual(camp["zero_rest_prev_strain"], 0)
        self.assertEqual(camp["zero_rest_strain_after"], 0)

    @feature(
        "F18",
        tier=2,
        probes=("core_probe",),
        summary="Stage 4 unlocks feature_cozy_loops and Haven while keeping zone_ancient_ruins strictly locked.",
    )
    def test_t2_f18_stage4_unlocks_cozy_loops_while_ruins_still_locked(self) -> None:
        s4 = self.require_core_section("mechanic_and_zone_guardrails")["stage4"]
        self.assertTrue(s4["cozy_loops_unlocked"])
        self.assertTrue(s4["haven_accessible"])
        self.assertFalse(s4["ruins_accessible"])
        self.assertFalse(s4["travel_ruins_success"])


class Tier2F19HeadlessHarnessBoundariesTests(E2ETestCase):
    """F19 Boundary & Negative Checks (6 tests)."""

    @feature(
        "F19",
        tier=2,
        probes=("godot_probe_invalid:unknown_scenario_xyz",),
        summary="Unknown --e2e-probe scenario fails closed with positive non-zero exit code (no crash/signal).",
    )
    def test_t2_f19_unknown_e2e_probe_scenario_exits_nonzero_without_crash(self) -> None:
        res = self.probes.run_godot_e2e_probe_invalid("unknown_scenario_xyz")
        self.assertEqual(res.command.returncode, 2, f"Expected rc==2, got {res.command.returncode}:\n{res.command.combined_output}")
        self.assertIn("[HEADLESS CLI ERROR]", res.command.combined_output)
        self.assertFalse(res.output_path.exists(), f"Invalid --e2e-probe wrote unexpected file: {res.output_path}")
        assert_no_godot_runtime_leaks(res.command.combined_output, "invalid_probe:unknown_scenario_xyz")

    @feature(
        "F19",
        tier=2,
        probes=("godot_probe_invalid:empty",),
        summary="Empty --e2e-probe= scenario exits cleanly with positive non-zero code (no segfault/abort).",
    )
    def test_t2_f19_empty_e2e_probe_scenario_exits_nonzero_without_crash(self) -> None:
        res = self.probes.run_godot_e2e_probe_invalid("")
        self.assertEqual(res.command.returncode, 2, f"Expected rc==2 for empty scenario, got {res.command.returncode}:\n{res.command.combined_output}")
        self.assertIn("[HEADLESS CLI ERROR]", res.command.combined_output)
        self.assertFalse(res.output_path.exists(), f"Empty --e2e-probe wrote unexpected file: {res.output_path}")
        assert_no_godot_runtime_leaks(res.command.combined_output, "invalid_probe:empty")

    @feature(
        "F19",
        tier=2,
        probes=("godot_smoke_invalid:nonexistent_suite_xyz",),
        summary="Unknown --smoke-test=nonexistent_suite_xyz exits cleanly with positive non-zero exit code.",
    )
    def test_t2_f19_unknown_smoke_test_suite_exits_nonzero_without_crash(self) -> None:
        res = self.probes.run_godot_smoke_invalid("nonexistent_suite_xyz")
        self.assertEqual(res.returncode, 2, f"Expected rc==2 for unknown smoke suite, got {res.returncode}:\n{res.combined_output}")
        self.assertIn("[HEADLESS CLI ERROR]", res.combined_output)
        assert_no_godot_runtime_leaks(res.combined_output, "invalid_smoke:nonexistent_suite_xyz")

    @feature(
        "F19",
        tier=2,
        probes=("godot_smoke:all",),
        summary="Full --smoke-test exits 0 with zero ObjectDB leaks, RID leaks, or unhandled exceptions.",
    )
    def test_t2_f19_all_smoke_test_has_zero_objectdb_leaks(self) -> None:
        res = self.probes.run_godot_smoke("all")
        self.assertEqual(res.returncode, 0, res.combined_output)
        assert_no_godot_runtime_leaks(res.combined_output, "--smoke-test")

    @feature(
        "F19",
        tier=2,
        probes=tuple(f"godot_probe:{s}" for s in CANONICAL_GODOT_PROBES),
        summary="Every valid --e2e-probe writes a JSON object with exact scenario match, empty errors list, and dict details.",
    )
    def test_t2_f19_e2e_probe_scenario_field_matches_requested_name_and_no_errors(self) -> None:
        for scen in CANONICAL_GODOT_PROBES:
            p = _valid_probe(self, scen, is_combat=(scen in COMBAT_GODOT_PROBES))
            self.assertEqual(p["scenario"], scen)
            self.assertIsInstance(p["errors"], list)
            self.assertEqual(len(p["errors"]), 0)
            self.assertIsInstance(p["details"], dict)

    @feature(
        "F19",
        tier=2,
        probes=("git", "fs"),
        summary="E2E probes leave zero __pycache__, *.pyc, tests/e2e/**/bin|obj, *.trx, probe_*.json, or .agents/ in repo.",
    )
    def test_t2_f19_e2e_probe_runs_do_not_pollute_repository_working_tree(self) -> None:
        root = self.probes.repo_root
        e2e_dir = root / "tests" / "e2e"
        pollutants: list[str] = []
        for pat in ("__pycache__", "*.pyc", "bin", "obj"):
            for found in e2e_dir.rglob(pat):
                pollutants.append(str(found.relative_to(root)))
        for root_pat in ("*.trx", "probe_*.json"):
            for found in root.glob(root_pat):
                pollutants.append(str(found.relative_to(root)))
        self.assertEqual(pollutants, [], f"Repo pollution artifacts detected: {pollutants}")

        status = self.probes.run_git("status", "--porcelain")
        self.assertEqual(status.returncode, 0)
        leaked = []
        for ln in status.stdout.splitlines():
            path_part = ln[3:].strip().strip('"')
            if (
                ".agents" in path_part
                or "__pycache__" in path_part
                or path_part.endswith(".pyc")
                or path_part.endswith(".trx")
                or re.search(r"(?:^|/)probe_[^/]+\.json$", path_part)
            ):
                leaked.append(ln)
        self.assertEqual(leaked, [], f"Polluted entries in git status --porcelain: {leaked}")
