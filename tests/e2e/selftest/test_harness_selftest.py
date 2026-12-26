"""Strictly isolated --self-test verification suite for the Dracokith E2E harness.

Never invokes dotnet or godot4 and never writes inside the repository tree.
"""

from __future__ import annotations

import copy
import io
import json
import os
import pathlib
import stat
import subprocess
import sys
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout
from typing import Any

sys.dont_write_bytecode = True

from tests.e2e import runner
from tests.e2e.assertions import (
    assert_combat_hud_budgets,
    assert_gitignore_protects_agents,
    assert_int_not_bool,
    assert_markdown_hygiene,
    assert_no_godot_runtime_leaks,
    assert_number_not_bool,
    assert_pack_valley_scout_contract,
    assert_probe_schema_and_pass,
    assert_project_godot_tab_conflict_resolved,
    assert_semantic_patterns,
    assert_stage_progressive_disclosure,
    assert_story_beats_contract,
    normalize_snake_enum,
)
from tests.e2e.contracts import (
    CANONICAL_FEATURE_FLAG_VALUES,
    CANONICAL_FEATURES,
    CANONICAL_STORY_BEAT_IDS,
    GODOT_KEY_TAB,
    PROBE_REQUIRED_KEYS,
)
from tests.e2e.harness import ProbeCache, REPO_ROOT, _safe_key
from tests.e2e.registry import (
    audit_ast_integrity,
    audit_coverage,
    discover_tier_tests,
    summarize_coverage,
)

E2E_ROOT = pathlib.Path(__file__).resolve().parents[1]


def _make_valid_combat_probe(
    *,
    scenario: str = "combat_stage0_solo",
    stage: int = 0,
    party_count: int = 1,
) -> dict[str, Any]:
    back_vis = party_count >= 4
    dragon_vis = stage >= 2
    strain_vis = stage >= 2
    feats = ["feature_basic_combat", "feature_hero_skills"]
    zones = ["zone_pastoral_valley"]
    beats: list[str] = ["beat_00_valley_arrival"]
    if stage >= 1:
        feats.extend(["feature_elemental_combos", "feature_scan_codex"])
        beats.append("beat_01_recruit_torin")
    if stage >= 2:
        feats.extend([
            "feature_dragon_loom",
            "feature_kith_resonance",
            "feature_formations",
            "feature_campfire_loops",
        ])
        beats.append("beat_02_recruit_lyra_loom")
    if stage >= 3:
        feats.extend([
            "feature_reserve_lanes",
            "feature_haven_hub",
            "feature_mentors_codex",
            "feature_fast_travel",
        ])
        zones.append("zone_frontier_haven")
        beats.append("beat_03_recruit_brenna_reserve")
    if stage >= 4:
        feats.append("feature_cozy_loops")
        beats.append("beat_04_recruit_juno")
    if stage >= 5:
        zones.append("zone_ancient_ruins")
        beats.append("beat_05_recruit_nyssa_bond")

    return {
        "scenario": scenario,
        "passed": True,
        "errors": [],
        "party_count": party_count,
        "stage_index": stage,
        "ui_state_root": "CommandRoot",
        "primary_root_buttons": 5 if dragon_vis else 4,
        "total_root_buttons": 8 if back_vis else 6,
        "open_stage_ratio_root": 0.76,
        "open_stage_ratio_executing": 0.91,
        "top_chrome_px": 46.0,
        "bottom_chrome_px": 144.0,
        "has_permanent_sidebars": False,
        "back_row_visible": back_vis,
        "reserve_vent_pill_visible": False,
        "strain_pill_visible": strain_vis,
        "dragon_cmd_visible": dragon_vis,
        "completed_beats": beats,
        "unlocked_features": feats,
        "unlocked_zones": zones,
        "details": {"diagnostic_note": "opaque"},
    }


def _make_valid_story_beats_fixtures() -> tuple[dict[str, Any], dict[str, Any], dict[str, Any], dict[str, Any]]:
    heroes = {
        "heroes": [
            {"id": "hero_kael", "slice_lv10_stats": {"hp": 290}},
            {"id": "hero_torin", "slice_lv10_stats": {"hp": 264}},
            {"id": "hero_lyra", "slice_lv10_stats": {"hp": 240}},
            {"id": "hero_brenna", "slice_lv10_stats": {"hp": 310}},
            {"id": "hero_juno", "slice_lv10_stats": {"hp": 250}},
            {"id": "hero_nyssa", "slice_lv10_stats": {"hp": 235}},
        ]
    }
    aspects = {
        "chassis": [{"id": "chassis_whelp"}, {"id": "chassis_vanguard"}, {"id": "chassis_bond"}],
        "affinities": [
            {"id": "affinity_ember"},
            {"id": "affinity_gale"},
            {"id": "affinity_tide"},
            {"id": "affinity_stone"},
        ],
        "catalysts": [
            {"id": "catalyst_invert"},
            {"id": "catalyst_ascend"},
            {"id": "catalyst_anchor"},
        ],
    }
    mentors = {"mentors": [{"id": "mentor_halda"}, {"id": "mentor_osric"}, {"id": "mentor_vess"}]}
    world_slice = {
        "zones": [
            {"id": "zone_pastoral_valley"},
            {"id": "zone_frontier_haven"},
            {"id": "zone_ancient_ruins"},
        ],
        "story_beats": [
            {
                "id": "beat_00_valley_arrival",
                "stage_index": 0,
                "title": "Valley Arrival",
                "zone_id": "zone_pastoral_valley",
                "trigger_type": "on_zone_enter",
                "prerequisite_beat_ids": [],
                "recruit_hero_id": None,
                "unlocks_feature_flags": ["feature_basic_combat", "feature_hero_skills"],
                "unlocks_zone_ids": ["zone_pastoral_valley"],
                "unlocks_aspect_ids": [],
                "unlocks_mentor_ids": [],
                "dialogue_lines": [{"speaker": "Kael", "text": "Let's find Torin.", "expression": "neutral"}],
            },
            {
                "id": "beat_01_recruit_torin",
                "stage_index": 1,
                "title": "Meet Torin",
                "zone_id": "zone_pastoral_valley",
                "trigger_type": "on_interact_landmark",
                "prerequisite_beat_ids": ["beat_00_valley_arrival"],
                "recruit_hero_id": "hero_torin",
                "unlocks_feature_flags": ["feature_elemental_combos", "feature_scan_codex"],
                "unlocks_zone_ids": [],
                "unlocks_aspect_ids": [],
                "unlocks_mentor_ids": [],
                "dialogue_lines": [{"speaker": "Torin", "text": "Ready when you are!"}],
            },
            {
                "id": "beat_02_recruit_lyra_loom",
                "stage_index": 2,
                "title": "Awaken Loom",
                "zone_id": "zone_pastoral_valley",
                "trigger_type": "on_interact_landmark",
                "prerequisite_beat_ids": ["beat_01_recruit_torin"],
                "recruit_hero_id": "hero_lyra",
                "unlocks_feature_flags": [
                    "feature_dragon_loom",
                    "feature_kith_resonance",
                    "feature_formations",
                    "feature_campfire_loops",
                ],
                "unlocks_zone_ids": [],
                "unlocks_aspect_ids": ["chassis_whelp", "affinity_ember", "affinity_gale"],
                "unlocks_mentor_ids": [],
                "dialogue_lines": [{"speaker": "Lyra", "text": "The Loom responds."}],
            },
            {
                "id": "beat_03_recruit_brenna_reserve",
                "stage_index": 3,
                "title": "Brenna Joins",
                "zone_id": "zone_pastoral_valley",
                "trigger_type": "on_interact_landmark",
                "prerequisite_beat_ids": ["beat_02_recruit_lyra_loom"],
                "recruit_hero_id": "hero_brenna",
                "unlocks_feature_flags": [
                    "feature_reserve_lanes",
                    "feature_haven_hub",
                    "feature_mentors_codex",
                    "feature_fast_travel",
                ],
                "unlocks_zone_ids": ["zone_frontier_haven"],
                "unlocks_aspect_ids": ["chassis_vanguard", "chassis_bond"],
                "unlocks_mentor_ids": ["mentor_halda"],
                "dialogue_lines": [{"speaker": "Brenna", "text": "I'll hold the reserve line."}],
            },
            {
                "id": "beat_04_recruit_juno",
                "stage_index": 4,
                "title": "Juno at the Pier",
                "zone_id": "zone_pastoral_valley",
                "trigger_type": "on_interact_landmark",
                "prerequisite_beat_ids": ["beat_03_recruit_brenna_reserve"],
                "recruit_hero_id": "hero_juno",
                "unlocks_feature_flags": ["feature_cozy_loops"],
                "unlocks_zone_ids": [],
                "unlocks_aspect_ids": ["catalyst_invert", "catalyst_ascend"],
                "unlocks_mentor_ids": ["mentor_osric"],
                "dialogue_lines": [{"speaker": "Juno", "text": "Time to fish and tinker."}],
            },
            {
                "id": "beat_05_recruit_nyssa_bond",
                "stage_index": 5,
                "title": "Nyssa at the Ruins",
                "zone_id": "zone_pastoral_valley",
                "trigger_type": "on_interact_landmark",
                "prerequisite_beat_ids": ["beat_04_recruit_juno"],
                "recruit_hero_id": "hero_nyssa",
                "unlocks_feature_flags": [],
                "unlocks_zone_ids": ["zone_ancient_ruins"],
                "unlocks_aspect_ids": ["affinity_tide"],
                "unlocks_mentor_ids": ["mentor_vess"],
                "dialogue_lines": [{"speaker": "Nyssa", "text": "The Reliquary awaits."}],
            },
        ],
    }
    return world_slice, heroes, aspects, mentors


class SelfTestDiscoveryAndCoverageAudit(unittest.TestCase):
    """1. Discovery, unittest compatibility, and F01-F19 threshold checks."""

    def test_selftest_discovery_counts_and_thresholds(self) -> None:
        discovered = discover_tier_tests((1, 2, 3, 4))
        violations = audit_coverage(discovered)
        self.assertEqual(violations, [], f"Coverage audit failed:\n" + "\n".join(violations))

        summary = summarize_coverage(discovered)
        self.assertEqual(summary["tier_counts"][1], 108)
        self.assertEqual(summary["tier_counts"][2], 108)
        self.assertEqual(summary["tier_counts"][3], 26)
        self.assertEqual(summary["t3_distinct_pairs"], 26)
        self.assertEqual(summary["tier_counts"][4], 12)
        self.assertEqual(summary["grand_total"], 254)

        for fid in CANONICAL_FEATURES:
            self.assertGreaterEqual(summary["t1_per_feature"][fid], 5, f"{fid} Tier 1 < 5")
            self.assertGreaterEqual(summary["t2_per_feature"][fid], 5, f"{fid} Tier 2 < 5")
            self.assertGreaterEqual(summary["t3_per_feature"][fid], 1, f"{fid} uncovered in Tier 3")

    def test_selftest_standard_unittest_discovery_matches_registry(self) -> None:
        loader = unittest.TestLoader()
        total_loaded = 0
        for t in (1, 2, 3, 4):
            suite = loader.discover(
                start_dir=str(E2E_ROOT / f"tier{t}"),
                pattern="test_*.py",
                top_level_dir=str(REPO_ROOT),
            )
            total_loaded += suite.countTestCases()
        self.assertEqual(total_loaded, 254)

    def test_selftest_zero_selftest_leakage_into_tiers(self) -> None:
        discovered = discover_tier_tests((1, 2, 3, 4))
        for item in discovered:
            self.assertNotIn("selftest", item.module_name)
            self.assertIn(item.tier, (1, 2, 3, 4))

        tier5_items = discover_tier_tests((5,))
        self.assertEqual(len(tier5_items), 9)
        for item in tier5_items:
            self.assertNotIn("selftest", item.module_name)
            self.assertEqual(item.tier, 5)
            self.assertEqual(item.meta.kind, "adversarial")

        combined_summary = summarize_coverage(discover_tier_tests((1, 2, 3, 4, 5)))
        self.assertEqual(combined_summary["tier_counts"][5], 9)
        self.assertEqual(combined_summary["grand_total"], 263)


class SelfTestAstIntegrityAudit(unittest.TestCase):
    """2. Real AST audit over all tier1..tier4 modules + harness.py, plus negative scanner proof."""

    def test_selftest_all_tiers_and_harness_pass_ast_integrity_audit(self) -> None:
        violations = audit_ast_integrity(E2E_ROOT)
        self.assertEqual(violations, [], "AST integrity violations found:\n" + "\n".join(violations))

    def test_selftest_ast_scanner_catches_tautology_skip_empty_mock_and_duplicates(self) -> None:
        with tempfile.TemporaryDirectory(prefix="dracokith_ast_neg_") as tmp:
            tmp_root = pathlib.Path(tmp)
            t1 = tmp_root / "tier1"
            t1.mkdir(parents=True)
            (t1 / "test_bad.py").write_text(
                "import unittest\n"
                "from unittest.mock import MagicMock\n"
                "class BadTests(unittest.TestCase):\n"
                "    def test_empty(self):\n"
                "        pass\n"
                "    def test_tautology(self):\n"
                "        self.assertTrue(True)\n"
                "    @unittest.skip('nope')\n"
                "    def test_skipped(self):\n"
                "        self.assertEqual(1, 1)\n"
                "    def test_dup_a(self):\n"
                "        x = len('abc')\n"
                "        self.assertEqual(x, 3)\n"
                "    def test_dup_b(self):\n"
                "        x = len('abc')\n"
                "        self.assertEqual(x, 3)\n",
                encoding="utf-8",
            )
            t5 = tmp_root / "tier5"
            t5.mkdir(parents=True)
            (t5 / "test_bad_t5.py").write_text(
                "import unittest\n"
                "class BadT5(unittest.TestCase):\n"
                "    def test_ord_taut_same(self):\n"
                "        x = len('dracokith')\n"
                "        self.assertGreaterEqual(x, x)\n"
                "    def test_ord_taut_const(self):\n"
                "        self.assertLess(1, 2)\n",
                encoding="utf-8",
            )
            (tmp_root / "harness.py").write_text(
                "def run(use_mock=False):\n    return use_mock\n",
                encoding="utf-8",
            )
            violations = audit_ast_integrity(tmp_root)
            joined = "\n".join(violations)
            self.assertIn("Forbidden import", joined)
            self.assertIn("Empty/pass/return-only", joined)
            self.assertIn("Tautological assertion", joined)
            self.assertIn("test_ord_taut_same", joined)
            self.assertIn("test_ord_taut_const", joined)
            self.assertIn("Forbidden skip decorator", joined)
            self.assertIn("Duplicate AST body", joined)
            self.assertIn("Forbidden fallback parameter", joined)


class SelfTestProbeCacheBehavior(unittest.TestCase):
    """3. ProbeCache memoization, disk reload, XDG_DATA_HOME isolation, non-zero capture, cleanup."""

    def test_selftest_probe_cache_memoizes_and_reloads_from_disk_and_injects_xdg(self) -> None:
        with tempfile.TemporaryDirectory(prefix="dracokith_cache_test_") as tmp:
            tmp_path = pathlib.Path(tmp)
            cache_dir = tmp_path / "cache"
            counter_file = tmp_path / "counter.txt"
            xdg_dump = tmp_path / "xdg_seen.txt"
            script_path = tmp_path / "probe_script.py"
            script_path.write_text(
                "import os, pathlib, sys\n"
                "c = pathlib.Path(sys.argv[1])\n"
                "n = int(c.read_text()) + 1 if c.exists() else 1\n"
                "c.write_text(str(n))\n"
                "pathlib.Path(sys.argv[2]).write_text(os.environ.get('XDG_DATA_HOME', '') + '|' + os.environ.get('HOME', ''))\n"
                "print(f'run={n}')\n",
                encoding="utf-8",
            )

            cache1 = ProbeCache(cache_dir=cache_dir)
            env = cache1.build_isolated_xdg_env("unit_key_a")
            self.assertTrue(env["XDG_DATA_HOME"].startswith(str(cache_dir)))
            self.assertEqual(env.get("HOME"), os.environ.get("HOME"))

            cmd = (sys.executable, "-B", str(script_path), str(counter_file), str(xdg_dump))
            r1 = cache1.run_cached_command("key_a", cmd, cwd=tmp_path, env=env)
            self.assertEqual(r1.returncode, 0)
            self.assertFalse(r1.from_cache)
            self.assertEqual(r1.stdout.strip(), "run=1")

            # Calling same key 5 more times in-memory MUST NOT re-execute subprocess.
            for _ in range(5):
                rx = cache1.run_cached_command("key_a", cmd, cwd=tmp_path, env=env)
                self.assertTrue(rx.from_cache)
                self.assertEqual(rx.stdout.strip(), "run=1")
            self.assertEqual(int(counter_file.read_text()), 1)

            # Verify XDG_DATA_HOME was injected while HOME was preserved.
            seen_xdg, seen_home = xdg_dump.read_text().split("|", 1)
            self.assertIn(str(cache_dir), seen_xdg)
            self.assertEqual(seen_home, os.environ.get("HOME", ""))

            # Fresh ProbeCache sharing same cache_dir reloads key_a from disk without re-executing!
            cache2 = ProbeCache(cache_dir=cache_dir)
            r_disk = cache2.run_cached_command("key_a", cmd, cwd=tmp_path, env=env)
            self.assertTrue(r_disk.from_cache)
            self.assertEqual(int(counter_file.read_text()), 1)

            # Distinct key executes once more -> counter == 2.
            r_b = cache2.run_cached_command("key_b", cmd, cwd=tmp_path, env=env)
            self.assertFalse(r_b.from_cache)
            self.assertEqual(int(counter_file.read_text()), 2)

            # Non-zero exit code is captured cleanly without crashing cache machinery.
            r_fail = cache2.run_cached_command(
                "key_nonzero",
                (sys.executable, "-B", "-c", "import sys; sys.stderr.write('boom'); sys.exit(7)"),
                cwd=tmp_path,
            )
            self.assertEqual(r_fail.returncode, 7)
            self.assertIn("boom", r_fail.stderr)

            # B-H06: _safe_key must be collision-resistant and immune to '..' path traversal.
            self.assertEqual(_safe_key("combat_stage0_solo"), "combat_stage0_solo")
            self.assertEqual(_safe_key("combat-ux"), "combat-ux")
            distinct_keys = {_safe_key(""), _safe_key("empty"), _safe_key("///")}
            self.assertEqual(len(distinct_keys), 3)
            self.assertNotEqual(_safe_key("../escape_attempt"), _safe_key(".._escape_attempt"))
            self.assertNotEqual(_safe_key(".."), "..")
            dotdot_xdg = pathlib.Path(cache2.build_isolated_xdg_env("..")["XDG_DATA_HOME"]).resolve()
            self.assertEqual(dotdot_xdg.parent, (cache_dir / "xdg").resolve())

    def test_selftest_ephemeral_probe_cache_cleanup_removes_temp_dir(self) -> None:
        old_env = os.environ.pop("DRACOKITH_E2E_CACHE_DIR", None)
        try:
            ephemeral = ProbeCache()
            temp_path = ephemeral.cache_dir
            self.assertTrue(temp_path.is_dir())
            self.assertFalse(str(temp_path).startswith(str(REPO_ROOT)))
            ephemeral.cleanup()
            self.assertFalse(temp_path.exists())
        finally:
            if old_env is not None:
                os.environ["DRACOKITH_E2E_CACHE_DIR"] = old_env


class SelfTestValidatorDefectSensitivity(unittest.TestCase):
    """4. Positive & negative mutation tests proving every validator catches real defects."""

    def test_selftest_probe_schema_and_hud_budget_positive_and_negative(self) -> None:
        valid = _make_valid_combat_probe(scenario="combat_stage0_solo", stage=0, party_count=1)
        assert_probe_schema_and_pass(valid, "combat_stage0_solo", is_combat=True)
        assert_combat_hud_budgets(valid)
        assert_stage_progressive_disclosure(valid, expected_stage=0, expected_party_count=1)

        # Every single budget/schema corruption below MUST raise AssertionError!
        corruptions: list[tuple[str, dict[str, Any]]] = [
            ("viewport_root_0.719", {**valid, "open_stage_ratio_root": 0.719}),
            ("viewport_exec_0.879", {**valid, "open_stage_ratio_executing": 0.879}),
            ("exec_not_greater_than_root", {**valid, "open_stage_ratio_root": 0.90, "open_stage_ratio_executing": 0.90}),
            ("primary_buttons_6", {**valid, "primary_root_buttons": 6}),
            ("primary_buttons_0", {**valid, "primary_root_buttons": 0}),
            ("total_buttons_11", {**valid, "total_root_buttons": 11}),
            ("total_less_than_primary", {**valid, "primary_root_buttons": 5, "total_root_buttons": 4}),
            ("top_chrome_54.1", {**valid, "top_chrome_px": 54.1}),
            ("bottom_chrome_160.1", {**valid, "bottom_chrome_px": 160.1}),
            ("permanent_sidebars_true", {**valid, "has_permanent_sidebars": True}),
            ("passed_false", {**valid, "passed": False}),
            ("non_empty_errors", {**valid, "errors": ["layout overflow"]}),
            ("wrong_scenario", {**valid, "scenario": "other_scenario"}),
            ("details_not_dict", {**valid, "details": ["not-a-dict"]}),
            ("bool_trap_party_count", {**valid, "party_count": True}),
            ("bool_trap_primary_buttons", {**valid, "primary_root_buttons": True}),
            ("bool_trap_open_stage", {**valid, "open_stage_ratio_root": True}),
        ]
        for label, bad_payload in corruptions:
            with self.assertRaises(AssertionError, msg=f"Validator failed to reject {label}"):
                assert_probe_schema_and_pass(bad_payload, "combat_stage0_solo", is_combat=True)

        # Missing ANY of the 21 contracted top-level keys MUST raise AssertionError.
        for key in PROBE_REQUIRED_KEYS:
            missing_key_payload = dict(valid)
            del missing_key_payload[key]
            with self.assertRaises(AssertionError, msg=f"Validator failed to reject missing key {key}"):
                assert_probe_schema_and_pass(missing_key_payload, "combat_stage0_solo", is_combat=True)

        # Non-combat probes tolerate None for combat-only telemetry fields, while combat probes reject None.
        non_combat_nullable = {
            **valid,
            "scenario": "campaign_full_arc",
            "ui_state_root": None,
            "primary_root_buttons": None,
            "total_root_buttons": None,
            "open_stage_ratio_root": None,
            "open_stage_ratio_executing": None,
            "top_chrome_px": None,
            "bottom_chrome_px": None,
        }
        assert_probe_schema_and_pass(non_combat_nullable, "campaign_full_arc", is_combat=False)
        with self.assertRaises(AssertionError):
            assert_probe_schema_and_pass(non_combat_nullable, "campaign_full_arc", is_combat=True)

        # B-H01: Non-combat probes MUST reject leaked combat-HUD visibility flags and non-None layout metrics.
        for label, bad_non_combat in (
            ("non_combat_back_row_true", {**non_combat_nullable, "back_row_visible": True}),
            ("non_combat_vent_pill_true", {**non_combat_nullable, "reserve_vent_pill_visible": True}),
            ("non_combat_strain_pill_true", {**non_combat_nullable, "strain_pill_visible": True}),
            ("non_combat_dragon_cmd_true", {**non_combat_nullable, "dragon_cmd_visible": True}),
            ("non_combat_ui_state_corrupt", {**non_combat_nullable, "ui_state_root": "CORRUPT_STATE"}),
            ("non_combat_zero_ratio_root", {**non_combat_nullable, "open_stage_ratio_root": 0.0}),
            ("non_combat_zero_ratio_exec", {**non_combat_nullable, "open_stage_ratio_executing": 0.0}),
            ("non_combat_zero_buttons", {**non_combat_nullable, "primary_root_buttons": 0}),
        ):
            with self.assertRaises(AssertionError, msg=f"Non-combat validator failed to reject {label}"):
                assert_probe_schema_and_pass(bad_non_combat, "campaign_full_arc", is_combat=False)

        # Direct bool-trap checks on numeric helpers.
        with self.assertRaises(AssertionError):
            assert_int_not_bool(True, "bool_int")
        with self.assertRaises(AssertionError):
            assert_number_not_bool(False, "bool_num")

    def test_selftest_progressive_disclosure_negative_leakage_checks(self) -> None:
        s0 = _make_valid_combat_probe(scenario="combat_stage0_solo", stage=0, party_count=1)
        assert_stage_progressive_disclosure(s0, expected_stage=0, expected_party_count=1)
        # Stage 0 with empty completed_beats [] is ALSO valid per spec tolerance.
        s0_empty_beats = {**s0, "completed_beats": []}
        assert_stage_progressive_disclosure(s0_empty_beats, expected_stage=0, expected_party_count=1)

        bad_stage0_cases = [
            ("s0_wrong_stage_index", {**s0, "stage_index": 5}),
            ("s0_dragon_visible", {**s0, "dragon_cmd_visible": True}),
            ("s0_strain_visible", {**s0, "strain_pill_visible": True}),
            ("s0_back_row_visible", {**s0, "back_row_visible": True}),
            ("s0_vent_pill_visible", {**s0, "reserve_vent_pill_visible": True}),
            ("s0_leaked_beat01", {**s0, "completed_beats": ["beat_00_valley_arrival", "beat_01_recruit_torin"]}),
            ("s0_leaked_haven", {**s0, "unlocked_zones": ["zone_pastoral_valley", "zone_frontier_haven"]}),
            ("s0_leaked_unknown_zone", {**s0, "unlocked_zones": ["zone_pastoral_valley", "zone_invented"]}),
            ("s0_leaked_dragon_flag", {**s0, "unlocked_features": ["feature_basic_combat", "feature_hero_skills", "feature_dragon_loom"]}),
            ("s0_leaked_scan_flag", {**s0, "unlocked_features": ["feature_basic_combat", "feature_hero_skills", "feature_scan_codex"]}),
            ("s0_leaked_cozy_flag", {**s0, "unlocked_features": ["feature_basic_combat", "feature_hero_skills", "feature_cozy_loops"]}),
        ]
        for label, bad in bad_stage0_cases:
            with self.assertRaises(AssertionError, msg=f"Stage 0 disclosure failed to catch {label}"):
                assert_stage_progressive_disclosure(bad, expected_stage=0, expected_party_count=1)

        # Stage 1 future beat leak & wrong stage_index MUST fail!
        s1 = _make_valid_combat_probe(scenario="combat_stage1_duo", stage=1, party_count=2)
        assert_stage_progressive_disclosure(s1, expected_stage=1, expected_party_count=2)
        with self.assertRaises(AssertionError):
            assert_stage_progressive_disclosure(
                {**s1, "completed_beats": [*s1["completed_beats"], "beat_03_recruit_brenna_reserve"]},
                expected_stage=1,
                expected_party_count=2,
            )
        with self.assertRaises(AssertionError):
            assert_stage_progressive_disclosure({**s1, "stage_index": 2}, expected_stage=1, expected_party_count=2)

        # Stage 3 missing back_row_visible=True, leaking beat_05, premature cozy/garbage flags, or empty beats MUST fail!
        s3 = _make_valid_combat_probe(scenario="combat_stage3_reserve", stage=3, party_count=4)
        assert_stage_progressive_disclosure(s3, expected_stage=3, expected_party_count=4)
        assert_stage_progressive_disclosure({**s3, "reserve_vent_pill_visible": True}, expected_stage=3, expected_party_count=4)
        with self.assertRaises(AssertionError):
            assert_stage_progressive_disclosure({**s3, "back_row_visible": False}, expected_stage=3, expected_party_count=4)
        with self.assertRaises(AssertionError):
            assert_stage_progressive_disclosure(
                {**s3, "completed_beats": [*s3["completed_beats"], "beat_05_recruit_nyssa_bond"]},
                expected_stage=3,
                expected_party_count=4,
            )
        with self.assertRaises(AssertionError):
            assert_stage_progressive_disclosure(
                {**s3, "completed_beats": []},
                expected_stage=3,
                expected_party_count=4,
            )
        with self.assertRaises(AssertionError):
            assert_stage_progressive_disclosure(
                {**s3, "unlocked_features": [*s3["unlocked_features"], "feature_cozy_loops"]},
                expected_stage=3,
                expected_party_count=4,
            )
        with self.assertRaises(AssertionError):
            assert_stage_progressive_disclosure(
                {**s3, "unlocked_features": [*s3["unlocked_features"], "feature_invented_garbage"]},
                expected_stage=3,
                expected_party_count=4,
            )

        # Stage 4 valid vs Ruins premature leak or Haven missing!
        s4 = _make_valid_combat_probe(scenario="combat_stage4_juno", stage=4, party_count=5)
        assert_stage_progressive_disclosure(s4, expected_stage=4, expected_party_count=5)
        with self.assertRaises(AssertionError):
            assert_stage_progressive_disclosure(
                {**s4, "unlocked_zones": [*s4["unlocked_zones"], "zone_ancient_ruins"]},
                expected_stage=4,
                expected_party_count=5,
            )
        with self.assertRaises(AssertionError):
            assert_stage_progressive_disclosure(
                {**s4, "unlocked_zones": ["zone_pastoral_valley"]},
                expected_stage=4,
                expected_party_count=5,
            )

    def test_selftest_story_beats_and_pack_valley_scout_defect_sensitivity(self) -> None:
        ws, heroes, aspects, mentors = _make_valid_story_beats_fixtures()
        ordered = assert_story_beats_contract(ws, heroes, aspects, mentors)
        self.assertEqual(tuple(b["id"] for b in ordered), CANONICAL_STORY_BEAT_IDS)

        # Cyclic DAG must fail!
        ws_cycle = copy.deepcopy(ws)
        ws_cycle["story_beats"][1]["prerequisite_beat_ids"] = ["beat_02_recruit_lyra_loom"]
        with self.assertRaises(AssertionError):
            assert_story_beats_contract(ws_cycle, heroes, aspects, mentors)

        # Unknown feature flag must fail!
        ws_bad_flag = copy.deepcopy(ws)
        ws_bad_flag["story_beats"][0]["unlocks_feature_flags"].append("feature_invented_flag")
        with self.assertRaises(AssertionError):
            assert_story_beats_contract(ws_bad_flag, heroes, aspects, mentors)

        # Duplicate recruit_hero_id must fail!
        ws_dup_hero = copy.deepcopy(ws)
        ws_dup_hero["story_beats"][2]["recruit_hero_id"] = "hero_torin"
        with self.assertRaises(AssertionError):
            assert_story_beats_contract(ws_dup_hero, heroes, aspects, mentors)

        # Null unlocks_feature_flags MUST raise AssertionError (never uncaught TypeError)!
        ws_null_flags = copy.deepcopy(ws)
        ws_null_flags["story_beats"][5]["unlocks_feature_flags"] = None
        with self.assertRaises(AssertionError):
            assert_story_beats_contract(ws_null_flags, heroes, aspects, mentors)

        # PascalCase trigger_type normalization
        self.assertEqual(normalize_snake_enum("OnZoneEnter"), "on_zone_enter")
        self.assertEqual(normalize_snake_enum("on_pack_defeated"), "on_pack_defeated")

        # pack_valley_scout valid (par_rounds=2 and par_rounds=3) vs invalid (par 0, par 5, missing hero_kael, etc.).
        enemies_valid = {
            "enemies": [{"id": "enemy_thorn_boar", "is_boss": False, "stats": {"hp": 310}}],
            "encounter_packs": [
                {
                    "id": "pack_valley_scout",
                    "zone_id": "zone_pastoral_valley",
                    "pack_level": 8,
                    "par_rounds": 3,
                    "is_boss_encounter": False,
                    "enemy_ids": ["enemy_thorn_boar"],
                }
            ],
        }
        assert_pack_valley_scout_contract(enemies_valid, heroes)

        for label, mut in (
            ("pack_level_2_instant_clear", {"pack_level": 2}),
            ("par_rounds_0", {"par_rounds": 0}),
            ("par_rounds_5_boss_scale", {"par_rounds": 5}),
            ("two_enemies", {"enemy_ids": ["enemy_thorn_boar", "enemy_thorn_boar"]}),
            ("boss_encounter", {"is_boss_encounter": True}),
            ("wrong_zone", {"zone_id": "zone_ancient_ruins"}),
        ):
            bad_e = copy.deepcopy(enemies_valid)
            bad_e["encounter_packs"][0].update(mut)
            with self.assertRaises(AssertionError, msg=f"pack_valley_scout failed to reject {label}"):
                assert_pack_valley_scout_contract(bad_e, heroes)

        # Missing hero_kael must raise AssertionError (not raw KeyError).
        heroes_no_kael = {"heroes": [h for h in heroes["heroes"] if h["id"] != "hero_kael"]}
        with self.assertRaises(AssertionError):
            assert_pack_valley_scout_contract(enemies_valid, heroes_no_kael)

    def test_selftest_tab_conflict_gitignore_markdown_and_leak_validators(self) -> None:
        # project.godot Tab conflict
        good_actions = {"cycle_leader_next": {"keycodes": {82}, "joy_buttons": {10}}}
        assert_project_godot_tab_conflict_resolved(good_actions)

        bad_actions = {"cycle_leader_next": {"keycodes": {GODOT_KEY_TAB, 82}, "joy_buttons": {10}}}
        with self.assertRaises(AssertionError):
            assert_project_godot_tab_conflict_resolved(bad_actions)

        # Overriding ui_focus_next without KEY_TAB also resolves collision.
        override_actions = {
            "ui_focus_next": {"keycodes": {4194321}},
            "cycle_leader_next": {"keycodes": {GODOT_KEY_TAB}},
        }
        assert_project_godot_tab_conflict_resolved(override_actions)

        # .gitignore
        assert_gitignore_protects_agents("# comments\nbin/\n.agents/\n")
        with self.assertRaises(AssertionError):
            assert_gitignore_protects_agents("# .agents/\nbin/\n")

        # Markdown hygiene & Godot leaks
        good_md = "# Title\n" + ("Valid content line.\n" * 35)
        assert_markdown_hygiene(good_md, "good.md")
        with self.assertRaises(AssertionError):
            assert_markdown_hygiene(good_md + "TODO: finish this\n", "todo.md")
        with self.assertRaises(AssertionError):
            assert_markdown_hygiene(good_md + "```csharp\nint x = 1;\n", "fence.md")

        assert_no_godot_runtime_leaks(
            "[SMOKE TEST PASS]\n[HEADLESS CLI ERROR] invalid scenario\n[HEADLESS E2E PROBE ERROR] bad path\nAll checks ok.",
            "clean",
        )
        for bad_log in (
            "SCRIPT ERROR: invalid call",
            "ERROR: Failed to bind combat target",
            "ERROR: 12 ObjectDB instances leaked at exit",
            'WARNING: 4 RIDs of type "Mesh" were leaked.',
            "WARNING: 12 Orphan StringName: combat_hud",
            "WARNING: 3 resources still in use at exit",
            "System.InvalidOperationException: invalid combat state",
            "Unhandled exception. System.NullReferenceException",
            "[E2E PROBE FAIL] scenario=combat_stage0_solo",
        ):
            with self.assertRaises(AssertionError, msg=f"Leak detector missed: {bad_log}"):
                assert_no_godot_runtime_leaks(bad_log, "leaky")

    def test_selftest_doc_regexes_support_markdown_tables_and_reject_baseline_false_positives(self) -> None:
        # Doc 08 Markdown table anti-pattern format passes cleanly
        doc08_table = "| **10** | Live-Service Extraction | Avoid |\n"
        assert_semantic_patterns(
            doc08_table,
            [("10 anti-pattern blacklist", r"(\|\s*\*\*10\*\*\s*\||10\s+failure\s+modes|^\s*10\.\s+)")],
            "doc08_table",
        )

        # Multi-line Spec 04 Markdown table & heading format passes cleanly
        spec04_table = (
            "| Metric | Budget |\n"
            "| Primary Root Actions | <= 5 |\n"
            "| Top Strip | <= 54px |\n"
            "| Bottom Strip | <= 160px |\n"
            "### Stage 0\n"
            "Solo Kael begins in Pastoral Valley.\n"
        )
        assert_semantic_patterns(
            spec04_table,
            [
                ("<= 5 primary", r"((<=?\s*5|\u2264\s*5|4[\u2013-]5).{0,60}(primary|action|command|button)|(primary|root).{0,60}(<=?\s*5|\u2264\s*5|4[\u2013-]5))"),
                ("54px", r"54\s*px"),
                ("160px", r"160\s*px"),
                ("Stage 0 cross-line", r"(stage\s*0|beat_00)[\s\S]{0,250}?(kael|solo)"),
            ],
            "spec04_table",
        )

        # Baseline 366794a false-positive traps MUST be rejected by tightened word-boundary regexes
        baseline_traps = [
            ("Interactive != Act I", "Dysin Interactive Corp.", r"\bact\s+i\b"),
            ("ESRB Teen != scan", "targeting an ESRB Teen rating", r"(\bsquare\b.{0,60}\bscan\b|\bfree\s+enemy\s+scan\b)"),
            ("Suikoden...Breath != HUD restraint", "Suikoden inspired Breath of Fire", r"\b(hud|ui)\b.{0,80}\b(restraint|uncluttered)\b"),
            ("1.65x != 1..6 party size", "Thermal Gale deals 1.65x magic damage.", r"(\bvariable\s+party\s+size\b|\b1\s*(?:\.\.|–|-|to)\s*6\b)"),
        ]
        for label, sample, pat in baseline_traps:
            with self.assertRaises(AssertionError, msg=f"Regex falsely matched baseline trap: {label}"):
                assert_semantic_patterns(sample, [(label, pat)], label)


class SelfTestCliAndRepoHygiene(unittest.TestCase):
    """5 & 6. CLI flags, --self-test --json-report, run_e2e.sh syntax/mode, zero bytecode, source-only core_probe."""

    def test_selftest_cli_list_and_invalid_args_exit_codes(self) -> None:
        out_buf = io.StringIO()
        with redirect_stdout(out_buf):
            rc_list = runner.main(["--list"])
        self.assertEqual(rc_list, 0)
        self.assertIn("Grand Total=254", out_buf.getvalue())
        self.assertEqual(len(CANONICAL_FEATURE_FLAG_VALUES), 13)

        t5_buf = io.StringIO()
        with redirect_stdout(t5_buf):
            rc_t5 = runner.main(["--tier", "5", "--list"])
        self.assertEqual(rc_t5, 0)
        self.assertIn("Tier 5=9", t5_buf.getvalue())
        self.assertIn("Grand Total=9", t5_buf.getvalue())

        for bad_argv in (
            ["--tier", "99"],
            ["--feature", "F99"],
            ["--self-test", "--tier", "99"],
            ["--self-test", "--feature", "F99"],
        ):
            err_buf = io.StringIO()
            with redirect_stderr(err_buf):
                rc = runner.main(bad_argv)
            self.assertEqual(rc, 2, f"Expected exit code 2 for {bad_argv}, got {rc}")

    def test_selftest_json_report_written_for_selftest_mode(self) -> None:
        with tempfile.TemporaryDirectory(prefix="dracokith_selftest_json_") as tmp:
            tmp_path = pathlib.Path(tmp)
            mini_dir = tmp_path / "mini_selftest"
            mini_dir.mkdir(parents=True)
            (mini_dir / "test_mini.py").write_text(
                "import unittest\n"
                "class MiniTest(unittest.TestCase):\n"
                "    def test_one(self):\n"
                "        self.assertEqual(len('dracokith'), 9)\n",
                encoding="utf-8",
            )
            report_path = tmp_path / "reports" / "selftest_report.json"
            out_buf = io.StringIO()
            with redirect_stdout(out_buf):
                rc = runner._run_selftest(verbose=False, json_report=str(report_path), start_dir=mini_dir)
            self.assertEqual(rc, 0)
            self.assertTrue(report_path.is_file(), "JSON report was not created in --self-test mode")
            parsed = json.loads(report_path.read_text(encoding="utf-8"))
            self.assertEqual(parsed["mode"], "self-test")
            self.assertEqual(parsed["total"], 1)
            self.assertEqual(parsed["passed"], 1)
            self.assertEqual(parsed["failures"], 0)
            self.assertTrue(parsed["was_successful"])
            self.assertEqual(len(parsed["tests"]), 1)

    def test_selftest_run_e2e_script_executable_and_valid_bash(self) -> None:
        script = REPO_ROOT / "scripts" / "run_e2e.sh"
        self.assertTrue(script.is_file(), "scripts/run_e2e.sh missing")
        mode = script.stat().st_mode
        self.assertTrue(bool(mode & stat.S_IXUSR), "scripts/run_e2e.sh is not executable")
        proc = subprocess.run(["bash", "-n", str(script)], capture_output=True, text=True, check=False)
        self.assertEqual(proc.returncode, 0, proc.stderr)

    def test_selftest_zero_bytecode_and_source_only_core_probe(self) -> None:
        bytecode = list(E2E_ROOT.rglob("__pycache__")) + list(E2E_ROOT.rglob("*.pyc"))
        self.assertEqual(bytecode, [], f"Bytecode pollution under tests/e2e: {bytecode}")

        probe_dir = E2E_ROOT / "probes" / "core_probe"
        self.assertTrue((probe_dir / "Program.cs").is_file(), "core_probe/Program.cs missing")
        probe_files = sorted(p.name for p in probe_dir.iterdir())
        self.assertEqual(probe_files, ["Program.cs"], f"core_probe must be source-only, found: {probe_files}")
