"""Tier 4 Real-World Application Scenarios: 12 End-to-End Playtest & Release Journeys."""

from __future__ import annotations

import sys
from typing import Any

sys.dont_write_bytecode = True

from tests.e2e.assertions import (
    assert_combat_hud_budgets,
    assert_gitignore_protects_agents,
    assert_no_godot_runtime_leaks,
    assert_pack_valley_scout_contract,
    assert_probe_schema_and_pass,
    assert_project_godot_tab_conflict_resolved,
    assert_semantic_patterns,
    assert_stage_progressive_disclosure,
    assert_story_beats_contract,
)
from tests.e2e.contracts import (
    CANONICAL_FEATURE_FLAG_VALUES,
    CANONICAL_RECRUIT_ORDER,
    CANONICAL_STORY_BEAT_IDS,
    CANONICAL_VIGNETTES,
    CANONICAL_ZONES,
    COMBAT_GODOT_PROBES,
)
from tests.e2e.harness import E2ETestCase
from tests.e2e.registry import scenario


def _must_pass_probe(case: E2ETestCase, name: str, *, is_combat: bool) -> dict[str, Any]:
    res = case.probes.run_godot_probe(name)
    case.assertEqual(res.command.returncode, 0, f"--e2e-probe={name} failed:\n{res.command.combined_output}")
    assert_no_godot_runtime_leaks(res.command.combined_output, name)
    assert_probe_schema_and_pass(res.payload, name, is_combat=is_combat)
    assert res.payload is not None
    return res.payload


class Tier4RealWorldScenarioTests(E2ETestCase):
    """12 full end-to-end player, playtester, and trunk-release journeys."""

    @scenario(
        ("F04", "F06", "F07", "F16", "F17", "F18", "F19"),
        probes=(
            "core_probe",
            "godot_probe:combat_stage0_solo",
            "godot_probe:combat_stage1_duo",
            "godot_probe:combat_stage2_trio_loom",
            "godot_probe:combat_stage3_reserve",
            "godot_probe:campaign_full_arc",
            "godot_smoke:campaign",
        ),
        summary="New Adventure organic playthrough: Stage 0 Solo Kael -> Stage 1..5 full 6-hero Travel->Story Beat->Recruit arc.",
    )
    def test_t4_s01_new_adventure_organic_stage0_to_stage5_playthrough(self) -> None:
        s0 = _must_pass_probe(self, "combat_stage0_solo", is_combat=True)
        s1 = _must_pass_probe(self, "combat_stage1_duo", is_combat=True)
        s2 = _must_pass_probe(self, "combat_stage2_trio_loom", is_combat=True)
        s3 = _must_pass_probe(self, "combat_stage3_reserve", is_combat=True)
        arc = _must_pass_probe(self, "campaign_full_arc", is_combat=False)
        smoke = self.probes.run_godot_smoke("campaign")
        self.assertEqual(smoke.returncode, 0, smoke.combined_output)
        assert_no_godot_runtime_leaks(smoke.combined_output, "--smoke-test=campaign")

        self.assertEqual([s0["party_count"], s1["party_count"], s2["party_count"], s3["party_count"], arc["party_count"]], [1, 2, 3, 4, 6])
        self.assertEqual(set(arc["completed_beats"]), set(CANONICAL_STORY_BEAT_IDS))
        self.assertTrue(CANONICAL_FEATURE_FLAG_VALUES.issubset(arc["unlocked_features"]))
        self.assertEqual(set(arc["unlocked_zones"]), set(CANONICAL_ZONES))

        core = self.require_core_section("six_stage_recruitment")
        self.assertEqual([st["hero_ids"] for st in core["stages"]], [list(CANONICAL_RECRUIT_ORDER[: i + 1]) for i in range(6)])

    @scenario(
        ("F09", "F10", "F11", "F12", "F13", "F15", "F16", "F19"),
        probes=("godot_probe:combat_full_6_sandbox", "godot_smoke:sandbox", "godot_smoke:combat-ux"),
        summary="Full-Roster Sandbox (Lv 10) 6-hero boss/golem delve passes all declutter budgets with zero runtime leaks.",
    )
    def test_t4_s02_full_six_hero_sandbox_boss_and_golem_delve(self) -> None:
        sb = _must_pass_probe(self, "combat_full_6_sandbox", is_combat=True)
        assert_combat_hud_budgets(sb)
        assert_stage_progressive_disclosure(sb, expected_stage=5, expected_party_count=6)
        for suite in ("sandbox", "combat-ux"):
            sm = self.probes.run_godot_smoke(suite)
            self.assertEqual(sm.returncode, 0, sm.combined_output)
            assert_no_godot_runtime_leaks(sm.combined_output, f"--smoke-test={suite}")

    @scenario(
        ("F09", "F10", "F11", "F14", "F19"),
        probes=("project_godot", "godot_probe:combat_stage0_solo", "godot_probe:combat_stage1_duo", "godot_smoke:combat-ux"),
        summary="Keyboard/gamepad ergonomic combat journey: Tab fix, Attack->TargetSelect->Cancel->Confirm, Duo step-back & Scan.",
    )
    def test_t4_s03_keyboard_and_gamepad_ergonomic_combat_journey(self) -> None:
        cfg = self.probes.parse_project_godot()
        actions = cfg["input_actions"]
        assert_project_godot_tab_conflict_resolved(actions)
        self.assertIn("interact", actions)
        self.assertIn("cancel", actions)
        self.assertEqual(actions["interact"]["keycodes"] & actions["cancel"]["keycodes"], set())
        s0 = _must_pass_probe(self, "combat_stage0_solo", is_combat=True)
        s1 = _must_pass_probe(self, "combat_stage1_duo", is_combat=True)
        self.assertEqual(s0["ui_state_root"], "CommandRoot")
        self.assertEqual(s1["ui_state_root"], "CommandRoot")
        self.assertIn("feature_scan_codex", s1["unlocked_features"])
        sm = self.probes.run_godot_smoke("combat-ux")
        self.assertEqual(sm.returncode, 0, sm.combined_output)
        assert_no_godot_runtime_leaks(sm.combined_output, "--smoke-test=combat-ux")

    @scenario(
        ("F04", "F06", "F09", "F10", "F12", "F13", "F15"),
        probes=tuple(f"godot_probe:{s}" for s in COMBAT_GODOT_PROBES),
        summary="Cross-stage progressive UI reveal curve from Solo (1) to Full Ensemble (6) keeps all HUD budgets invariant.",
    )
    def test_t4_s04_progressive_ui_reveal_curve_from_solo_to_full_ensemble(self) -> None:
        expected_matrix = (
            ("combat_stage0_solo", 0, 1, False, False, False, False),
            ("combat_stage1_duo", 1, 2, False, False, False, False),
            ("combat_stage2_trio_loom", 2, 3, True, True, False, False),
            ("combat_stage3_reserve", 3, 4, True, True, True, True),
            ("combat_full_6_sandbox", 5, 6, True, True, True, False),
        )
        for scen, st, cnt, exp_dragon, exp_strain, exp_back, exp_vent in expected_matrix:
            p = _must_pass_probe(self, scen, is_combat=True)
            assert_combat_hud_budgets(p)
            assert_stage_progressive_disclosure(p, expected_stage=st, expected_party_count=cnt)
            self.assertEqual(p["dragon_cmd_visible"], exp_dragon, scen)
            self.assertEqual(p["strain_pill_visible"], exp_strain, scen)
            self.assertEqual(p["back_row_visible"], exp_back, scen)
            self.assertEqual(p["reserve_vent_pill_visible"], exp_vent, scen)

    @scenario(
        ("F04", "F08", "F12", "F13", "F15"),
        probes=("core_probe", "godot_probe:combat_stage2_trio_loom", "godot_probe:combat_stage3_reserve"),
        summary="Signature Kith Resonance & Dragon Strain loop: Loom transform -> Overdrive/Feral -> Vent -> Camp purge -> Overburn.",
    )
    def test_t4_s05_kith_resonance_dragon_strain_and_reserve_vent_combat_loop(self) -> None:
        loom = self.require_core_section("aspect_loom")
        self.assertTrue(loom["stage2_transform_success"])
        self.assertTrue(loom["stage3_bond_front_valid"])
        sc = self.require_core_section("strain_and_combos")
        self.assertEqual(sc["bands"]["band_50"], "ResonantOverdrive")
        self.assertEqual(sc["bands"]["band_80"], "FeralBrink")
        self.assertTrue(sc["bands"]["pierce_80"])
        self.assertFalse(sc["vent_boundaries"]["torin_at_19"])
        self.assertTrue(sc["vent_boundaries"]["torin_at_20"])
        self.assertTrue(sc["carryover"]["human_carry_siphon_ok"])
        self.assertEqual(self.require_core_section("world_camp_and_stage_jump")["camp_rest"]["strain_after_rest"], 0)
        self.assertTrue(sc["overburn_normal"]["triggered"])
        self.assertFalse(sc["overburn_normal"]["is_ironbound_collapse"])
        self.assertEqual(sc["overburn_normal"]["resulting_delve_strain"], 30)
        self.assertTrue(sc["overburn_ironbound"]["is_ironbound_collapse"])
        self.assertEqual(sc["overburn_ironbound"]["outcome"], "IronboundCollapse")
        _must_pass_probe(self, "combat_stage2_trio_loom", is_combat=True)
        _must_pass_probe(self, "combat_stage3_reserve", is_combat=True)

    @scenario(
        ("F04", "F08", "F12"),
        probes=("core_probe",),
        summary="Front-Row collapse Emergency Vault survival gauntlet across party sizes 1, 2, 3, 4, 5, and 6.",
    )
    def test_t4_s06_front_row_collapse_emergency_vault_survival_journey(self) -> None:
        ev = self.require_core_section("emergency_vault")
        for size in (1, 2, 3):
            self.assertFalse(ev[str(size)]["should_trigger_vault"], f"size={size}")
            self.assertEqual(ev[str(size)]["outcome_when_no_vault"], "Defeat", f"size={size}")
        for size, expected_prom in ((4, 1), (5, 2), (6, 3)):
            self.assertTrue(ev[str(size)]["should_trigger_vault"], f"size={size}")
            self.assertEqual(ev[str(size)]["promoted_count"], expected_prom, f"size={size}")
            self.assertTrue(ev[str(size)]["all_promoted_rattled"], f"size={size}")

    @scenario(
        ("F04", "F06", "F08", "F18", "F19"),
        probes=("core_probe", "godot_probe:campaign_full_arc"),
        summary="Mid-campaign Stage 3 save/reload preserves 4-hero vacant-slot state AND v1 legacy save migrates to Sandbox.",
    )
    def test_t4_s07_mid_campaign_save_reload_and_v1_legacy_save_migration(self) -> None:
        sh = self.require_core_section("saves_and_hot_reload")
        self.assertTrue(sh["stage0_roundtrip"]["byte_exact"])
        rt3 = sh["stage3_roundtrip"]
        self.assertTrue(rt3["byte_exact"])
        self.assertEqual(rt3["party_count"], 4)
        self.assertEqual(rt3["back_indices"], [3, -1, -1])
        self.assertTrue(rt3["zones_accessible"]["zone_frontier_haven"])
        self.assertFalse(rt3["zones_accessible"]["zone_ancient_ruins"])
        v1 = sh["v1_legacy"]
        self.assertEqual(v1["start_mode"], "VerticalSliceSandbox")
        self.assertEqual(v1["party_count"], 6)
        self.assertTrue(all(v1["features"][f] is True for f in CANONICAL_FEATURE_FLAG_VALUES))
        arc = _must_pass_probe(self, "campaign_full_arc", is_combat=False)
        self.assertTrue(arc["passed"])

    @scenario(
        ("F06", "F08", "F16", "F18", "F19"),
        probes=("core_probe", "godot_probe:sandbox_and_f1_jump"),
        summary="Playtester starts Stage 0 Campaign, jumps Stages 0..5, and invokes F1 Sandbox unlock idempotently.",
    )
    def test_t4_s08_f1_playtest_stage_jumper_and_sandbox_escalation_journey(self) -> None:
        wc = self.require_core_section("world_camp_and_stage_jump")
        for s in range(6):
            self.assertEqual(wc["jump_stages"][str(s)]["party_count"], s + 1)
        self.assertEqual(wc["repeated_jump"]["after_first_3"], 4)
        self.assertEqual(wc["repeated_jump"]["after_second_3"], 4)
        self.assertEqual(wc["unlock_all_twice"]["party_count"], 6)
        self.assertEqual(wc["unlock_all_twice"]["unique_hero_count"], 6)
        p = _must_pass_probe(self, "sandbox_and_f1_jump", is_combat=False)
        self.assertEqual(p["party_count"], 6)
        self.assertTrue(CANONICAL_FEATURE_FLAG_VALUES.issubset(p["unlocked_features"]))
        self.assertEqual(set(p["unlocked_zones"]), set(CANONICAL_ZONES))

    @scenario(
        ("F05", "F06", "F07", "F17", "F18"),
        probes=("core_probe", "godot_probe:campaign_full_arc"),
        summary="Narrative & bond isolation sweep across Stages 0->5: meals, vignettes, banter, obstacles, and moral choices never leak.",
    )
    def test_t4_s09_unrecruited_companion_narrative_and_bond_isolation_journey(self) -> None:
        iso = self.require_core_section("unrecruited_hero_isolation")
        self.assertEqual(iso["stage0"]["unrecruited_affinity_total"], 0)
        self.assertEqual(iso["stage0"]["vignette_ids"], [])
        self.assertEqual(iso["stage0"]["banter_ids"], [])
        self.assertEqual(iso["stage1"]["unrecruited_affinity_total"], 0)
        self.assertEqual(iso["stage1"]["moral_archive_bond_award_count"], 0)
        self.assertEqual(iso["stage2"]["moral_release_brenna_affinity"], 0)
        self.assertEqual(iso["stage4_high_strain"]["moral_archive_nyssa_affinity"], 0)
        self.assertEqual(set(iso["stage5"]["vignette_ids"]), set(CANONICAL_VIGNETTES))
        s0_obs = self.require_core_section("mechanic_and_zone_guardrails")["stage0"]["companion_obstacles"]
        self.assertTrue(all(not r["success"] for r in s0_obs.values()))
        arc = _must_pass_probe(self, "campaign_full_arc", is_combat=False)
        self.assertEqual(arc["party_count"], 6)

    @scenario(
        ("F01", "F02", "F07", "F08", "F15"),
        probes=("docs", "json_data", "core_probe"),
        summary="Vertical single-source-of-truth audit: BoF III/IV Research -> Design Specs 01-04 -> JSON Data -> Live Core Engine.",
    )
    def test_t4_s10_docs_to_data_to_runtime_single_source_of_truth_audit(self) -> None:
        bof3 = self.probes.read_text("docs/research/breath-of-fire/02-bof3-ps1-golden-era.md")
        bof4 = self.probes.read_text("docs/research/breath-of-fire/03-bof4-ps1-pinnacle.md")
        blueprint = self.probes.read_text("docs/research/breath-of-fire/08-spiritual-successor-design-blueprint.md")
        assert_semantic_patterns(
            bof3,
            [("BoF III 5-icon progressive HUD", r"(\b5[\s-]*icon\b|\bprogressive[\s-]*disclosure\b|\bless\s+is\s+more\b)")],
            "02-bof3-ps1-golden-era.md",
        )
        assert_semantic_patterns(
            bof4,
            [
                ("BoF IV 4-command / inline row swap", r"(\b4\s+(primary\s+)?commands?\b|\binline\b.{0,40}\bswap)"),
                ("BoF IV 4th-hero Back-Row milestone", r"(\b(4th|fourth)[\s-]*(hero|member|companion)\b)"),
            ],
            "03-bof4-ps1-pinnacle.md",
        )
        assert_semantic_patterns(
            blueprint,
            [
                ("Travel -> Story Beat -> Recruit loop", r"\btravel\b.{0,20}\bstory\s+beat\b.{0,20}\brecruit"),
                ("0px permanent sidebars / >= 72% open stage", r"(72%|0\s*px.{0,30}sidebar)"),
            ],
            "08-spiritual-successor-design-blueprint.md",
        )

        charter = self.probes.read_text("docs/design/01-decision-charter.md")
        spec02 = self.probes.read_text("docs/design/02-working-cast-and-slice-spec.md")
        spec03 = self.probes.read_text("docs/design/03-combat-and-kith-resonance-spec.md")
        spec04 = self.probes.read_text("docs/design/04-combat-ui-and-onboarding-spec.md")
        self.assertIn("Kith Resonance", charter)
        self.assertIn("beat_00_valley_arrival", spec02)
        self.assertIn("EmptySlot", spec03)
        self.assertIn("CommandRoot", spec04)

        ordered_beats = assert_story_beats_contract(
            self.probes.read_data_table("world_slice.json"),
            self.probes.read_data_table("heroes.json"),
            self.probes.read_data_table("aspects.json"),
            self.probes.read_data_table("mentors.json"),
        )
        assert_pack_valley_scout_contract(
            self.probes.read_data_table("enemies.json"),
            self.probes.read_data_table("heroes.json"),
        )
        self.assertEqual(self.require_core_section("balance_data")["story_beat_ids"], [b["id"] for b in ordered_beats])
        loom = self.require_core_section("aspect_loom")
        self.assertTrue(loom["stage2_transform_success"])
        self.assertTrue(loom["stage4_3slot_valid"])

    @scenario(
        ("F04", "F06", "F08", "F11", "F15", "F19"),
        probes=("core_probe", "godot_probe_invalid:unknown_scenario_xyz", "godot_smoke_invalid:nonexistent_suite_xyz", "godot_probe:combat_stage0_solo"),
        summary="Adverse-input resilience sweep: invalid CLI probes, bad JSON, bad slots/heroes/beats/meals/scans fail safely.",
    )
    def test_t4_s11_graceful_error_recovery_and_cli_resilience_journey(self) -> None:
        bad_probe = self.probes.run_godot_e2e_probe_invalid("unknown_scenario_xyz")
        self.assertEqual(bad_probe.command.returncode, 2, bad_probe.command.combined_output)
        self.assertIn("[HEADLESS CLI ERROR]", bad_probe.command.combined_output)
        self.assertFalse(bad_probe.output_path.exists(), f"Unexpected file written: {bad_probe.output_path}")
        assert_no_godot_runtime_leaks(bad_probe.command.combined_output, "s11:unknown_scenario_xyz")

        bad_smoke = self.probes.run_godot_smoke_invalid("nonexistent_suite_xyz")
        self.assertEqual(bad_smoke.returncode, 2, bad_smoke.combined_output)
        self.assertIn("[HEADLESS CLI ERROR]", bad_smoke.combined_output)
        assert_no_godot_runtime_leaks(bad_smoke.combined_output, "s11:nonexistent_suite_xyz")

        self.assertFalse(self.require_core_section("slot_swaps_and_normalization")["oob_99_can_swap"])
        self.assertFalse(self.require_core_section("mechanic_and_zone_guardrails")["stage1"]["scan_neg_success"])
        self.assertFalse(self.require_core_section("aspect_loom")["zero_ap_transform_success"])
        saves = self.require_core_section("saves_and_hot_reload")
        self.assertTrue(saves["corrupt_json_threw_json_exception"])
        self.assertFalse(saves["bad_reload_success"])

        # Valid probe still executes and passes cleanly after adverse calls
        valid_s0 = _must_pass_probe(self, "combat_stage0_solo", is_combat=True)
        self.assertTrue(valid_s0["passed"])

    @scenario(
        ("F03", "F08", "F19"),
        probes=("dotnet_build", "dotnet_test", "godot_smoke:all", "git", "fs"),
        summary="Full PROJECT.md Verification Baseline release gate: -warnaserror build, Core xUnit, Godot smoke, clean trunk git.",
    )
    def test_t4_s12_trunk_based_release_readiness_verification_baseline(self) -> None:
        build_res = self.probes.ensure_build()
        self.assertEqual(build_res.returncode, 0, build_res.combined_output)

        test_res = self.probes.run_dotnet_test()
        self.assertEqual(test_res.command.returncode, 0, test_res.command.combined_output)
        self.assertGreater(test_res.total, 38)
        self.assertEqual(test_res.failed, 0)
        self.assertEqual(test_res.skipped, 0)
        self.assertEqual(test_res.passed, test_res.total)

        smoke_res = self.probes.run_godot_smoke("all")
        self.assertEqual(smoke_res.returncode, 0, smoke_res.combined_output)
        self.assertIn("[SMOKE TEST PASS] Suite 'all'", smoke_res.combined_output)
        assert_no_godot_runtime_leaks(smoke_res.combined_output, "--smoke-test")

        assert_gitignore_protects_agents(self.probes.read_text(".gitignore"))
        ign = self.probes.run_git("check-ignore", "-q", ".agents/")
        self.assertEqual(ign.returncode, 0)
        tracked = self.probes.run_git("ls-files", ".agents")
        self.assertEqual(tracked.stdout.strip(), "")
