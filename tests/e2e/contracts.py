"""Single source of truth for Dracokith E2E contracts grounded in PROJECT.md and locked Charter."""

from __future__ import annotations

import sys

sys.dont_write_bytecode = True

# 19 deliverable features from PROJECT.md § Feature Inventory (F20 is M5's final release gate).
CANONICAL_FEATURES: tuple[str, ...] = tuple(f"F{i:02d}" for i in range(1, 20))

FEATURE_TITLES: dict[str, str] = {
    "F01": "BoF III & IV Combat UI/UX & Onboarding Research Dossiers",
    "F02": "Design Spec Revisions & Combat UI/Onboarding Spec",
    "F03": "Git Hygiene (.gitignore Protection for .agents/)",
    "F04": "Dynamic Variable Party Size (1..6) & Vacant-Slot (-1) Normalization",
    "F05": "Unrecruited-Hero Isolation in Bonds, Meals, Banter & Moral Choices",
    "F06": "ProgressionState, CanonicalFeatureFlags & StoryProgressionEngine",
    "F07": "Data-Driven 6-Stage Organic Arc (world_slice.json) & Solo Intro Pack (enemies.json)",
    "F08": "Core Mechanic-Unlock Guardrails, Playtest Debug Presets & Core Unit Tests",
    "F09": "Open-Stage Viewport Budget & Visual Declutter (>= 72% Input / >= 88% Executing)",
    "F10": "6-State Progressive Disclosure Combat FSM & Compact 4-5 Root Command Menu",
    "F11": "Direct On-Stage 3D Target Reticle, Raycast Picking & Free QuickInspect (Scan) Popover",
    "F12": "Inline BoF IV Row Swapping, Contextual Reserve Vent Pill & Unified Tactics Drawer",
    "F13": "Slim Top Initiative Ribbon, Color-Coded Rim, Live Chain Preview & Progressive Strain Pill",
    "F14": "Combat Input Ergonomics, Sequential Auto-Advance/Auto-Execute & Focus Hygiene",
    "F15": "Progressive AspectLoomModalController",
    "F16": "Title Screen Adventure vs Sandbox Split & F1 Stage Jumper",
    "F17": "Overworld Story Triggers, Bottom-Frame Live-World Dialogue & Companion Recruitment Cutscenes",
    "F18": "Dynamic 1-6 Hero World/Camp/Codex Scaling, Progressive Exploration HUD & World Map",
    "F19": "Headless Godot 4.8 UX/Campaign Smoke & E2E Probe Harness",
}

# Exact 13 CanonicalFeatureFlags constants from PROJECT.md § Interface Contracts § 2.
CANONICAL_FEATURE_FLAGS: dict[str, str] = {
    "BasicCombat": "feature_basic_combat",
    "HeroSkills": "feature_hero_skills",
    "ScanCodex": "feature_scan_codex",
    "ElementalCombos": "feature_elemental_combos",
    "DragonLoom": "feature_dragon_loom",
    "Formations": "feature_formations",
    "KithResonance": "feature_kith_resonance",
    "ReserveLanes": "feature_reserve_lanes",
    "CampfireLoops": "feature_campfire_loops",
    "MentorsCodex": "feature_mentors_codex",
    "HavenHub": "feature_haven_hub",
    "FastTravel": "feature_fast_travel",
    "CozyLoops": "feature_cozy_loops",
}
CANONICAL_FEATURE_FLAG_VALUES: frozenset[str] = frozenset(CANONICAL_FEATURE_FLAGS.values())

# Exact 6 canonical story beats in recruitment order (PROJECT.md § Interface Contracts § 1).
CANONICAL_STORY_BEAT_IDS: tuple[str, ...] = (
    "beat_00_valley_arrival",
    "beat_01_recruit_torin",
    "beat_02_recruit_lyra_loom",
    "beat_03_recruit_brenna_reserve",
    "beat_04_recruit_juno",
    "beat_05_recruit_nyssa_bond",
)

CANONICAL_RECRUIT_ORDER: tuple[str, ...] = (
    "hero_kael",
    "hero_torin",
    "hero_lyra",
    "hero_brenna",
    "hero_juno",
    "hero_nyssa",
)

CANONICAL_COMPANION_IDS: tuple[str, ...] = (
    "hero_torin",
    "hero_lyra",
    "hero_brenna",
    "hero_juno",
    "hero_nyssa",
)

# Cumulative feature flags unlocked at each stage 0..5.
STAGE_NEW_FEATURES: dict[int, frozenset[str]] = {
    0: frozenset({"feature_basic_combat", "feature_hero_skills"}),
    1: frozenset({"feature_elemental_combos", "feature_scan_codex"}),
    2: frozenset({
        "feature_dragon_loom",
        "feature_kith_resonance",
        "feature_formations",
        "feature_campfire_loops",
    }),
    3: frozenset({
        "feature_reserve_lanes",
        "feature_haven_hub",
        "feature_mentors_codex",
        "feature_fast_travel",
    }),
    4: frozenset({"feature_cozy_loops"}),
    5: frozenset(),
}


def expected_features_at_stage(stage: int) -> frozenset[str]:
    acc: set[str] = set()
    for s in range(0, min(stage, 5) + 1):
        acc.update(STAGE_NEW_FEATURES[s])
    return frozenset(acc)


STAGE_UNLOCKED_ZONES: dict[int, frozenset[str]] = {
    0: frozenset({"zone_pastoral_valley"}),
    1: frozenset({"zone_pastoral_valley"}),
    2: frozenset({"zone_pastoral_valley"}),
    3: frozenset({"zone_pastoral_valley", "zone_frontier_haven"}),
    4: frozenset({"zone_pastoral_valley", "zone_frontier_haven"}),
    5: frozenset({"zone_pastoral_valley", "zone_frontier_haven", "zone_ancient_ruins"}),
}

CANONICAL_ZONES: tuple[str, ...] = (
    "zone_pastoral_valley",
    "zone_frontier_haven",
    "zone_ancient_ruins",
)

CANONICAL_MENTORS: tuple[str, ...] = (
    "mentor_osric",
    "mentor_halda",
    "mentor_vess",
)

CANONICAL_VIGNETTES: tuple[str, ...] = (
    "vignette_lyra_01",
    "vignette_torin_01",
    "vignette_brenna_01",
    "vignette_juno_01",
    "vignette_nyssa_01",
)

CANONICAL_BANTER_IDS: tuple[str, ...] = (
    "banter_valley_arrival",
    "banter_ruins_strain",
    "banter_harmonious_hearth",
)

BASELINE_ENCOUNTER_PACKS: tuple[str, ...] = (
    "pack_valley_weak",
    "pack_valley_boars",
    "pack_valley_kites",
    "pack_ruins_sentinels",
    "pack_ruins_mites",
    "pack_boss_swarm",
    "pack_boss_warden",
    "pack_boss_duelist",
    "pack_haven_golem",
)

CANONICAL_DATA_FILES: tuple[str, ...] = (
    "heroes.json",
    "skills.json",
    "aspects.json",
    "enemies.json",
    "mentors.json",
    "items_and_crafting.json",
    "haven.json",
    "world_slice.json",
)

STORY_BEAT_TRIGGER_TYPES: frozenset[str] = frozenset({
    "manual",
    "on_zone_enter",
    "on_pack_defeated",
    "on_obstacle_cleared",
    "on_interact_landmark",
    "on_camp_rest",
    "on_shrine_looted",
})

COMBAT_UI_STATES: tuple[str, ...] = (
    "CommandRoot",
    "CommandSubDrawer",
    "TargetSelect",
    "QuickInspect",
    "Executing",
    "BattleSummary",
)

# 7 canonical Godot --e2e-probe scenarios from PROJECT.md § Interface Contracts § 3.
CANONICAL_GODOT_PROBES: tuple[str, ...] = (
    "combat_stage0_solo",
    "combat_stage1_duo",
    "combat_stage2_trio_loom",
    "combat_stage3_reserve",
    "combat_full_6_sandbox",
    "campaign_full_arc",
    "sandbox_and_f1_jump",
)

COMBAT_GODOT_PROBES: tuple[str, ...] = (
    "combat_stage0_solo",
    "combat_stage1_duo",
    "combat_stage2_trio_loom",
    "combat_stage3_reserve",
    "combat_full_6_sandbox",
)

CANONICAL_SMOKE_SUITES: tuple[str, ...] = (
    "all",
    "combat-ux",
    "campaign",
    "sandbox",
)

# Exact 21 guaranteed top-level JSON keys from PROJECT.md line 209.
PROBE_REQUIRED_KEYS: tuple[str, ...] = (
    "scenario",
    "passed",
    "errors",
    "party_count",
    "stage_index",
    "ui_state_root",
    "primary_root_buttons",
    "total_root_buttons",
    "open_stage_ratio_root",
    "open_stage_ratio_executing",
    "top_chrome_px",
    "bottom_chrome_px",
    "has_permanent_sidebars",
    "back_row_visible",
    "reserve_vent_pill_visible",
    "strain_pill_visible",
    "dragon_cmd_visible",
    "completed_beats",
    "unlocked_features",
    "unlocked_zones",
    "details",
)

# Quantitative Combat HUD UX Budgets (PROJECT.md § Architecture & § Interface Contracts § 3).
MIN_OPEN_STAGE_ROOT: float = 0.72
MIN_OPEN_STAGE_EXECUTING: float = 0.88
MAX_PRIMARY_ROOT_BUTTONS: int = 5
MAX_TOTAL_ROOT_BUTTONS: int = 10
MAX_TOP_CHROME_PX: float = 54.0
MAX_BOTTOM_CHROME_PX: float = 160.0

# Godot 4 physical_keycode for Key.Tab (0x400002 = 4194306).
GODOT_KEY_TAB: int = 4194306

# Charter-blacklisted item tokens (BalanceDataLoader.ForbiddenCharterItemTokens).
FORBIDDEN_CHARTER_ITEM_TOKENS: tuple[str, ...] = (
    "field_trap",
    "stealth_bait",
    "smoke_bomb",
    "skill_ink",
)

# Research & Design documentation paths.
RESEARCH_DOCS_M1: tuple[str, ...] = (
    "docs/research/breath-of-fire/02-bof3-ps1-golden-era.md",
    "docs/research/breath-of-fire/03-bof4-ps1-pinnacle.md",
    "docs/research/breath-of-fire/05-art-audio-worldbuilding-narrative.md",
    "docs/research/breath-of-fire/08-spiritual-successor-design-blueprint.md",
)

DESIGN_DOCS_M1: tuple[str, ...] = (
    "docs/design/01-decision-charter.md",
    "docs/design/02-working-cast-and-slice-spec.md",
    "docs/design/03-combat-and-kith-resonance-spec.md",
    "docs/design/04-combat-ui-and-onboarding-spec.md",
)

# Thresholds enforced by --self-test discovery audit.
MIN_TIER1_PER_FEATURE: int = 5
MIN_TIER2_PER_FEATURE: int = 5
MIN_TIER1_TOTAL: int = 95
MIN_TIER2_TOTAL: int = 95
MIN_TIER3_TOTAL: int = 19
MIN_TIER4_TOTAL: int = 10
MIN_GRAND_TOTAL: int = 219
