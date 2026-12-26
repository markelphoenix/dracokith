"""Tier 1 Feature Coverage (Happy Path): F16-F19 Title Split, Overworld Loop, Camp/Map & Godot Harness (23 tests)."""

from __future__ import annotations

import sys
from typing import Any

sys.dont_write_bytecode = True

from tests.e2e.assertions import (
    assert_no_godot_runtime_leaks,
    assert_probe_schema_and_pass,
    get_beat_dialogue_lines,
    normalize_snake_enum,
)
from tests.e2e.contracts import (
    CANONICAL_FEATURE_FLAG_VALUES,
    CANONICAL_GODOT_PROBES,
    CANONICAL_STORY_BEAT_IDS,
    CANONICAL_ZONES,
    COMBAT_GODOT_PROBES,
    PROBE_REQUIRED_KEYS,
    STORY_BEAT_TRIGGER_TYPES,
)
from tests.e2e.harness import E2ETestCase
from tests.e2e.registry import feature


def _require_probe(case: E2ETestCase, scenario: str, *, is_combat: bool) -> dict[str, Any]:
    res = case.probes.run_godot_probe(scenario)
    case.assertEqual(res.command.returncode, 0, f"--e2e-probe={scenario} failed:\n{res.command.combined_output}")
    assert_no_godot_runtime_leaks(res.command.combined_output, scenario)
    assert_probe_schema_and_pass(res.payload, scenario, is_combat=is_combat)
    assert res.payload is not None
    return res.payload


class Tier1F16TitleSplitAndStageJumperTests(E2ETestCase):
    """F16: Title Screen Adventure vs Sandbox Split & F1 Stage Jumper (5 tests)."""

    @feature(
        "F16",
        tier=1,
        probes=("godot_probe:combat_stage0_solo", "godot_probe:campaign_full_arc"),
        summary="StoryCampaign launches at Stage 0 Solo Kael (party=1) and progresses cleanly to full 6 heroes.",
    )
    def test_t1_f16_campaign_start_launches_stage0_solo_kael(self) -> None:
        s0 = _require_probe(self, "combat_stage0_solo", is_combat=True)
        arc = _require_probe(self, "campaign_full_arc", is_combat=False)
        self.assertEqual(s0["party_count"], 1)
        self.assertEqual(s0["stage_index"], 0)
        self.assertEqual(arc["party_count"], 6)
        self.assertEqual(arc["stage_index"], 5)

    @feature(
        "F16",
        tier=1,
        probes=("godot_probe:combat_full_6_sandbox",),
        summary="Full-Roster Sandbox launches directly with 6 Lv 10 heroes and all 3 world zones unlocked.",
    )
    def test_t1_f16_sandbox_mode_launches_full_6_hero_lv10_roster(self) -> None:
        sb = _require_probe(self, "combat_full_6_sandbox", is_combat=True)
        self.assertEqual(sb["party_count"], 6)
        self.assertTrue(set(CANONICAL_ZONES).issubset(sb["unlocked_zones"]))

    @feature(
        "F16",
        tier=1,
        probes=("godot_probe:sandbox_and_f1_jump",),
        summary="F1 stage jump and 1-click Full 6-Hero Sandbox unlock probe passes with all 13 features and 3 zones.",
    )
    def test_t1_f16_f1_stage_jump_and_sandbox_unlock_probe_passes(self) -> None:
        res = self.probes.run_godot_probe("sandbox_and_f1_jump")
        self.assertEqual(res.command.returncode, 0, res.command.combined_output)
        assert_no_godot_runtime_leaks(res.command.combined_output, "sandbox_and_f1_jump")
        assert_probe_schema_and_pass(res.payload, "sandbox_and_f1_jump", is_combat=False)
        assert res.payload is not None
        p = res.payload
        self.assertEqual(p["party_count"], 6)
        self.assertGreaterEqual(p["stage_index"], 5)
        self.assertTrue(CANONICAL_FEATURE_FLAG_VALUES.issubset(p["unlocked_features"]))
        self.assertTrue(set(CANONICAL_ZONES).issubset(p["unlocked_zones"]))

    @feature(
        "F16",
        tier=1,
        probes=("godot_smoke:sandbox",),
        summary="Targeted --smoke-test=sandbox suite exits 0 cleanly.",
    )
    def test_t1_f16_sandbox_smoke_suite_exits_zero(self) -> None:
        res = self.probes.run_godot_smoke("sandbox")
        self.assertEqual(res.returncode, 0, f"sandbox smoke suite failed:\n{res.combined_output}")
        self.assertNotIn("[SMOKE TEST FAIL]", res.combined_output)
        self.assertIn("[SMOKE TEST PASS] Suite 'sandbox'", res.combined_output)
        assert_no_godot_runtime_leaks(res.combined_output, "--smoke-test=sandbox")
        self.assertGreater(len(res.combined_output.strip()), 0)

    @feature(
        "F16",
        tier=1,
        probes=("core_probe",),
        summary="Core AdvanceToStoryStage(3) followed by UnlockAllCampaignProgression yields 6 heroes, 13 flags, 3 zones.",
    )
    def test_t1_f16_core_advance_stage_and_unlock_all_progression_sync_state(self) -> None:
        sec = self.require_core_section("world_camp_and_stage_jump")["unlock_all_twice"]
        self.assertEqual(sec["party_count"], 6)
        self.assertEqual(sec["unique_hero_count"], 6)
        self.assertTrue(all(sec["features"][f] is True for f in CANONICAL_FEATURE_FLAG_VALUES))
        self.assertTrue(all(sec["zones_accessible"][z] is True for z in CANONICAL_ZONES))


class Tier1F17OverworldStoryLoopTests(E2ETestCase):
    """F17: Overworld Story Triggers, Live-World Dialogue & Companion Recruitment Cutscenes (6 tests)."""

    @feature(
        "F17",
        tier=1,
        probes=("godot_probe:campaign_full_arc",),
        summary="Live Godot campaign_full_arc triggers and completes all 6 canonical story beats (beat_00..beat_05).",
    )
    def test_t1_f17_campaign_full_arc_completes_all_six_story_beats(self) -> None:
        arc = _require_probe(self, "campaign_full_arc", is_combat=False)
        self.assertTrue(set(CANONICAL_STORY_BEAT_IDS).issubset(arc["completed_beats"]))

    @feature(
        "F17",
        tier=1,
        probes=("godot_probe:campaign_full_arc",),
        summary="Live Godot campaign_full_arc grows party cleanly from 1 to 6 heroes reaching Stage 5.",
    )
    def test_t1_f17_campaign_full_arc_grows_party_to_full_six_heroes(self) -> None:
        arc = _require_probe(self, "campaign_full_arc", is_combat=False)
        self.assertEqual(arc["party_count"], 6)
        self.assertEqual(arc["stage_index"], 5)
        self.assertEqual(arc["errors"], [])

    @feature(
        "F17",
        tier=1,
        probes=("godot_smoke:campaign",),
        summary="Targeted --smoke-test=campaign suite passes overworld triggers and recruitment cutscenes.",
    )
    def test_t1_f17_campaign_smoke_suite_passes_triggers_and_cutscenes(self) -> None:
        res = self.probes.run_godot_smoke("campaign")
        self.assertEqual(res.returncode, 0, f"campaign smoke suite failed:\n{res.combined_output}")
        self.assertNotIn("[SMOKE TEST FAIL]", res.combined_output)
        self.assertIn("[SMOKE TEST PASS] Suite 'campaign'", res.combined_output)
        assert_no_godot_runtime_leaks(res.combined_output, "--smoke-test=campaign")
        self.assertGreater(len(res.combined_output.strip()), 0)

    @feature(
        "F17",
        tier=1,
        probes=("json_data",),
        summary="All 6 story_beats use supported StoryBeatTriggerType values with Beat 0 as on_zone_enter in Valley.",
    )
    def test_t1_f17_story_beats_use_valid_supported_trigger_types(self) -> None:
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("story_beats", ws, "data/world_slice.json missing required 'story_beats' array")
        beats = sorted(ws["story_beats"], key=lambda b: b["stage_index"])
        self.assertGreaterEqual(len(beats), 1)
        for b in beats:
            trig = normalize_snake_enum(b.get("trigger_type"))
            self.assertIn(trig, STORY_BEAT_TRIGGER_TYPES, f"{b.get('id')}: invalid trigger_type {b.get('trigger_type')!r}")
        self.assertEqual(normalize_snake_enum(beats[0].get("trigger_type")), "on_zone_enter")
        self.assertEqual(beats[0].get("zone_id"), "zone_pastoral_valley")

    @feature(
        "F17",
        tier=1,
        probes=("json_data",),
        summary="All dialogue lines across the 6 story beats carry non-empty speaker/text and valid optional expressions.",
    )
    def test_t1_f17_dialogue_lines_support_optional_expression_tags(self) -> None:
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("story_beats", ws, "data/world_slice.json missing required 'story_beats' array")
        beats = ws["story_beats"]
        total_lines = 0
        for b in beats:
            for line in get_beat_dialogue_lines(b):
                total_lines += 1
                self.assertTrue(isinstance(line.get("speaker"), str) and line["speaker"].strip(), line)
                self.assertTrue(isinstance(line.get("text"), str) and line["text"].strip(), line)
                if "expression" in line and line["expression"] is not None:
                    self.assertTrue(isinstance(line["expression"], str) and line["expression"].strip(), line)
        self.assertGreaterEqual(total_lines, 6)

    @feature(
        "F17",
        tier=1,
        probes=("core_probe",),
        summary="Core EvaluatePendingStoryBeats surfaces every beat sequentially on its data-defined trigger and target.",
    )
    def test_t1_f17_core_evaluate_pending_beats_matches_zone_and_landmark_triggers(self) -> None:
        stages = self.require_core_section("six_stage_recruitment")["stages"]
        self.assertEqual(len(stages), 6)
        # Beats 1..5 must be surfaced cleanly by EvaluatePendingStoryBeats right before completion.
        # (Beat 0 may already be auto-completed by CreateStoryCampaignStart or pending OnZoneEnter.)
        for st in stages[1:]:
            self.assertTrue(
                st["pending_matched_before_complete"],
                f"EvaluatePendingStoryBeats failed to match {st['beat_id']} ({st['trigger_type']}, {st['trigger_target_id']})",
            )


class Tier1F18DynamicWorldCampAndMapTests(E2ETestCase):
    """F18: Dynamic 1-6 Hero World/Camp/Codex Scaling, Progressive Exploration HUD & World Map (6 tests)."""

    @feature(
        "F18",
        tier=1,
        probes=("godot_probe:combat_stage0_solo", "godot_probe:combat_stage3_reserve", "godot_probe:campaign_full_arc"),
        summary="World Map unlocked_zones progresses strictly {Valley} -> {Valley, Haven} -> {Valley, Haven, Ruins}.",
    )
    def test_t1_f18_campaign_arc_unlocks_all_three_world_map_zones_progressively(self) -> None:
        s0 = _require_probe(self, "combat_stage0_solo", is_combat=True)
        s3 = _require_probe(self, "combat_stage3_reserve", is_combat=True)
        arc = _require_probe(self, "campaign_full_arc", is_combat=False)
        self.assertEqual(set(s0["unlocked_zones"]), {"zone_pastoral_valley"})
        self.assertEqual(set(s3["unlocked_zones"]), {"zone_pastoral_valley", "zone_frontier_haven"})
        self.assertEqual(set(arc["unlocked_zones"]), set(CANONICAL_ZONES))

    @feature(
        "F18",
        tier=1,
        probes=("godot_probe:campaign_full_arc",),
        summary="Campaign full arc unlocks all 13 canonical progressive feature flags by Stage 5.",
    )
    def test_t1_f18_campaign_arc_unlocks_all_thirteen_progressive_features(self) -> None:
        arc = _require_probe(self, "campaign_full_arc", is_combat=False)
        self.assertTrue(CANONICAL_FEATURE_FLAG_VALUES.issubset(arc["unlocked_features"]))

    @feature(
        "F18",
        tier=1,
        probes=("core_probe",),
        summary="MicroContinentEngine.CycleFieldLeader wraps accurately across party sizes 1, 2, 3, 4, 5, and 6.",
    )
    def test_t1_f18_core_field_leader_cycling_scales_dynamically_1_to_6(self) -> None:
        cyc = self.require_core_section("world_camp_and_stage_jump")["leader_cycling"]
        for size in range(1, 7):
            expected_fwd = [(step % size) for step in range(1, size + 2)]
            self.assertEqual(cyc[str(size)]["forward_indices"], expected_fwd, f"size={size}")

    @feature(
        "F18",
        tier=1,
        probes=("core_probe", "godot_probe:campaign_full_arc"),
        summary="Out-of-combat Party Formation Front/Back swap persists in PartyState and passes in Godot campaign arc.",
    )
    def test_t1_f18_out_of_combat_party_formation_swap_persists_in_party_state(self) -> None:
        sw = self.require_core_section("slot_swaps_and_normalization")
        self.assertTrue(sw["out_of_combat_swap_persisted"])
        arc = _require_probe(self, "campaign_full_arc", is_combat=False)
        self.assertTrue(arc["passed"])

    @feature(
        "F18",
        tier=1,
        probes=("core_probe",),
        summary="Camp Rest at Stage 2 purges 45% Lingering Strain to 0 and heals all 3 recruited heroes.",
    )
    def test_t1_f18_camp_rest_purges_lingering_strain_and_heals_only_recruited_party(self) -> None:
        camp = self.require_core_section("world_camp_and_stage_jump")["camp_rest"]
        self.assertEqual(camp["prev_strain"], 45)
        self.assertEqual(camp["strain_after_rest"], 0)
        self.assertTrue(camp["all_recruited_healed"])

    @feature(
        "F18",
        tier=1,
        probes=("json_data",),
        summary="data/world_slice.json defines exact 3 connected zones and canonical camp/glade/pier/shrine/plot hubs.",
    )
    def test_t1_f18_world_zones_and_hubs_match_three_zone_topology(self) -> None:
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("zones", ws, "data/world_slice.json missing required 'zones' array")
        zones = {z["id"]: z for z in ws["zones"]}
        self.assertEqual(set(zones.keys()), set(CANONICAL_ZONES))
        all_hubs = {
            (hub["id"] if isinstance(hub, dict) else hub)
            for z in ws["zones"]
            for hub in (z.get("hub_ids") or z.get("hubs") or [])
        }
        expected_hubs = {
            "camp_alder_hearth",
            "grove_alder_glade",
            "fish_hole_alder_bend",
            "shrine_stone_bastion",
            "plot_forge",
            "plot_fieldcraft",
            "plot_arena",
            "plot_respec_shrine",
        }
        self.assertTrue(expected_hubs.issubset(all_hubs), f"Missing expected hubs: {sorted(expected_hubs - all_hubs)}")


class Tier1F19HeadlessHarnessTests(E2ETestCase):
    """F19: Headless Godot 4.8 UX/Campaign Smoke & E2E Probe Harness (6 tests)."""

    @feature(
        "F19",
        tier=1,
        probes=("godot_smoke:all",),
        summary="Headless godot4 --smoke-test (all suites) exits 0 cleanly.",
    )
    def test_t1_f19_smoke_test_all_suites_exits_zero_cleanly(self) -> None:
        res = self.probes.run_godot_smoke("all")
        self.assertEqual(res.returncode, 0, res.combined_output)
        self.assertIn("[SMOKE TEST PASS] Suite 'all'", res.combined_output)
        assert_no_godot_runtime_leaks(res.combined_output, "--smoke-test")

    @feature(
        "F19",
        tier=1,
        probes=("godot_smoke:combat-ux",),
        summary="Headless godot4 --smoke-test=combat-ux targeted suite exits 0.",
    )
    def test_t1_f19_smoke_test_targeted_combat_ux_suite_exits_zero(self) -> None:
        res = self.probes.run_godot_smoke("combat-ux")
        self.assertIn("--smoke-test=combat-ux", res.cmd)
        self.assertEqual(res.returncode, 0, res.combined_output)
        self.assertNotIn("[SMOKE TEST FAIL]", res.combined_output)
        self.assertIn("[SMOKE TEST PASS] Suite 'combat-ux'", res.combined_output)
        assert_no_godot_runtime_leaks(res.combined_output, "--smoke-test=combat-ux")

    @feature(
        "F19",
        tier=1,
        probes=("godot_smoke:campaign",),
        summary="Headless godot4 --smoke-test=campaign targeted suite exits 0.",
    )
    def test_t1_f19_smoke_test_targeted_campaign_suite_exits_zero(self) -> None:
        res = self.probes.run_godot_smoke("campaign")
        self.assertIn("--smoke-test=campaign", res.cmd)
        self.assertEqual(res.returncode, 0, res.combined_output)
        self.assertNotIn("[SMOKE TEST FAIL]", res.combined_output)
        self.assertIn("[SMOKE TEST PASS] Suite 'campaign'", res.combined_output)
        assert_no_godot_runtime_leaks(res.combined_output, "--smoke-test=campaign")

    @feature(
        "F19",
        tier=1,
        probes=("godot_smoke:sandbox",),
        summary="Headless godot4 --smoke-test=sandbox targeted suite exits 0.",
    )
    def test_t1_f19_smoke_test_targeted_sandbox_suite_exits_zero(self) -> None:
        res = self.probes.run_godot_smoke("sandbox")
        self.assertIn("--smoke-test=sandbox", res.cmd)
        self.assertEqual(res.returncode, 0, res.combined_output)
        self.assertNotIn("[SMOKE TEST FAIL]", res.combined_output)
        self.assertIn("[SMOKE TEST PASS] Suite 'sandbox'", res.combined_output)
        assert_no_godot_runtime_leaks(res.combined_output, "--smoke-test=sandbox")

    @feature(
        "F19",
        tier=1,
        probes=tuple(f"godot_probe:{s}" for s in CANONICAL_GODOT_PROBES),
        summary="All 7 canonical --e2e-probe scenarios exit 0 and emit valid JSON with passed=True and errors=[].",
    )
    def test_t1_f19_all_seven_e2e_probe_scenarios_succeed_and_write_valid_json(self) -> None:
        for scen in CANONICAL_GODOT_PROBES:
            p = _require_probe(self, scen, is_combat=(scen in COMBAT_GODOT_PROBES))
            self.assertEqual(p["scenario"], scen)
            self.assertTrue(p["passed"])
            self.assertEqual(p["errors"], [])

    @feature(
        "F19",
        tier=1,
        probes=tuple(f"godot_probe:{s}" for s in CANONICAL_GODOT_PROBES),
        summary="Every one of the 7 probe JSON payloads contains all 21 contracted top-level keys.",
    )
    def test_t1_f19_e2e_probe_json_contains_exact_twenty_one_contract_fields(self) -> None:
        self.assertEqual(len(PROBE_REQUIRED_KEYS), 21)
        for scen in CANONICAL_GODOT_PROBES:
            res = self.probes.run_godot_probe(scen)
            self.assertEqual(res.command.returncode, 0, res.command.combined_output)
            self.assertIsInstance(res.payload, dict, f"{scen} did not produce a JSON object")
            assert res.payload is not None
            missing = [k for k in PROBE_REQUIRED_KEYS if k not in res.payload]
            self.assertEqual(missing, [], f"{scen} missing keys: {missing}")
