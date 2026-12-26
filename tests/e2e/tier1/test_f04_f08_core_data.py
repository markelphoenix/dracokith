"""Tier 1 Feature Coverage (Happy Path): F04-F08 Core Engine & JSON Data Contracts (29 tests)."""

from __future__ import annotations

import sys

sys.dont_write_bytecode = True

from tests.e2e.assertions import (
    assert_pack_valley_scout_contract,
    assert_story_beats_contract,
    get_beat_dialogue_lines,
)
from tests.e2e.contracts import (
    CANONICAL_FEATURE_FLAGS,
    CANONICAL_FEATURE_FLAG_VALUES,
    CANONICAL_RECRUIT_ORDER,
    CANONICAL_STORY_BEAT_IDS,
    CANONICAL_VIGNETTES,
    CANONICAL_ZONES,
)
from tests.e2e.harness import E2ETestCase
from tests.e2e.registry import feature


class Tier1F04VariablePartySizeTests(E2ETestCase):
    """F04: Dynamic Variable Party Size (1..6) & Vacant-Slot (-1) Normalization (6 tests)."""

    @feature(
        "F04",
        tier=1,
        probes=("core_probe",),
        summary="PartyState.EmptySlot == -1 and Stage 0 Solo Kael holds [0,-1,-1] / [-1,-1,-1].",
    )
    def test_t1_f04_empty_slot_constant_and_length_three_arrays(self) -> None:
        sym = self.require_core_section("canonical_symbols")
        self.assertEqual(sym["party_empty_slot"], -1)
        camp = self.require_core_section("story_campaign_vs_sandbox")["campaign"]
        self.assertEqual(camp["front_indices"], [0, -1, -1])
        self.assertEqual(camp["back_indices"], [-1, -1, -1])

    @feature(
        "F04",
        tier=1,
        probes=("core_probe",),
        summary="Sequential recruitment fills slots 0..5 with matching HasHero and GetHeroSlotIndex.",
    )
    def test_t1_f04_hero_lookup_and_sequential_slot_assignment_1_to_6(self) -> None:
        sec = self.require_core_section("six_stage_recruitment")
        stages = sec["stages"]
        self.assertEqual(len(stages), 6)
        for idx, st in enumerate(stages):
            expected_heroes = list(CANONICAL_RECRUIT_ORDER[: idx + 1])
            self.assertEqual(st["hero_ids"], expected_heroes)
            for slot_idx, hid in enumerate(expected_heroes):
                self.assertTrue(st["has_heroes"][hid])
                self.assertEqual(st["slots_by_hero"][hid], slot_idx)

    @feature(
        "F04",
        tier=1,
        probes=("core_probe",),
        summary="FormationRules allows hero<->empty Front swaps at Stage 1 (blocking Back swap) and Back swaps at Stage 3.",
    )
    def test_t1_f04_hero_to_empty_slot_swap_succeeds_with_remaining_front(self) -> None:
        sec = self.require_core_section("slot_swaps_and_normalization")
        self.assertTrue(sec["duo_can_swap_hero_to_empty_front"])
        self.assertTrue(sec["duo_try_swap_hero_to_empty_front"])
        self.assertTrue(sec["duo_back_swap_blocked_when_reserve_locked"])
        self.assertTrue(sec["stage3_reserve_lanes_allowed"])
        self.assertTrue(sec["stage3_can_swap_hero_to_empty_back"])
        self.assertTrue(sec["stage3_try_swap_hero_to_empty_back"])

    @feature(
        "F04",
        tier=1,
        probes=("core_probe",),
        summary="CombatEngine runs and resolves rounds cleanly across every party size 1..6.",
    )
    def test_t1_f04_combat_runs_and_resolves_for_all_party_sizes_1_to_6(self) -> None:
        sec = self.require_core_section("party_sizes_1_to_6")
        by_size = sec["by_size"]
        for size in range(1, 7):
            entry = by_size[str(size)]
            self.assertEqual(entry["party_count"], size)
            self.assertEqual(entry["front_len"], 3)
            self.assertEqual(entry["back_len"], 3)
            self.assertEqual(entry["vacant_slot_count"], 6 - size)
            self.assertGreaterEqual(entry["round_completed"], 1)
            self.assertAlmostEqual(entry["aggro_sum"], 1.0, places=4)

    @feature(
        "F04",
        tier=1,
        probes=("core_probe",),
        summary="Emergency Vault promotes populated Back-Row reserves with Rattled leaving vacant slots -1.",
    )
    def test_t1_f04_emergency_vault_promotes_available_back_row_reserves(self) -> None:
        sec = self.require_core_section("emergency_vault")
        for size, expected_promoted in ((4, 1), (5, 2), (6, 3)):
            entry = sec[str(size)]
            self.assertTrue(entry["should_trigger_vault"])
            self.assertEqual(entry["promoted_count"], expected_promoted)
            self.assertTrue(entry["all_promoted_rattled"])

    @feature(
        "F04",
        tier=1,
        probes=("core_probe",),
        summary="Solo Kael victory against pack_valley_scout records a Telemetry CombatSummary reflecting '1 hero' without '(all 6)'.",
    )
    def test_t1_f04_victory_log_reflects_actual_party_size(self) -> None:
        sec = self.require_core_section("party_sizes_1_to_6")
        solo = sec["solo_kael_vs_scout"]
        self.assertEqual(solo["outcome"], "Victory")
        self.assertFalse(solo["can_instant_field_clear"])
        self.assertTrue(solo["has_victory_summary"], f"Missing Telemetry CombatSummary victory entry: {solo}")
        self.assertTrue(solo["victory_reflects_single_hero"], solo["victory_summary"])
        self.assertFalse(solo["victory_mentions_all_6"], solo["victory_summary"])


class Tier1F05UnrecruitedIsolationTests(E2ETestCase):
    """F05: Unrecruited-Hero Isolation in Bonds, Meals, Banter & Moral Choices (5 tests)."""

    @feature(
        "F05",
        tier=1,
        probes=("core_probe",),
        summary="Favorite meal bond at Stage 1 awards XP strictly to recruited Torin and 0 to unrecruited companions.",
    )
    def test_t1_f05_favorite_meal_bond_awards_only_recruited_heroes(self) -> None:
        sec = self.require_core_section("unrecruited_hero_isolation")
        s1 = sec["stage1"]
        self.assertEqual(s1["meal_award_hero_ids"], ["hero_torin"])
        self.assertGreater(s1["torin_affinity"], 0)
        self.assertEqual(s1["unrecruited_affinity_total"], 0)

    @feature(
        "F05",
        tier=1,
        probes=("core_probe",),
        summary="Available Campfire Vignettes grow strictly with recruited heroes across Stages 0, 1, 2, and 5.",
    )
    def test_t1_f05_available_vignettes_filter_strictly_to_recruited_heroes(self) -> None:
        sec = self.require_core_section("unrecruited_hero_isolation")
        self.assertEqual(sec["stage0"]["vignette_ids"], [])
        self.assertEqual(sec["stage1"]["vignette_ids"], ["vignette_torin_01"])
        self.assertEqual(set(sec["stage2"]["vignette_ids"]), {"vignette_torin_01", "vignette_lyra_01"})
        self.assertEqual(set(sec["stage5"]["vignette_ids"]), set(CANONICAL_VIGNETTES))

    @feature(
        "F05",
        tier=1,
        probes=("core_probe",),
        summary="Campfire Banter unlocks banter_valley_arrival at Stage 2 and banter_ruins_strain only once Juno joins.",
    )
    def test_t1_f05_campfire_banter_requires_all_participants_recruited(self) -> None:
        sec = self.require_core_section("unrecruited_hero_isolation")
        self.assertIn("banter_valley_arrival", sec["stage2"]["banter_ids"])
        self.assertNotIn("banter_ruins_strain", sec["stage3_high_strain"]["banter_ids"])
        self.assertIn("banter_ruins_strain", sec["stage4_high_strain"]["banter_ids"])

    @feature(
        "F05",
        tier=1,
        probes=("core_probe",),
        summary="Moral choice awards affirming Bond XP strictly to recruited Lyra while isolating unrecruited Brenna.",
    )
    def test_t1_f05_moral_choice_awards_affinity_only_to_recruited_affirmers(self) -> None:
        sec = self.require_core_section("unrecruited_hero_isolation")
        s2 = sec["stage2"]
        self.assertGreater(s2["moral_release_lyra_affinity"], 0)
        self.assertEqual(s2["moral_release_brenna_affinity"], 0)

    @feature(
        "F05",
        tier=1,
        probes=("core_probe",),
        summary="Full 6-hero Stage 5 party unlocks all 5 vignettes and awards moral choice XP to both recruited affirmers.",
    )
    def test_t1_f05_full_six_hero_party_unlocks_full_bond_and_banter_cast(self) -> None:
        sec = self.require_core_section("unrecruited_hero_isolation")
        s5 = sec["stage5"]
        self.assertEqual(len(s5["vignette_ids"]), 5)
        self.assertEqual(set(s5["moral_release_award_hero_ids"]), {"hero_lyra", "hero_brenna"})


class Tier1F06StoryProgressionTests(E2ETestCase):
    """F06: ProgressionState, CanonicalFeatureFlags & StoryProgressionEngine (6 tests)."""

    @feature(
        "F06",
        tier=1,
        probes=("core_probe",),
        summary="GameState.CreateStoryCampaignStart initializes Stage 0 Solo Kael Lv 10 in Pastoral Valley.",
    )
    def test_t1_f06_story_campaign_start_initializes_stage0_solo_kael(self) -> None:
        sec = self.require_core_section("story_campaign_vs_sandbox")
        camp = sec["campaign"]
        self.assertEqual(camp["start_mode"], "StoryCampaign")
        self.assertEqual(camp["party_count"], 1)
        self.assertEqual(camp["hero_ids"], ["hero_kael"])
        self.assertEqual(camp["kael_level"], 10)
        self.assertTrue(camp["features"]["feature_basic_combat"])
        self.assertTrue(camp["features"]["feature_hero_skills"])
        self.assertFalse(camp["features"]["feature_dragon_loom"])
        self.assertFalse(camp["features"]["feature_reserve_lanes"])
        self.assertTrue(camp["zones_accessible"]["zone_pastoral_valley"])
        self.assertFalse(camp["zones_accessible"]["zone_frontier_haven"])
        self.assertFalse(camp["zones_accessible"]["zone_ancient_ruins"])

    @feature(
        "F06",
        tier=1,
        probes=("core_probe",),
        summary="GameState.CreateVerticalSliceDefault preserves 6 Lv 10 heroes, Sandbox mode, all 13 flags & 3 zones.",
    )
    def test_t1_f06_vertical_slice_default_preserved_as_full_sandbox(self) -> None:
        sec = self.require_core_section("story_campaign_vs_sandbox")
        sb = sec["sandbox"]
        self.assertEqual(sb["start_mode"], "VerticalSliceSandbox")
        self.assertEqual(sb["party_count"], 6)
        self.assertEqual(sb["levels"], [10, 10, 10, 10, 10, 10])
        self.assertEqual(sb["front_indices"], [0, 1, 2])
        self.assertEqual(sb["back_indices"], [3, 4, 5])
        self.assertTrue(all(sb["features"].get(f) is True for f in CANONICAL_FEATURE_FLAG_VALUES))
        self.assertTrue(all(sb["zones_accessible"][z] is True for z in CANONICAL_ZONES))

    @feature(
        "F06",
        tier=1,
        probes=("core_probe",),
        summary="All 13 CanonicalFeatureFlags constants and StoryProgressionEngine methods exist verbatim.",
    )
    def test_t1_f06_all_thirteen_canonical_feature_flags_defined(self) -> None:
        sym = self.require_core_section("canonical_symbols")
        self.assertEqual(sym["canonical_feature_flags"], CANONICAL_FEATURE_FLAGS)
        self.assertEqual(len(sym["canonical_feature_flags"]), 13)
        self.assertTrue(all(sym["story_progression_engine_methods"].values()))
        self.assertIn("StoryCampaign", sym["game_start_mode_values"])
        self.assertIn("VerticalSliceSandbox", sym["game_start_mode_values"])

    @feature(
        "F06",
        tier=1,
        probes=("core_probe",),
        summary="Completing Beats 0..5 sequentially grows party 1->6 and unlocks all 13 features, mentors, and zones.",
    )
    def test_t1_f06_evaluate_and_complete_all_six_story_beats_in_order(self) -> None:
        sec = self.require_core_section("six_stage_recruitment")
        stages = sec["stages"]
        self.assertEqual([st["party_count"] for st in stages], [1, 2, 3, 4, 5, 6])
        final = stages[-1]
        self.assertTrue(all(final["features"][f] is True for f in CANONICAL_FEATURE_FLAG_VALUES))
        self.assertTrue(all(final["zones_accessible"][z] is True for z in CANONICAL_ZONES))
        self.assertEqual(set(final["unlocked_mentors"]), {"mentor_halda", "mentor_osric", "mentor_vess"})

    @feature(
        "F06",
        tier=1,
        probes=("core_probe",),
        summary="StoryProgressionEngine.RecruitHero matches Kael's Lv 12 with full HP/AP (zero bench rot).",
    )
    def test_t1_f06_recruit_hero_matches_leader_level_zero_bench_rot(self) -> None:
        sync = self.require_core_section("six_stage_recruitment")["leader_level_sync"]
        self.assertEqual(sync["kael_level"], 12)
        self.assertTrue(sync["torin_joined"])
        self.assertEqual(sync["torin_level"], 12)
        self.assertGreater(sync["torin_hp"], 0)
        self.assertGreater(sync["torin_ap"], 0)
        self.assertEqual(sync["torin_slot"], 1)

    @feature(
        "F06",
        tier=1,
        probes=("core_probe",),
        summary="GetCurrentObjective returns non-empty progression text across Stages 0-4 and zones unlock at St3/St5.",
    )
    def test_t1_f06_current_objective_and_zone_accessibility_track_stage(self) -> None:
        stages = self.require_core_section("six_stage_recruitment")["stages"]
        for s in range(5):
            self.assertTrue(stages[s]["objective_text"], f"Stage {s} objective_text was empty")
        self.assertFalse(stages[2]["zones_accessible"]["zone_frontier_haven"])
        self.assertTrue(stages[3]["zones_accessible"]["zone_frontier_haven"])
        self.assertFalse(stages[4]["zones_accessible"]["zone_ancient_ruins"])
        self.assertTrue(stages[5]["zones_accessible"]["zone_ancient_ruins"])


class Tier1F07DataContractsTests(E2ETestCase):
    """F07: Data-Driven 6-Stage Organic Arc (world_slice.json) & Solo Intro Pack (enemies.json) (6 tests)."""

    @feature(
        "F07",
        tier=1,
        probes=("json_data",),
        summary="data/world_slice.json defines exact 6 canonical story_beats at stages 0..5 in canonical recruit order.",
    )
    def test_t1_f07_world_slice_contains_six_canonical_story_beats_in_order(self) -> None:
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("story_beats", ws, "data/world_slice.json missing required 'story_beats' array")
        beats = sorted(ws["story_beats"], key=lambda b: b["stage_index"])
        self.assertEqual(tuple(b["id"] for b in beats), CANONICAL_STORY_BEAT_IDS)
        self.assertEqual([b["stage_index"] for b in beats], [0, 1, 2, 3, 4, 5])
        self.assertEqual(
            [b["recruit_hero_id"] for b in beats[1:]],
            list(CANONICAL_RECRUIT_ORDER[1:]),
        )

    @feature(
        "F07",
        tier=1,
        probes=("json_data",),
        summary="Every story_beat recruit, zone, aspect, mentor, and feature flag resolves cleanly across JSON tables.",
    )
    def test_t1_f07_story_beats_unlocks_reference_valid_cross_table_ids(self) -> None:
        ordered = assert_story_beats_contract(
            self.probes.read_data_table("world_slice.json"),
            self.probes.read_data_table("heroes.json"),
            self.probes.read_data_table("aspects.json"),
            self.probes.read_data_table("mentors.json"),
        )
        self.assertEqual(len(ordered), 6)

    @feature(
        "F07",
        tier=1,
        probes=("json_data",),
        summary="Every story beat carries authored title, next_objective_text, spotlight fields, and non-empty dialogue.",
    )
    def test_t1_f07_story_beats_carry_authored_dialogue_objectives_and_spotlights(self) -> None:
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("story_beats", ws, "data/world_slice.json missing required 'story_beats' array")
        beats = ws["story_beats"]
        self.assertEqual(len(beats), 6)
        for b in beats:
            self.assertTrue(isinstance(b.get("title"), str) and b["title"].strip(), b)
            self.assertTrue(isinstance(b.get("next_objective_text"), str) and b["next_objective_text"].strip(), b)
            self.assertTrue(
                isinstance(b.get("mechanic_spotlight_title"), str) and b["mechanic_spotlight_title"].strip(), b
            )
            self.assertTrue(
                isinstance(b.get("mechanic_spotlight_body"), str) and b["mechanic_spotlight_body"].strip(), b
            )
            lines = get_beat_dialogue_lines(b)
            self.assertGreaterEqual(len(lines), 1, f"{b['id']} has empty dialogue")

    @feature(
        "F07",
        tier=1,
        probes=("json_data",),
        summary="Story beats unlock exact charter milestones at Beats 0, 1, 2, 3, 4, and 5.",
    )
    def test_t1_f07_story_beats_feature_unlock_progression_matches_charter(self) -> None:
        ws = self.probes.read_data_table("world_slice.json")
        self.assertIn("story_beats", ws, "data/world_slice.json missing required 'story_beats' array")
        by_id = {b["id"]: b for b in ws["story_beats"]}
        for cid in CANONICAL_STORY_BEAT_IDS:
            self.assertIn(cid, by_id, f"Missing canonical beat {cid!r}")
        self.assertTrue({"feature_basic_combat", "feature_hero_skills"}.issubset(by_id["beat_00_valley_arrival"]["unlocks_feature_flags"]))
        self.assertTrue({"feature_elemental_combos", "feature_scan_codex"}.issubset(by_id["beat_01_recruit_torin"]["unlocks_feature_flags"]))
        b2 = by_id["beat_02_recruit_lyra_loom"]
        self.assertTrue({"feature_dragon_loom", "feature_kith_resonance", "feature_formations", "feature_campfire_loops"}.issubset(b2["unlocks_feature_flags"]))
        self.assertTrue({"chassis_whelp", "affinity_ember", "affinity_gale"}.issubset(b2["unlocks_aspect_ids"]))
        b3 = by_id["beat_03_recruit_brenna_reserve"]
        self.assertTrue({"feature_reserve_lanes", "feature_haven_hub", "feature_mentors_codex", "feature_fast_travel"}.issubset(b3["unlocks_feature_flags"]))
        self.assertIn("zone_frontier_haven", b3["unlocks_zone_ids"])
        self.assertIn("mentor_halda", b3["unlocks_mentor_ids"])
        self.assertTrue({"chassis_vanguard", "chassis_bond"}.issubset(b3["unlocks_aspect_ids"]))
        b4 = by_id["beat_04_recruit_juno"]
        self.assertIn("feature_cozy_loops", b4["unlocks_feature_flags"])
        self.assertIn("mentor_osric", b4["unlocks_mentor_ids"])
        self.assertTrue({"catalyst_invert", "catalyst_ascend"}.issubset(b4["unlocks_aspect_ids"]))
        b5 = by_id["beat_05_recruit_nyssa_bond"]
        self.assertIn("zone_ancient_ruins", b5["unlocks_zone_ids"])
        self.assertIn("affinity_tide", b5["unlocks_aspect_ids"])
        self.assertIn("mentor_vess", b5["unlocks_mentor_ids"])

    @feature(
        "F07",
        tier=1,
        probes=("json_data",),
        summary="data/enemies.json defines solo intro encounter pack_valley_scout in Pastoral Valley.",
    )
    def test_t1_f07_enemies_json_contains_tuned_solo_intro_pack_valley_scout(self) -> None:
        pack = assert_pack_valley_scout_contract(
            self.probes.read_data_table("enemies.json"),
            self.probes.read_data_table("heroes.json"),
        )
        self.assertEqual(pack["id"], "pack_valley_scout")
        self.assertEqual(len(pack["enemy_ids"]), 1)

    @feature(
        "F07",
        tier=1,
        probes=("core_probe",),
        summary="BalanceDataLoader loads all 8 JSON tables cleanly and indexes all 6 story beats & pack_valley_scout.",
    )
    def test_t1_f07_balance_data_loader_validates_all_eight_json_tables(self) -> None:
        bd = self.require_core_section("balance_data")
        self.assertTrue(bd["loaded"])
        self.assertEqual(bd["hero_count"], 6)
        self.assertTrue(bd["has_pack_valley_scout"])
        self.assertEqual(bd["story_beat_count"], 6)
        self.assertTrue(bd["has_all_canonical_beats"])


class Tier1F08GuardrailsAndTests(E2ETestCase):
    """F08: Core Mechanic-Unlock Guardrails, Playtest Debug Presets & Core Unit Tests (6 tests)."""

    @feature(
        "F08",
        tier=1,
        probes=("dotnet_build",),
        summary="dotnet build Dracokith.sln --no-incremental -warnaserror passes with 0 warnings and 0 errors.",
    )
    def test_t1_f08_dotnet_build_passes_clean_with_warnaserror(self) -> None:
        res = self.probes.ensure_build()
        self.assertEqual(res.returncode, 0, f"dotnet build failed:\n{res.combined_output}")

    @feature(
        "F08",
        tier=1,
        probes=("dotnet_test",),
        summary="dotnet test Dracokith.sln --no-build passes > 38 Core unit tests with 0 failures and 0 skipped.",
    )
    def test_t1_f08_dotnet_test_passes_all_baseline_and_new_core_tests(self) -> None:
        res = self.probes.run_dotnet_test()
        self.assertEqual(res.command.returncode, 0, f"dotnet test failed:\n{res.command.combined_output}")
        self.assertGreater(res.total, 38, f"Expected > 38 Core tests (38 baseline + new M2 tests), got {res.total}")
        self.assertEqual(res.failed, 0)
        self.assertEqual(res.skipped, 0)
        self.assertEqual(res.passed, res.total)

    @feature(
        "F08",
        tier=1,
        probes=("core_probe",),
        summary="CombatEngine permits Scan (St1+), Formations/Transform/Kith (St2+), and Reserve Vent (St3+) once unlocked.",
    )
    def test_t1_f08_combat_engine_allows_mechanics_once_unlocked(self) -> None:
        sec = self.require_core_section("mechanic_and_zone_guardrails")
        self.assertTrue(sec["stage1"]["scan_success"])
        self.assertTrue(sec["stage2"]["switch_formation_success"])
        self.assertTrue(sec["stage2"]["transform_success"])
        self.assertTrue(sec["stage2"]["kith_success"])
        self.assertTrue(sec["stage3"]["back_vent_success"])

    @feature(
        "F08",
        tier=1,
        probes=("core_probe",),
        summary="MicroContinentEngine.TravelToZone succeeds for Haven at Stage 3+ and Ancient Ruins at Stage 5+.",
    )
    def test_t1_f08_travel_to_zone_succeeds_for_unlocked_zones(self) -> None:
        sec = self.require_core_section("mechanic_and_zone_guardrails")
        self.assertTrue(sec["stage3"]["travel_haven_success"])
        self.assertTrue(sec["stage5"]["travel_ruins_success"])

    @feature(
        "F08",
        tier=1,
        probes=("core_probe",),
        summary="StoryProgressionEngine.AdvanceToStoryStage(0..5) jumps cleanly to exact party count, flags, and zones.",
    )
    def test_t1_f08_advance_to_story_stage_jumps_cleanly_to_each_stage(self) -> None:
        sec = self.require_core_section("world_camp_and_stage_jump")
        jumps = sec["jump_stages"]
        for s in range(6):
            st = jumps[str(s)]
            self.assertEqual(st["party_count"], s + 1)
            self.assertEqual(st["unique_hero_count"], s + 1)
            self.assertEqual(st["zones_accessible"]["zone_frontier_haven"], s >= 3)
            self.assertEqual(st["zones_accessible"]["zone_ancient_ruins"], s >= 5)

    @feature(
        "F08",
        tier=1,
        probes=("core_probe",),
        summary="GameState JSON round-trip at Stage 3 preserves 4 heroes, -1 slots, beats, features, and zones byte-identically.",
    )
    def test_t1_f08_gamestate_json_roundtrip_preserves_campaign_progression(self) -> None:
        sec = self.require_core_section("saves_and_hot_reload")
        rt = sec["stage3_roundtrip"]
        self.assertTrue(rt["byte_exact"])
        self.assertEqual(rt["party_count"], 4)
        self.assertEqual(rt["front_indices"], [0, 1, 2])
        self.assertEqual(rt["back_indices"], [3, -1, -1])
        self.assertTrue(rt["features"]["feature_reserve_lanes"])
        self.assertTrue(rt["zones_accessible"]["zone_frontier_haven"])
        self.assertFalse(rt["zones_accessible"]["zone_ancient_ruins"])
