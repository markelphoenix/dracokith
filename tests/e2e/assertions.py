"""Pure, defect-sensitive opaque-box assertion helpers shared by Tiers 1-4 and --self-test."""

from __future__ import annotations

import math
import re
import sys
from collections import deque
from typing import Any, Mapping, Sequence

sys.dont_write_bytecode = True

from tests.e2e.contracts import (
    CANONICAL_COMPANION_IDS,
    CANONICAL_FEATURE_FLAG_VALUES,
    CANONICAL_STORY_BEAT_IDS,
    CANONICAL_ZONES,
    GODOT_KEY_TAB,
    MAX_BOTTOM_CHROME_PX,
    MAX_PRIMARY_ROOT_BUTTONS,
    MAX_TOP_CHROME_PX,
    MAX_TOTAL_ROOT_BUTTONS,
    MIN_OPEN_STAGE_EXECUTING,
    MIN_OPEN_STAGE_ROOT,
    PROBE_REQUIRED_KEYS,
    STORY_BEAT_TRIGGER_TYPES,
    expected_features_at_stage,
)


def assert_bool(value: Any, label: str) -> bool:
    if not isinstance(value, bool):
        raise AssertionError(f"{label}: expected bool, got {type(value).__name__} ({value!r})")
    return value


def assert_int_not_bool(value: Any, label: str) -> int:
    # In Python, isinstance(True, int) is True; explicitly reject bool.
    if isinstance(value, bool) or not isinstance(value, int):
        raise AssertionError(f"{label}: expected strict int (non-bool), got {type(value).__name__} ({value!r})")
    return value


def assert_number_not_bool(value: Any, label: str) -> float:
    if isinstance(value, bool) or not isinstance(value, (int, float)):
        raise AssertionError(f"{label}: expected strict int/float (non-bool), got {type(value).__name__} ({value!r})")
    fval = float(value)
    if not math.isfinite(fval):
        raise AssertionError(f"{label}: expected finite number, got {value!r}")
    return fval


def assert_str_list(value: Any, label: str) -> list[str]:
    if not isinstance(value, list) or not all(isinstance(item, str) for item in value):
        raise AssertionError(f"{label}: expected list[str], got {value!r}")
    return value


def assert_probe_schema_and_pass(
    payload: Any,
    expected_scenario: str,
    *,
    is_combat: bool = True,
) -> Mapping[str, Any]:
    """Validate all 21 guaranteed top-level --e2e-probe JSON fields, strict types, and pass state."""
    if not isinstance(payload, dict):
        raise AssertionError(f"{expected_scenario}: probe payload must be a JSON object, got {type(payload).__name__}")

    missing = [k for k in PROBE_REQUIRED_KEYS if k not in payload]
    if missing:
        raise AssertionError(f"{expected_scenario}: missing contracted probe JSON key(s): {missing}")

    if not isinstance(payload["scenario"], str) or payload["scenario"] != expected_scenario:
        raise AssertionError(
            f"{expected_scenario}: expected scenario=={expected_scenario!r}, got {payload['scenario']!r}"
        )

    passed = assert_bool(payload["passed"], f"{expected_scenario}.passed")
    errors = assert_str_list(payload["errors"], f"{expected_scenario}.errors")
    if passed is not True:
        raise AssertionError(f"{expected_scenario}: probe failed (passed={passed}, errors={errors!r})")
    if len(errors) != 0:
        raise AssertionError(f"{expected_scenario}: probe reported non-empty errors: {errors!r}")

    party_count = assert_int_not_bool(payload["party_count"], f"{expected_scenario}.party_count")
    if not (1 <= party_count <= 6):
        raise AssertionError(f"{expected_scenario}: party_count {party_count} outside [1..6]")

    stage_index = assert_int_not_bool(payload["stage_index"], f"{expected_scenario}.stage_index")
    if stage_index < 0:
        raise AssertionError(f"{expected_scenario}: stage_index {stage_index} must be >= 0")

    if is_combat:
        if not isinstance(payload["ui_state_root"], str):
            raise AssertionError(f"{expected_scenario}.ui_state_root must be str, got {payload['ui_state_root']!r}")
        assert_int_not_bool(payload["primary_root_buttons"], f"{expected_scenario}.primary_root_buttons")
        assert_int_not_bool(payload["total_root_buttons"], f"{expected_scenario}.total_root_buttons")
        assert_number_not_bool(payload["open_stage_ratio_root"], f"{expected_scenario}.open_stage_ratio_root")
        assert_number_not_bool(
            payload["open_stage_ratio_executing"], f"{expected_scenario}.open_stage_ratio_executing"
        )
        assert_number_not_bool(payload["top_chrome_px"], f"{expected_scenario}.top_chrome_px")
        assert_number_not_bool(payload["bottom_chrome_px"], f"{expected_scenario}.bottom_chrome_px")
    else:
        ui_root = payload["ui_state_root"]
        if ui_root is not None and not isinstance(ui_root, str):
            raise AssertionError(f"{expected_scenario}.ui_state_root must be str or None, got {ui_root!r}")
        prim = (
            None
            if payload["primary_root_buttons"] is None
            else assert_int_not_bool(payload["primary_root_buttons"], f"{expected_scenario}.primary_root_buttons")
        )
        tot = (
            None
            if payload["total_root_buttons"] is None
            else assert_int_not_bool(payload["total_root_buttons"], f"{expected_scenario}.total_root_buttons")
        )
        ratio_root = (
            None
            if payload["open_stage_ratio_root"] is None
            else assert_number_not_bool(payload["open_stage_ratio_root"], f"{expected_scenario}.open_stage_ratio_root")
        )
        ratio_exec = (
            None
            if payload["open_stage_ratio_executing"] is None
            else assert_number_not_bool(
                payload["open_stage_ratio_executing"], f"{expected_scenario}.open_stage_ratio_executing"
            )
        )
        top_px = (
            None
            if payload["top_chrome_px"] is None
            else assert_number_not_bool(payload["top_chrome_px"], f"{expected_scenario}.top_chrome_px")
        )
        bot_px = (
            None
            if payload["bottom_chrome_px"] is None
            else assert_number_not_bool(payload["bottom_chrome_px"], f"{expected_scenario}.bottom_chrome_px")
        )

    assert_bool(payload["has_permanent_sidebars"], f"{expected_scenario}.has_permanent_sidebars")
    assert_bool(payload["back_row_visible"], f"{expected_scenario}.back_row_visible")
    assert_bool(payload["reserve_vent_pill_visible"], f"{expected_scenario}.reserve_vent_pill_visible")
    assert_bool(payload["strain_pill_visible"], f"{expected_scenario}.strain_pill_visible")
    assert_bool(payload["dragon_cmd_visible"], f"{expected_scenario}.dragon_cmd_visible")
    assert_str_list(payload["completed_beats"], f"{expected_scenario}.completed_beats")
    assert_str_list(payload["unlocked_features"], f"{expected_scenario}.unlocked_features")
    assert_str_list(payload["unlocked_zones"], f"{expected_scenario}.unlocked_zones")

    if not isinstance(payload["details"], dict):
        raise AssertionError(
            f"{expected_scenario}.details must be a JSON object (dict), got {type(payload['details']).__name__}"
        )

    if is_combat:
        assert_combat_hud_budgets(payload)
    else:
        if payload["has_permanent_sidebars"] is not False:
            raise AssertionError(f"{expected_scenario}: has_permanent_sidebars must be False")
        if prim is not None and not (0 <= prim <= MAX_PRIMARY_ROOT_BUTTONS):
            raise AssertionError(f"{expected_scenario}: primary_root_buttons {prim} out of [0..{MAX_PRIMARY_ROOT_BUTTONS}]")
        if tot is not None and not (0 <= tot <= MAX_TOTAL_ROOT_BUTTONS):
            raise AssertionError(f"{expected_scenario}: total_root_buttons {tot} out of [0..{MAX_TOTAL_ROOT_BUTTONS}]")
        if ratio_root is not None and (not (0.0 <= ratio_root <= 1.0) or (ratio_root > 0.0 and ratio_root < MIN_OPEN_STAGE_ROOT)):
            raise AssertionError(f"{expected_scenario}: open_stage_ratio_root {ratio_root} invalid")
        if ratio_exec is not None and (not (0.0 <= ratio_exec <= 1.0) or (ratio_exec > 0.0 and ratio_exec < MIN_OPEN_STAGE_EXECUTING)):
            raise AssertionError(f"{expected_scenario}: open_stage_ratio_executing {ratio_exec} invalid")
        if top_px is not None and not (0.0 <= top_px <= MAX_TOP_CHROME_PX):
            raise AssertionError(f"{expected_scenario}: top_chrome_px {top_px} exceeds {MAX_TOP_CHROME_PX}")
        if bot_px is not None and not (0.0 <= bot_px <= MAX_BOTTOM_CHROME_PX):
            raise AssertionError(f"{expected_scenario}: bottom_chrome_px {bot_px} exceeds {MAX_BOTTOM_CHROME_PX}")

    return payload


def assert_combat_hud_budgets(payload: Mapping[str, Any]) -> None:
    """Enforce BoF III/IV open-stage viewport, button-cap, chrome-height, and sidebar budgets."""
    scen = payload.get("scenario", "<unknown>")
    if payload.get("ui_state_root") != "CommandRoot":
        raise AssertionError(f"{scen}: expected ui_state_root=='CommandRoot', got {payload.get('ui_state_root')!r}")

    prim = assert_int_not_bool(payload["primary_root_buttons"], f"{scen}.primary_root_buttons")
    tot = assert_int_not_bool(payload["total_root_buttons"], f"{scen}.total_root_buttons")
    if prim < 1 or prim > MAX_PRIMARY_ROOT_BUTTONS:
        raise AssertionError(
            f"{scen}: primary_root_buttons={prim} violates required range [1..{MAX_PRIMARY_ROOT_BUTTONS}]"
        )
    if tot < prim or tot > MAX_TOTAL_ROOT_BUTTONS:
        raise AssertionError(
            f"{scen}: total_root_buttons={tot} violates required range [{prim}..{MAX_TOTAL_ROOT_BUTTONS}]"
        )

    ratio_root = assert_number_not_bool(payload["open_stage_ratio_root"], f"{scen}.open_stage_ratio_root")
    ratio_exec = assert_number_not_bool(payload["open_stage_ratio_executing"], f"{scen}.open_stage_ratio_executing")
    if not (MIN_OPEN_STAGE_ROOT <= ratio_root <= 1.0):
        raise AssertionError(
            f"{scen}: open_stage_ratio_root={ratio_root:.4f} violates >= {MIN_OPEN_STAGE_ROOT}"
        )
    if not (MIN_OPEN_STAGE_EXECUTING <= ratio_exec <= 1.0):
        raise AssertionError(
            f"{scen}: open_stage_ratio_executing={ratio_exec:.4f} violates >= {MIN_OPEN_STAGE_EXECUTING}"
        )
    if ratio_exec <= ratio_root:
        raise AssertionError(
            f"{scen}: open_stage_ratio_executing ({ratio_exec:.4f}) must strictly exceed "
            f"open_stage_ratio_root ({ratio_root:.4f})"
        )

    top_px = assert_number_not_bool(payload["top_chrome_px"], f"{scen}.top_chrome_px")
    bot_px = assert_number_not_bool(payload["bottom_chrome_px"], f"{scen}.bottom_chrome_px")
    if not (0.0 < top_px <= MAX_TOP_CHROME_PX):
        raise AssertionError(f"{scen}: top_chrome_px={top_px} violates (0, {MAX_TOP_CHROME_PX}]")
    if not (0.0 < bot_px <= MAX_BOTTOM_CHROME_PX):
        raise AssertionError(f"{scen}: bottom_chrome_px={bot_px} violates (0, {MAX_BOTTOM_CHROME_PX}]")

    if assert_bool(payload["has_permanent_sidebars"], f"{scen}.has_permanent_sidebars") is not False:
        raise AssertionError(f"{scen}: has_permanent_sidebars must be False (0px permanent sidebars)")


def assert_stage_progressive_disclosure(
    payload: Mapping[str, Any],
    *,
    expected_stage: int,
    expected_party_count: int,
) -> None:
    """Validate stage-accurate progressive HUD disclosure and feature/zone locks."""
    scen = payload.get("scenario", f"stage_{expected_stage}")
    party_count = assert_int_not_bool(payload["party_count"], f"{scen}.party_count")
    if party_count != expected_party_count:
        raise AssertionError(f"{scen}: expected party_count=={expected_party_count}, got {party_count}")

    stage_index = assert_int_not_bool(payload["stage_index"], f"{scen}.stage_index")
    if expected_stage < 5:
        if stage_index != expected_stage:
            raise AssertionError(f"{scen}: expected stage_index=={expected_stage}, got {stage_index}")
    elif stage_index < 5:
        raise AssertionError(f"{scen}: expected stage_index>=5 for full stage/sandbox, got {stage_index}")

    back_vis = assert_bool(payload["back_row_visible"], f"{scen}.back_row_visible")
    vent_vis = assert_bool(payload["reserve_vent_pill_visible"], f"{scen}.reserve_vent_pill_visible")
    strain_vis = assert_bool(payload["strain_pill_visible"], f"{scen}.strain_pill_visible")
    dragon_vis = assert_bool(payload["dragon_cmd_visible"], f"{scen}.dragon_cmd_visible")
    unlocked_features = set(assert_str_list(payload["unlocked_features"], f"{scen}.unlocked_features"))
    unlocked_zones = set(assert_str_list(payload["unlocked_zones"], f"{scen}.unlocked_zones"))
    completed_beats = set(assert_str_list(payload["completed_beats"], f"{scen}.completed_beats"))

    if expected_party_count < 4:
        if back_vis is not False:
            raise AssertionError(f"{scen}: back_row_visible must be False for party_count={expected_party_count}")
        if vent_vis is not False:
            raise AssertionError(
                f"{scen}: reserve_vent_pill_visible must be False for party_count={expected_party_count}"
            )
    else:
        if back_vis is not True:
            raise AssertionError(f"{scen}: back_row_visible must be True for party_count={expected_party_count}")
        # For Stage 3 / Sandbox, reserve_vent_pill_visible is a valid bool (checked above);
        # internal 0%-vs-high-Strain toggle is certified by passed==True and errors==[].

    if expected_stage < 2:
        if strain_vis is not False:
            raise AssertionError(f"{scen}: strain_pill_visible must be False before Stage 2")
        if dragon_vis is not False:
            raise AssertionError(f"{scen}: dragon_cmd_visible must be False before Stage 2")
    else:
        if strain_vis is not True:
            raise AssertionError(f"{scen}: strain_pill_visible must be True at Stage {expected_stage}")
        if dragon_vis is not True:
            raise AssertionError(f"{scen}: dragon_cmd_visible must be True at Stage {expected_stage}")

    expected_feats = expected_features_at_stage(expected_stage)
    missing_feats = sorted(expected_feats - unlocked_features)
    if missing_feats:
        raise AssertionError(f"{scen}: missing expected feature flags for Stage {expected_stage}: {missing_feats}")

    # For all campaign stages 0..4, no future story beats beyond expected_stage may appear in completed_beats.
    if 0 <= expected_stage < len(CANONICAL_STORY_BEAT_IDS) - 1:
        forbidden_beats = set(CANONICAL_STORY_BEAT_IDS[expected_stage + 1 :]) & completed_beats
        if forbidden_beats:
            raise AssertionError(
                f"{scen}: Stage {expected_stage} leaked future completed beats: {sorted(forbidden_beats)}"
            )

    if expected_stage == 0:
        for premature in ("feature_dragon_loom", "feature_reserve_lanes", "feature_kith_resonance", "feature_formations"):
            if premature in unlocked_features:
                raise AssertionError(f"{scen}: Stage 0 prematurely unlocked {premature}")
        if "zone_pastoral_valley" not in unlocked_zones:
            raise AssertionError(f"{scen}: Stage 0 missing zone_pastoral_valley")
        for locked_zone in ("zone_frontier_haven", "zone_ancient_ruins"):
            if locked_zone in unlocked_zones:
                raise AssertionError(f"{scen}: Stage 0 prematurely unlocked {locked_zone}")
    elif expected_stage == 1:
        for premature in ("feature_dragon_loom", "feature_reserve_lanes"):
            if premature in unlocked_features:
                raise AssertionError(f"{scen}: Stage 1 prematurely unlocked {premature}")
        for locked_zone in ("zone_frontier_haven", "zone_ancient_ruins"):
            if locked_zone in unlocked_zones:
                raise AssertionError(f"{scen}: Stage 1 prematurely unlocked {locked_zone}")
    elif expected_stage == 2:
        if "feature_reserve_lanes" in unlocked_features:
            raise AssertionError(f"{scen}: Stage 2 prematurely unlocked feature_reserve_lanes")
        for locked_zone in ("zone_frontier_haven", "zone_ancient_ruins"):
            if locked_zone in unlocked_zones:
                raise AssertionError(f"{scen}: Stage 2 prematurely unlocked {locked_zone}")
    elif expected_stage in (3, 4):
        if "zone_frontier_haven" not in unlocked_zones:
            raise AssertionError(f"{scen}: Stage {expected_stage} must unlock zone_frontier_haven")
        if "zone_ancient_ruins" in unlocked_zones:
            raise AssertionError(f"{scen}: Stage {expected_stage} prematurely unlocked zone_ancient_ruins")
    elif expected_stage >= 5:
        for zone_id in CANONICAL_ZONES:
            if zone_id not in unlocked_zones:
                raise AssertionError(f"{scen}: Stage {expected_stage} missing unlocked zone {zone_id}")


def normalize_snake_enum(raw: Any) -> str:
    """Normalize a PascalCase, kebab-case, or snake_case enum string to lower_snake_case."""
    if not isinstance(raw, str):
        return ""
    s = re.sub(r"([a-z0-9])([A-Z])", r"\1_\2", raw.strip()).lower()
    return s.replace("-", "_").replace(" ", "_")


_normalize_snake_enum = normalize_snake_enum


def get_beat_dialogue_lines(beat: Mapping[str, Any]) -> list[dict[str, Any]]:
    """Tolerantly extract beat dialogue lines (accepts 'dialogue_lines' or 'lines')."""
    lines = beat.get("dialogue_lines")
    if lines is None:
        lines = beat.get("lines")
    if not isinstance(lines, list):
        raise AssertionError(f"Story beat {beat.get('id')!r}: missing dialogue_lines/lines list")
    return lines


def assert_story_beats_contract(
    world_slice: Mapping[str, Any],
    heroes_data: Mapping[str, Any],
    aspects_data: Mapping[str, Any],
    mentors_data: Mapping[str, Any],
) -> list[dict[str, Any]]:
    """Validate data/world_slice.json story_beats structure, DAG acyclicity, and cross-table integrity."""
    beats = world_slice.get("story_beats")
    if not isinstance(beats, list) or len(beats) != 6:
        raise AssertionError(
            f"world_slice.json must define exact 6 story_beats, got {type(beats).__name__} len={len(beats) if isinstance(beats, list) else 'N/A'}"
        )

    hero_ids = {h["id"] for h in heroes_data.get("heroes", []) if isinstance(h, dict) and "id" in h}
    zone_ids = {z["id"] for z in world_slice.get("zones", []) if isinstance(z, dict) and "id" in z}
    mentor_ids = {m["id"] for m in mentors_data.get("mentors", []) if isinstance(m, dict) and "id" in m}
    aspect_ids: set[str] = set()
    for section in ("chassis", "affinities", "catalysts"):
        for entry in aspects_data.get(section, []):
            if isinstance(entry, dict) and "id" in entry:
                aspect_ids.add(entry["id"])

    seen_ids: set[str] = set()
    seen_stages: set[int] = set()
    by_id: dict[str, dict[str, Any]] = {}

    for beat in beats:
        if not isinstance(beat, dict):
            raise AssertionError(f"story_beats entry must be dict, got {type(beat).__name__}")
        bid = beat.get("id")
        if not isinstance(bid, str) or not bid.strip():
            raise AssertionError(f"story_beats entry missing non-empty id: {beat!r}")
        if bid in seen_ids:
            raise AssertionError(f"Duplicate story_beat id: {bid!r}")
        seen_ids.add(bid)
        by_id[bid] = beat

        stage = assert_int_not_bool(beat.get("stage_index"), f"{bid}.stage_index")
        if stage in seen_stages:
            raise AssertionError(f"Duplicate story_beat stage_index: {stage}")
        seen_stages.add(stage)

    if seen_stages != {0, 1, 2, 3, 4, 5}:
        raise AssertionError(f"story_beats stage_index set must be {{0..5}}, got {sorted(seen_stages)}")

    ordered = sorted(beats, key=lambda b: b["stage_index"])
    actual_ids = tuple(b["id"] for b in ordered)
    if actual_ids != CANONICAL_STORY_BEAT_IDS:
        raise AssertionError(f"Expected canonical beat order {CANONICAL_STORY_BEAT_IDS}, got {actual_ids}")

    # Validate DAG acyclicity on prerequisite_beat_ids (Kahn's topological sort).
    indegree: dict[str, int] = {b["id"]: 0 for b in ordered}
    dependents: dict[str, list[str]] = {b["id"]: [] for b in ordered}
    for b in ordered:
        bid = b["id"]
        prereqs = assert_str_list(b.get("prerequisite_beat_ids", []), f"{bid}.prerequisite_beat_ids")
        if b["stage_index"] == 0 and len(prereqs) != 0:
            raise AssertionError(f"{bid} (Stage 0) must have 0 prerequisite_beat_ids, got {prereqs!r}")
        for pre in prereqs:
            if pre == bid:
                raise AssertionError(f"{bid} has self-dependency in prerequisite_beat_ids")
            if pre not in by_id:
                raise AssertionError(f"{bid} references unknown prerequisite beat {pre!r}")
            indegree[bid] += 1
            dependents[pre].append(bid)

    queue = deque([bid for bid, deg in indegree.items() if deg == 0])
    visited = 0
    while queue:
        cur = queue.popleft()
        visited += 1
        for nxt in dependents[cur]:
            indegree[nxt] -= 1
            if indegree[nxt] == 0:
                queue.append(nxt)
    if visited != len(ordered):
        raise AssertionError("story_beats prerequisite_beat_ids graph contains a cycle!")

    # Cross-table referential validation & canonical recruit/unlock checks.
    recruited_companions: list[str] = []
    all_unlocked_flags: set[str] = set()
    all_unlocked_zones: set[str] = set()
    all_unlocked_mentors: set[str] = set()
    all_unlocked_aspects: set[str] = set()

    for b in ordered:
        bid = b["id"]
        stage = b["stage_index"]
        if not isinstance(b.get("title"), str) or not b["title"].strip():
            raise AssertionError(f"{bid}: missing non-empty title")
        zid = b.get("zone_id")
        if zid not in zone_ids:
            raise AssertionError(f"{bid}: unknown zone_id {zid!r}")
        if stage == 3 and zid not in ("zone_pastoral_valley", "zone_frontier_haven"):
            raise AssertionError(f"{bid}: unexpected Stage 3 zone_id {zid!r}")
        if stage != 3 and zid != "zone_pastoral_valley":
            raise AssertionError(f"{bid}: expected zone_pastoral_valley, got {zid!r}")

        trig = normalize_snake_enum(b.get("trigger_type"))
        if trig not in STORY_BEAT_TRIGGER_TYPES:
            raise AssertionError(f"{bid}: invalid trigger_type {b.get('trigger_type')!r}")
        if stage == 0 and trig != "on_zone_enter":
            raise AssertionError(f"{bid}: Stage 0 trigger_type must be on_zone_enter, got {trig!r}")
        if stage == 1 and trig not in ("on_interact_landmark", "on_pack_defeated"):
            raise AssertionError(f"{bid}: Stage 1 trigger_type must be on_interact_landmark or on_pack_defeated, got {trig!r}")

        rec = b.get("recruit_hero_id")
        if stage == 0:
            if rec not in (None, "", "hero_kael"):
                raise AssertionError(f"{bid}: Stage 0 recruit_hero_id must be null or 'hero_kael', got {rec!r}")
        else:
            if rec not in hero_ids:
                raise AssertionError(f"{bid}: unknown recruit_hero_id {rec!r}")
            if rec == "hero_kael":
                raise AssertionError(f"{bid}: hero_kael must not be re-recruited in Stage {stage}")
            if rec in recruited_companions:
                raise AssertionError(f"{bid}: duplicate recruit_hero_id {rec!r}")
            recruited_companions.append(rec)

        for flag in assert_str_list(b.get("unlocks_feature_flags", []), f"{bid}.unlocks_feature_flags"):
            if flag not in CANONICAL_FEATURE_FLAG_VALUES:
                raise AssertionError(f"{bid}: unknown feature flag {flag!r}")
            all_unlocked_flags.add(flag)
        for uz in assert_str_list(b.get("unlocks_zone_ids", []), f"{bid}.unlocks_zone_ids"):
            if uz not in zone_ids:
                raise AssertionError(f"{bid}: unknown unlocks_zone_id {uz!r}")
            all_unlocked_zones.add(uz)
        for ua in assert_str_list(b.get("unlocks_aspect_ids", []), f"{bid}.unlocks_aspect_ids"):
            if ua not in aspect_ids:
                raise AssertionError(f"{bid}: unknown unlocks_aspect_id {ua!r}")
            all_unlocked_aspects.add(ua)
        for um in assert_str_list(b.get("unlocks_mentor_ids", []), f"{bid}.unlocks_mentor_ids"):
            if um not in mentor_ids:
                raise AssertionError(f"{bid}: unknown unlocks_mentor_id {um!r}")
            all_unlocked_mentors.add(um)

        lines = get_beat_dialogue_lines(b)
        if len(lines) == 0:
            raise AssertionError(f"{bid}: dialogue_lines must be non-empty")
        for idx, line in enumerate(lines):
            if not isinstance(line, dict):
                raise AssertionError(f"{bid}: dialogue line {idx} must be object")
            if not isinstance(line.get("text"), str) or not line["text"].strip():
                raise AssertionError(f"{bid}: dialogue line {idx} missing non-empty text")
            if "expression" in line and line["expression"] is not None:
                if not isinstance(line["expression"], str) or not line["expression"].strip():
                    raise AssertionError(f"{bid}: dialogue line {idx} has invalid expression {line['expression']!r}")

    if tuple(recruited_companions) != CANONICAL_COMPANION_IDS:
        raise AssertionError(
            f"Expected companion recruitment order {CANONICAL_COMPANION_IDS}, got {tuple(recruited_companions)}"
        )
    missing_flags = sorted(CANONICAL_FEATURE_FLAG_VALUES - all_unlocked_flags)
    if missing_flags:
        raise AssertionError(f"story_beats combined failed to unlock canonical feature flags: {missing_flags}")

    return ordered


def assert_pack_valley_scout_contract(
    enemies_data: Mapping[str, Any],
    heroes_data: Mapping[str, Any],
) -> dict[str, Any]:
    """Validate additive pack_valley_scout calibration for Solo Lv 10 Kael."""
    packs = {p["id"]: p for p in enemies_data.get("encounter_packs", []) if isinstance(p, dict) and "id" in p}
    enemies = {e["id"]: e for e in enemies_data.get("enemies", []) if isinstance(e, dict) and "id" in e}
    heroes = {h["id"]: h for h in heroes_data.get("heroes", []) if isinstance(h, dict) and "id" in h}

    if "pack_valley_scout" not in packs:
        raise AssertionError("data/enemies.json missing required additive pack 'pack_valley_scout'")

    pack = packs["pack_valley_scout"]
    if pack.get("zone_id") != "zone_pastoral_valley":
        raise AssertionError(f"pack_valley_scout zone_id must be 'zone_pastoral_valley', got {pack.get('zone_id')!r}")
    if pack.get("is_boss_encounter") is not False:
        raise AssertionError(f"pack_valley_scout must have is_boss_encounter==False, got {pack.get('is_boss_encounter')!r}")

    enemy_ids = pack.get("enemy_ids")
    if not isinstance(enemy_ids, list) or len(enemy_ids) != 1:
        raise AssertionError(f"pack_valley_scout must contain exactly 1 enemy, got {enemy_ids!r}")

    eid = enemy_ids[0]
    if eid not in enemies:
        raise AssertionError(f"pack_valley_scout references unknown enemy_id {eid!r}")
    enemy = enemies[eid]
    if enemy.get("is_boss") is True:
        raise AssertionError(f"pack_valley_scout enemy {eid!r} must not be a boss")

    pack_level = assert_int_not_bool(pack.get("pack_level"), "pack_valley_scout.pack_level")
    if not (3 <= pack_level <= 10):
        raise AssertionError(
            f"pack_valley_scout.pack_level={pack_level} must be in [3..10] "
            f"(>=3 prevents Instant Field-Clear at Lv 10; <=10 calibrated for Solo Kael)"
        )

    par_rounds = assert_int_not_bool(pack.get("par_rounds"), "pack_valley_scout.par_rounds")
    if not (1 <= par_rounds <= 3):
        raise AssertionError(f"pack_valley_scout.par_rounds={par_rounds} must be in [1..3]")

    if "hero_kael" not in heroes:
        raise AssertionError("data/heroes.json missing required protagonist 'hero_kael'")
    kael_stats = heroes["hero_kael"].get("slice_lv10_stats")
    if not isinstance(kael_stats, dict) or "hp" not in kael_stats:
        raise AssertionError("hero_kael missing slice_lv10_stats.hp")
    kael_hp = assert_int_not_bool(kael_stats["hp"], "hero_kael.slice_lv10_stats.hp")

    enemy_stats = enemy.get("stats")
    if not isinstance(enemy_stats, dict) or "hp" not in enemy_stats:
        raise AssertionError(f"pack_valley_scout enemy {eid!r} missing stats.hp")
    enemy_hp = assert_int_not_bool(enemy_stats["hp"], f"{eid}.stats.hp")
    if not (50 <= enemy_hp < int(2.5 * kael_hp)):
        raise AssertionError(
            f"pack_valley_scout enemy {eid!r} HP={enemy_hp} outside Solo Kael reasonable range [50, {int(2.5 * kael_hp)})"
        )

    return pack


def assert_project_godot_tab_conflict_resolved(input_actions: Mapping[str, dict[str, Any]]) -> None:
    """Validate that KEY_TAB (4194306) no longer collides between ui_focus_next and custom actions."""
    if "cycle_leader_next" not in input_actions:
        raise AssertionError("godot/project.godot missing required [input] action 'cycle_leader_next'")

    # Effective keycodes bound to Godot's ui_focus_next (defaults to KEY_TAB=4194306 unless overridden).
    if "ui_focus_next" in input_actions:
        focus_keys = set(input_actions["ui_focus_next"].get("keycodes", set()))
    else:
        focus_keys = {GODOT_KEY_TAB}

    cycle_keys = set(input_actions["cycle_leader_next"].get("keycodes", set()))
    overlap_cycle = focus_keys & cycle_keys
    if overlap_cycle:
        raise AssertionError(
            f"godot/project.godot Tab conflict unresolved: cycle_leader_next collides with ui_focus_next on keycode(s) {sorted(overlap_cycle)}"
        )

    # Also verify NO custom action collides with ui_focus_next on KEY_TAB.
    for action_name, info in input_actions.items():
        if action_name.startswith("ui_"):
            continue
        keys = set(info.get("keycodes", set()))
        if GODOT_KEY_TAB in keys and GODOT_KEY_TAB in focus_keys:
            raise AssertionError(
                f"godot/project.godot custom action {action_name!r} still collides with ui_focus_next on KEY_TAB ({GODOT_KEY_TAB})"
            )


def assert_gitignore_protects_agents(gitignore_text: str) -> None:
    """Assert .gitignore has an active non-comment ignore rule covering .agents/."""
    for raw_line in gitignore_text.splitlines():
        line = raw_line.strip()
        if not line or line.startswith("#"):
            continue
        if line in (".agents/", ".agents", "/.agents/", "/.agents"):
            return
    raise AssertionError(".gitignore is missing an active ignore rule for '.agents/'")


def assert_markdown_hygiene(text: str, label: str, *, min_lines: int = 30) -> None:
    """Assert markdown file is non-trivial, has an H1 heading, balanced fences, and zero placeholders."""
    lines = text.splitlines()
    if len(lines) < min_lines:
        raise AssertionError(f"{label}: expected >= {min_lines} lines, got {len(lines)}")
    if not any(line.startswith("# ") for line in lines):
        raise AssertionError(f"{label}: missing top-level H1 ('# ') heading")
    fence_count = sum(1 for line in lines if line.lstrip().startswith("```"))
    if fence_count % 2 != 0:
        raise AssertionError(f"{label}: unbalanced fenced code blocks (count={fence_count})")
    placeholder_match = re.search(r"\b(TODO|TBD|FIXME|LOREM\s+IPSUM)\b", text)
    if placeholder_match:
        raise AssertionError(f"{label}: contains forbidden placeholder marker {placeholder_match.group(0)!r}")


def assert_semantic_patterns(text: str, patterns: Sequence[tuple[str, str]], label: str) -> None:
    """Assert every (concept_name, regex_pattern) matches text case-insensitively."""
    missing: list[str] = []
    for concept, pattern in patterns:
        if not re.search(pattern, text, flags=re.IGNORECASE | re.MULTILINE):
            missing.append(f"{concept} (/{pattern}/)")
    if missing:
        raise AssertionError(f"{label}: missing expected semantic requirement(s): {', '.join(missing)}")


def assert_no_godot_runtime_leaks(output_text: str, label: str) -> None:
    """Assert headless Godot stdout+stderr contains zero script errors, exceptions, or ObjectDB leaks."""
    forbidden_patterns = (
        r"SCRIPT ERROR:",
        r"ObjectDB instances leaked",
        r"RID allocations.*were leaked",
        r"NullReferenceException",
        r"Unhandled exception",
        r"\[SMOKE TEST FAIL\]",
    )
    for pat in forbidden_patterns:
        match = re.search(pat, output_text, flags=re.IGNORECASE)
        if match:
            raise AssertionError(f"{label}: detected runtime error/leak marker {match.group(0)!r}")
