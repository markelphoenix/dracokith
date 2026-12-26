"""Tier 2 Boundaries & Corner Cases: F04-F08 Core Engine & JSON Data Boundaries (30 tests)."""

from __future__ import annotations

import sys
from collections import deque

sys.dont_write_bytecode = True

from tests.e2e.assertions import assert_pack_valley_scout_contract, assert_str_list
from tests.e2e.contracts import (
    BASELINE_ENCOUNTER_PACKS,
    CANONICAL_FEATURE_FLAG_VALUES,
    CANONICAL_ZONES,
)
from tests.e2e.harness import E2ETestCase
from tests.e2e.registry import feature


class Tier2F04PartySizeBoundariesTests(E2ETestCase):
    """F04 Boundary & Negative Checks (6 tests)."""

    @feature(
        "F04",
        tier=2,
        probes=("core_probe",),
        summary="Swapping Solo Kael (sole living Front hero) into empty Back slot is strictly rejected.",
    )
    def test_t2_f04_swap_forbids_leaving_front_row_completely_empty(self) -> None:
        sw = self.require_core_section("slot_swaps_and_normalization")
        self.assertFalse(sw["solo_can_swap_front_to_empty_back"])
        self.assertFalse(sw["solo_try_swap_front_to_empty_back"])
        self.assertEqual(sw["kael_slot_after_rejected_swap"], 0)
        self.assertTrue(sw["stage3_reserve_lanes_allowed"])
        self.assertTrue(sw["last_front_hero_blocked_from_empty_back"])

    @feature(
        "F04",
        tier=2,
        probes=("core_probe",),
        summary="CanSwapSlots/TrySwapSlots reject empty<->empty, same-slot, negative, and OOB slots, and empty-slot orders fail.",
    )
    def test_t2_f04_swap_rejects_empty_to_empty_and_out_of_bounds_slots(self) -> None:
        sw = self.require_core_section("slot_swaps_and_normalization")
        self.assertFalse(sw["empty_to_empty_can_swap"])
        self.assertFalse(sw["empty_to_empty_try_swap"])
        self.assertFalse(sw["same_slot_can_swap"])
        self.assertFalse(sw["neg_slot_can_swap"])
        self.assertFalse(sw["oob_6_can_swap"])
        self.assertFalse(sw["oob_99_can_swap"])
        self.assertFalse(sw["empty_front_slot_order_success"])

    @feature(
        "F04",
        tier=2,
        probes=("core_probe",),
        summary="Party sizes 1, 2, 3 (0 Back reserves) resolve Front collapse cleanly to Defeat with zero vault/crash.",
    )
    def test_t2_f04_emergency_vault_boundary_zero_back_reserves_causes_defeat(self) -> None:
        ev = self.require_core_section("emergency_vault")
        for size in (1, 2, 3):
            entry = ev[str(size)]
            self.assertEqual(entry["expected_back_reserves"], 0)
            self.assertFalse(entry["should_trigger_vault"], f"size={size}")
            self.assertEqual(entry["outcome_when_no_vault"], "Defeat", f"size={size}")

    @feature(
        "F04",
        tier=2,
        probes=("core_probe",),
        summary="Party size 4 (1 Back reserve) promotes strictly 1 reserve with Rattled and keeps vacant slots -1.",
    )
    def test_t2_f04_emergency_vault_boundary_one_back_reserve_promotes_single_hero(self) -> None:
        e4 = self.require_core_section("emergency_vault")["4"]
        self.assertTrue(e4["should_trigger_vault"])
        self.assertEqual(e4["promoted_count"], 1)
        self.assertTrue(e4["all_promoted_rattled"])
        self.assertEqual(e4["front_after"].count(-1), 2)

    @feature(
        "F04",
        tier=2,
        probes=("core_probe",),
        summary="Party size 5 (2 Back reserves) promotes strictly 2 reserves with Rattled and preserves 3rd slot as -1.",
    )
    def test_t2_f04_emergency_vault_boundary_two_back_reserves_promotes_two_only(self) -> None:
        e5 = self.require_core_section("emergency_vault")["5"]
        self.assertTrue(e5["should_trigger_vault"])
        self.assertEqual(e5["promoted_count"], 2)
        self.assertTrue(e5["all_promoted_rattled"])
        self.assertEqual(e5["front_after"].count(-1), 1)

    @feature(
        "F04",
        tier=2,
        probes=("core_probe",),
        summary="EnsureSlotArraysNormalized repairs malformed, duplicate, short, and OOB slot arrays cleanly.",
    )
    def test_t2_f04_ensure_slot_arrays_normalized_repairs_short_or_corrupt_arrays(self) -> None:
        sw = self.require_core_section("slot_swaps_and_normalization")
        self.assertTrue(sw["repair_unique_and_complete"])
        self.assertEqual(len(sw["repaired_front"]), 3)
        self.assertEqual(len(sw["repaired_back"]), 3)
        self.assertTrue(sw["solo_empty_front_repaired"])


class Tier2F05UnrecruitedIsolationBoundariesTests(E2ETestCase):
    """F05 Boundary & Negative Checks (6 tests)."""

    @feature(
        "F05",
        tier=2,
        probes=("core_probe",),
        summary="Stage 0 Solo Kael eating favorite meal_gilded_broth awards strictly 0 companion bond affinity.",
    )
    def test_t2_f05_stage0_solo_kael_favorite_meal_awards_zero_companion_bonds(self) -> None:
        s0 = self.require_core_section("unrecruited_hero_isolation")["stage0"]
        self.assertEqual(s0["meal_award_count"], 0)
        self.assertEqual(s0["unrecruited_affinity_total"], 0)

    @feature(
        "F05",
        tier=2,
        probes=("core_probe",),
        summary="Stage 0 Solo Kael sees 0 available global or camp-scoped vignettes and 0 campfire banter.",
    )
    def test_t2_f05_stage0_solo_kael_has_zero_available_vignettes_and_banter(self) -> None:
        s0 = self.require_core_section("unrecruited_hero_isolation")["stage0"]
        self.assertEqual(s0["vignette_ids"], [])
        self.assertEqual(s0["camp_vignette_ids"], [])
        self.assertEqual(s0["banter_ids"], [])

    @feature(
        "F05",
        tier=2,
        probes=("core_probe",),
        summary="Partial banter participant rosters remain blocked until the final participant joins.",
    )
    def test_t2_f05_partial_banter_participants_remains_blocked_until_last_joins(self) -> None:
        iso = self.require_core_section("unrecruited_hero_isolation")
        self.assertNotIn("banter_valley_arrival", iso["stage1"]["banter_ids"])
        self.assertNotIn("banter_ruins_strain", iso["stage3_high_strain"]["banter_ids"])
        self.assertIn("banter_ruins_strain", iso["stage4_high_strain"]["banter_ids"])

    @feature(
        "F05",
        tier=2,
        probes=("core_probe",),
        summary="Moral choice with 0 recruited affirmers still sets ending flag but awards 0 Bond XP to unrecruited heroes.",
    )
    def test_t2_f05_moral_choice_with_zero_recruited_affirmers_awards_zero_bond_xp(self) -> None:
        s1 = self.require_core_section("unrecruited_hero_isolation")["stage1"]
        self.assertTrue(s1["moral_archive_success"])
        self.assertTrue(bool(s1["moral_archive_ending_flag"]))
        self.assertEqual(s1["moral_archive_bond_award_count"], 0)
        self.assertEqual(s1["juno_affinity"], 0)
        self.assertEqual(s1["nyssa_affinity"], 0)

    @feature(
        "F05",
        tier=2,
        probes=("core_probe",),
        summary="Moral choice with partial recruited affirmers (Juno present, Nyssa absent) awards only Juno.",
    )
    def test_t2_f05_moral_choice_partial_affirmers_isolates_missing_partner(self) -> None:
        s4 = self.require_core_section("unrecruited_hero_isolation")["stage4_high_strain"]
        self.assertGreater(s4["moral_archive_juno_affinity"], 0)
        self.assertEqual(s4["moral_archive_nyssa_affinity"], 0)

    @feature(
        "F05",
        tier=2,
        probes=("core_probe",),
        summary="Unknown meal ID passed to RecordFavoriteMealBond returns empty cleanly without throwing.",
    )
    def test_t2_f05_unknown_meal_id_does_not_crash_or_mutate_bonds(self) -> None:
        s0 = self.require_core_section("unrecruited_hero_isolation")["stage0"]
        self.assertEqual(s0["unknown_meal_award_count"], 0)
        self.assertEqual(s0["unrecruited_affinity_total"], 0)


class Tier2F06StoryProgressionBoundariesTests(E2ETestCase):
    """F06 Boundary & Negative Checks (6 tests)."""

    @feature(
        "F06",
        tier=2,
        probes=("core_probe",),
        summary="v1 legacy save JSON without 'progression' loads cleanly defaulting to VerticalSliceSandbox with all 13 flags & 3 zones.",
    )
    def test_t2_f06_v1_legacy_save_without_progression_defaults_to_sandbox(self) -> None:
        v1 = self.require_core_section("saves_and_hot_reload")["v1_legacy"]
        self.assertEqual(v1["start_mode"], "VerticalSliceSandbox")
        self.assertEqual(v1["party_count"], 6)
        self.assertTrue(all(v1["features"][f] is True for f in CANONICAL_FEATURE_FLAG_VALUES))
        self.assertTrue(all(v1["zones_accessible"][z] is True for z in CANONICAL_ZONES))

    @feature(
        "F06",
        tier=2,
        probes=("core_probe",),
        summary="Calling RecruitHero repeatedly for Torin or Kael is strictly idempotent with zero duplicate entries.",
    )
    def test_t2_f06_duplicate_recruit_hero_is_idempotent_zero_duplicates(self) -> None:
        sync = self.require_core_section("six_stage_recruitment")["leader_level_sync"]
        self.assertEqual(sync["count_before_dup"], 2)
        self.assertEqual(sync["count_after_dup"], 2)

    @feature(
        "F06",
        tier=2,
        probes=("core_probe",),
        summary="Calling RecruitHero with an unknown hero ID fails safely without mutating party count or slots.",
    )
    def test_t2_f06_recruit_unknown_hero_id_handled_safely(self) -> None:
        sync = self.require_core_section("six_stage_recruitment")["leader_level_sync"]
        self.assertEqual(sync["count_after_unknown"], sync["count_after_dup"])
        if sync["unknown_recruit_success"] is not None:
            self.assertFalse(sync["unknown_recruit_success"])

    @feature(
        "F06",
        tier=2,
        probes=("core_probe",),
        summary="CompleteStoryBeat is idempotent on repeated beat IDs and fails cleanly on unknown beat IDs.",
    )
    def test_t2_f06_complete_story_beat_idempotent_and_rejects_unknown_beat(self) -> None:
        rec = self.require_core_section("six_stage_recruitment")
        self.assertEqual(rec["count_after_all_beats"], 6)
        self.assertEqual(rec["count_after_dup_beat"], 6)
        if rec["unknown_beat_success"] is not None:
            self.assertFalse(rec["unknown_beat_success"])

    @feature(
        "F06",
        tier=2,
        probes=("core_probe",),
        summary="EvaluatePendingStoryBeats enforces prerequisites at Stage 0 blocking out-of-order Beat 2 and Beat 5.",
    )
    def test_t2_f06_evaluate_pending_beats_respects_unmet_prerequisites(self) -> None:
        rec = self.require_core_section("six_stage_recruitment")
        self.assertEqual(rec["out_of_order_beat2_pending"], [])
        self.assertEqual(rec["out_of_order_beat5_pending"], [])

    @feature(
        "F06",
        tier=2,
        probes=("core_probe",),
        summary="AdvanceToStoryStage clamps out-of-bounds (-1, 99) safely and IsZoneAccessible rejects unknown zone IDs.",
    )
    def test_t2_f06_advance_to_stage_handles_out_of_bounds_stage_indices(self) -> None:
        oob = self.require_core_section("world_camp_and_stage_jump")["oob_clamping"]
        camp = self.require_core_section("story_campaign_vs_sandbox")["campaign"]
        self.assertTrue(1 <= oob["neg1_party_count"] <= 6)
        self.assertEqual(oob["neg1_party_count"], oob["neg1_unique_count"])
        self.assertEqual(oob["high99_party_count"], 6)
        self.assertEqual(oob["high99_unique_count"], 6)
        self.assertFalse(camp["unknown_zone_accessible"])


class Tier2F07DataBoundariesTests(E2ETestCase):
    """F07 Boundary & Negative Checks (6 tests)."""

    @feature(
        "F07",
        tier=2,
        probes=("json_data",),
        summary="story_beats IDs and stage_index values are strictly unique covering contiguous {0..5}.",
    )
    def test_t2_f07_story_beat_ids_and_stage_indices_are_strictly_unique(self) -> None:
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("story_beats", ws, "data/world_slice.json missing required 'story_beats' array")
        beats = ws["story_beats"]
        ids = [b["id"] for b in beats]
        stages = [b["stage_index"] for b in beats]
        self.assertEqual(len(ids), len(set(ids)))
        self.assertEqual(len(stages), len(set(stages)))
        self.assertEqual(set(stages), {0, 1, 2, 3, 4, 5})

    @feature(
        "F07",
        tier=2,
        probes=("json_data",),
        summary="story_beats prerequisite_beat_ids graph is an acyclic DAG with 0 prerequisites on Stage 0.",
    )
    def test_t2_f07_story_beat_prerequisite_graph_is_acyclic_dag(self) -> None:
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("story_beats", ws, "data/world_slice.json missing required 'story_beats' array")
        beats = ws["story_beats"]
        by_id = {b["id"]: b for b in beats}
        indeg = {b["id"]: 0 for b in beats}
        adj: dict[str, list[str]] = {b["id"]: [] for b in beats}
        for b in beats:
            prereqs = assert_str_list(b.get("prerequisite_beat_ids", []), f"{b['id']}.prerequisite_beat_ids")
            if b["stage_index"] == 0:
                self.assertEqual(prereqs, [])
            for p in prereqs:
                self.assertNotEqual(p, b["id"])
                self.assertIn(p, by_id)
                indeg[b["id"]] += 1
                adj[p].append(b["id"])
        q = deque([k for k, v in indeg.items() if v == 0])
        visited = 0
        while q:
            u = q.popleft()
            visited += 1
            for v in adj[u]:
                indeg[v] -= 1
                if indeg[v] == 0:
                    q.append(v)
        self.assertEqual(visited, len(beats), "Cycle detected in story_beats prerequisite graph")

    @feature(
        "F07",
        tier=2,
        probes=("json_data",),
        summary="Each companion is recruited strictly once across story_beats and hero_kael is never re-recruited in Beats 1-5.",
    )
    def test_t2_f07_no_duplicate_recruit_hero_across_story_beats(self) -> None:
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("story_beats", ws, "data/world_slice.json missing required 'story_beats' array")
        beats = sorted(ws["story_beats"], key=lambda b: b["stage_index"])
        recruits = [b["recruit_hero_id"] for b in beats[1:]]
        self.assertNotIn("hero_kael", recruits)
        self.assertEqual(len(recruits), 5)
        self.assertEqual(len(set(recruits)), 5)

    @feature(
        "F07",
        tier=2,
        probes=("json_data",),
        summary="pack_valley_scout is calibrated for Solo Kael (1 enemy, 3 <= pack_level <= 10, par <= 3, fair HP).",
    )
    def test_t2_f07_solo_intro_pack_valley_scout_calibrated_for_solo_kael(self) -> None:
        pack = assert_pack_valley_scout_contract(
            self.probes.read_data_table("enemies.json"),
            self.probes.read_data_table("heroes.json"),
        )
        self.assertGreaterEqual(pack["pack_level"], 3)
        self.assertLessEqual(pack["pack_level"], 10)
        self.assertLessEqual(pack["par_rounds"], 3)

    @feature(
        "F07",
        tier=2,
        probes=("json_data",),
        summary="Every feature flag listed across story_beats belongs strictly to the 13 CanonicalFeatureFlags.",
    )
    def test_t2_f07_no_unknown_feature_flags_in_story_beats(self) -> None:
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("story_beats", ws, "data/world_slice.json missing required 'story_beats' array")
        beats = ws["story_beats"]
        all_flags: list[str] = []
        for b in beats:
            all_flags.extend(
                assert_str_list(b.get("unlocks_feature_flags", []), f"{b.get('id')}.unlocks_feature_flags")
            )
        unknown = [f for f in all_flags if f not in CANONICAL_FEATURE_FLAG_VALUES]
        self.assertEqual(unknown, [], f"Unknown feature flags in world_slice.json: {unknown}")
        self.assertEqual(set(all_flags), CANONICAL_FEATURE_FLAG_VALUES)

    @feature(
        "F07",
        tier=2,
        probes=("json_data", "core_probe"),
        summary="All 9 baseline encounter packs remain intact additively AND hot-reload rejects corrupted story_beats.",
    )
    def test_t2_f07_existing_legacy_packs_and_zones_preserved_additively(self) -> None:
        enemies_data = self.probes.read_data_table("enemies.json")
        self.assertIn("encounter_packs", enemies_data)
        packs = {p["id"] for p in enemies_data["encounter_packs"]}
        self.assertTrue(set(BASELINE_ENCOUNTER_PACKS).issubset(packs))
        self.assertIn("pack_valley_scout", packs)
        # Verify negative BalanceDataLoader.ReloadFromDirectory validation against invalid recruit_hero_id
        sh = self.require_core_section("saves_and_hot_reload")
        self.assertFalse(sh["bad_reload_success"])
        self.assertGreaterEqual(sh["bad_reload_error_count"], 1)


class Tier2F08GuardrailsBoundariesTests(E2ETestCase):
    """F08 Boundary & Negative Checks (6 tests)."""

    @feature(
        "F08",
        tier=2,
        probes=("core_probe",),
        summary="Stage 0 CombatEngine rejects locked Formation switch, Free Scan, Transform, Reserve Vent, and Stage 1 KithArt.",
    )
    def test_t2_f08_stage0_blocks_locked_combat_mechanics_in_combat_engine(self) -> None:
        mg = self.require_core_section("mechanic_and_zone_guardrails")
        s0 = mg["stage0"]
        self.assertFalse(s0["switch_formation_allowed"])
        self.assertEqual(s0["formation_after"], "Standard")
        self.assertFalse(s0["scan_success"])
        self.assertFalse(s0["transform_success"])
        self.assertFalse(s0["vent_success"])
        self.assertTrue(mg["stage1"]["kith_blocked"])
        self.assertTrue(mg["stage2"]["vent_blocked"])
        self.assertTrue(mg["stage2"]["vent_feature_gate_counterfactual_passed"])

    @feature(
        "F08",
        tier=2,
        probes=("core_probe",),
        summary="TravelToZone rejects Haven before Stage 3 and Ancient Ruins before Stage 5 without mutating ActiveZoneId.",
    )
    def test_t2_f08_travel_to_zone_blocks_haven_before_stage3_and_ruins_before_stage5(self) -> None:
        mg = self.require_core_section("mechanic_and_zone_guardrails")
        self.assertFalse(mg["stage0"]["travel_haven_success"])
        self.assertFalse(mg["stage0"]["travel_ruins_success"])
        self.assertEqual(mg["stage0"]["active_zone_after_blocked"], "zone_pastoral_valley")
        self.assertFalse(mg["stage1"]["travel_haven_success"])
        self.assertFalse(mg["stage2"]["travel_haven_success"])
        self.assertFalse(mg["stage3"]["travel_ruins_success"])
        self.assertFalse(mg["stage4"]["travel_ruins_success"])

    @feature(
        "F08",
        tier=2,
        probes=("core_probe",),
        summary="Exact Strain boundaries 0/19/20/24/25/49/50/79/80/100% Overburn Normal recovery vs Ironbound collapse.",
    )
    def test_t2_f08_strain_boundaries_0_20_49_50_79_80_100_overburn_normal_vs_ironbound(self) -> None:
        sc = self.require_core_section("strain_and_combos")
        vb = sc["vent_boundaries"]
        self.assertFalse(vb["torin_at_0"])
        self.assertFalse(vb["torin_at_19"])
        self.assertTrue(vb["torin_at_20"])
        self.assertFalse(vb["brenna_at_24"])
        self.assertTrue(vb["brenna_at_25"])
        b = sc["bands"]
        self.assertEqual(b["band_49"], "Harmonic")
        self.assertAlmostEqual(b["off_49"], 1.0)
        self.assertEqual(b["band_50"], "ResonantOverdrive")
        self.assertAlmostEqual(b["off_50"], 1.20)
        self.assertAlmostEqual(b["inc_50"], 1.15)
        self.assertFalse(b["pierce_79"])
        self.assertEqual(b["band_80"], "FeralBrink")
        self.assertAlmostEqual(b["off_80"], 1.35)
        self.assertTrue(b["pierce_80"])
        obn = sc["overburn_normal"]
        self.assertTrue(obn["triggered"])
        self.assertFalse(obn["is_ironbound_collapse"])
        self.assertFalse(obn["dragon_active_after"])
        self.assertEqual(obn["resulting_delve_strain"], 30)
        self.assertTrue(obn["applied_drained"])
        self.assertNotEqual(obn["outcome"], "Defeat")
        obi = sc["overburn_ironbound"]
        self.assertTrue(obi["triggered"])
        self.assertTrue(obi["is_ironbound_collapse"])
        self.assertEqual(obi["outcome"], "IronboundCollapse")

    @feature(
        "F08",
        tier=2,
        probes=("core_probe",),
        summary="UnlockAllCampaignProgression called twice stays strictly idempotent with 6 unique heroes and 3-length slots.",
    )
    def test_t2_f08_unlock_all_campaign_progression_is_idempotent(self) -> None:
        ua = self.require_core_section("world_camp_and_stage_jump")["unlock_all_twice"]
        self.assertEqual(ua["party_count"], 6)
        self.assertEqual(ua["unique_hero_count"], 6)
        self.assertEqual(ua["front_len"], 3)
        self.assertEqual(ua["back_len"], 3)
        self.assertTrue(all(ua["features"][f] is True for f in CANONICAL_FEATURE_FLAG_VALUES))
        self.assertTrue(all(ua["zones_accessible"][z] is True for z in CANONICAL_ZONES))

    @feature(
        "F08",
        tier=2,
        probes=("core_probe",),
        summary="Stage 0 TryResolveObstacle rejects companion-required obs_valley_cracked_boulder cleanly.",
    )
    def test_t2_f08_stage0_obstacle_requiring_unrecruited_companion_rejected_gracefully(self) -> None:
        obs = self.require_core_section("mechanic_and_zone_guardrails")["stage0"]["companion_obstacles"]
        boulder = obs["obs_valley_cracked_boulder"]
        self.assertFalse(boulder["success"])
        self.assertTrue(boulder["has_error"])

    @feature(
        "F08",
        tier=2,
        probes=("core_probe",),
        summary="GameState.FromJson('{corrupt') throws clean JsonException without crashing or returning partial state.",
    )
    def test_t2_f08_gamestate_deserialization_rejects_corrupt_json_gracefully(self) -> None:
        sh = self.require_core_section("saves_and_hot_reload")
        self.assertTrue(sh["corrupt_json_threw_json_exception"])
        self.assertTrue(sh["stage0_roundtrip"]["byte_exact"])
