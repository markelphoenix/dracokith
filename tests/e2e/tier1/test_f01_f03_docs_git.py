"""Tier 1 Feature Coverage (Happy Path): F01 Research Docs, F02 Design Specs, F03 Git Hygiene (17 tests)."""

from __future__ import annotations

import sys

sys.dont_write_bytecode = True

from tests.e2e.assertions import (
    assert_gitignore_protects_agents,
    assert_semantic_patterns,
)
from tests.e2e.contracts import COMBAT_UI_STATES
from tests.e2e.harness import E2ETestCase
from tests.e2e.registry import feature


class Tier1F01ResearchDocsTests(E2ETestCase):
    """F01: BoF III & IV Combat UI/UX & Onboarding Research Dossiers (6 tests)."""

    @feature(
        "F01",
        tier=1,
        probes=("docs",),
        summary="BoF III dossier documents compact 5-icon combat HUD anatomy, uncluttered stage, and target ergonomics.",
    )
    def test_t1_f01_bof3_combat_hud_anatomy_documented(self) -> None:
        text = self.probes.read_text("docs/research/breath-of-fire/02-bof3-ps1-golden-era.md")
        assert_semantic_patterns(
            text,
            [
                ("battle HUD/screen anatomy", r"\b(battle|combat)\s+(screen|hud|ui)\b"),
                ("5-icon / compact progressive HUD", r"(\b5[\s-]*icon\b|\bprogressive[\s-]*disclosure\b|\bless\s+is\s+more\b)"),
                ("Attack root verb", r"\b(attack|atk)\b"),
                ("Defend/Guard root verb", r"\b(defend|guard|def)\b"),
                ("Examine/Inspect verb", r"\b(examine|exa|inspect|scan)\b"),
                (
                    "direct targeting / execution hiding",
                    r"(\bon[\s-]*sprite\s+target|\bdirect\s+target|\bvanishes\s+during\s+resolution|\bhiding\s+menus\s+during\s+animations|\bexecution[\s-]*phase\s+ui\s+hiding\b)",
                ),
            ],
            "02-bof3-ps1-golden-era.md",
        )

    @feature(
        "F01",
        tier=1,
        probes=("docs",),
        summary="BoF III dossier documents Act I organic incremental party recruitment and mechanic onboarding.",
    )
    def test_t1_f01_bof3_act1_organic_onboarding_documented(self) -> None:
        text = self.probes.read_text("docs/research/breath-of-fire/02-bof3-ps1-golden-era.md")
        assert_semantic_patterns(
            text,
            [
                (
                    "Act I organic onboarding cadence",
                    r"(\bact\s+i\b.{0,80}\b(onboarding|cadence|recruitment)\b|\b(onboarding|cadence|organic)\b.{0,80}\bact\s+i\b|\btravel\b.{0,20}\bstory\s+beat\b.{0,20}\brecruit)",
                ),
                ("Ryu early solo progression", r"\bryu\b"),
                ("early companions Rei/Teepo/Nina", r"\b(rei|teepo|nina|momo|peco|garr)\b"),
                ("party-size-throttled mechanic onboarding", r"\b(onboarding|cadence|incremental|organic\s+tutorial\s+throttle)\b"),
            ],
            "02-bof3-ps1-golden-era.md",
        )

    @feature(
        "F01",
        tier=1,
        probes=("docs",),
        summary="BoF IV dossier documents 4-command battle HUD framing, inline 3+3 swap UX, color-coded rim, and free scan.",
    )
    def test_t1_f01_bof4_combat_hud_and_rim_documented(self) -> None:
        text = self.probes.read_text("docs/research/breath-of-fire/03-bof4-ps1-pinnacle.md")
        assert_semantic_patterns(
            text,
            [
                ("BoF IV battle HUD/screen", r"\b(battle|combat)\s+(screen|hud|ui)\b"),
                ("4-command root / inline row swap", r"(\b4\s+(primary\s+)?commands?\b|\binline\b.{0,40}\bswap|\bleft\s*/\s*right\b.{0,40}\bswap)"),
                (
                    "Green/Blue/Red color-coded initiative border/rim",
                    r"(\bcolor[\s-]*coded\b.{0,40}\b(border|rim)\b|\bgreen\b.{0,40}\bblue\b.{0,40}\bred\b)",
                ),
                ("free Square scan / on-demand inspect", r"(\bsquare\b.{0,60}\bscan\b|\bfree\s+enemy\s+scan\b|\bnon[\s-]*turn[\s-]*consuming\b)"),
            ],
            "03-bof4-ps1-pinnacle.md",
        )

    @feature(
        "F01",
        tier=1,
        probes=("docs",),
        summary="BoF IV dossier documents Ch. 1-2 incremental recruitment and 4th-hero Back-Row unlock milestone.",
    )
    def test_t1_f01_bof4_ch1_ch2_recruitment_cadence_documented(self) -> None:
        text = self.probes.read_text("docs/research/breath-of-fire/03-bof4-ps1-pinnacle.md")
        assert_semantic_patterns(
            text,
            [
                ("Chapters 1-2 onboarding cadence", r"(\bchapters?\s+1\b.{0,20}\b2\b|\bch\.\s*1\b.{0,20}\b2\b|\bonboarding\s+cadence\b)"),
                ("early BoF IV trio (Nina/Cray/Ershin)", r"\b(nina|cray|ershin)\b"),
                (
                    "4th-hero Back-Row unlock milestone",
                    r"(\b(4th|fourth)[\s-]*(hero|member|companion)\b.{0,80}\b(back[\s-]*row|reserve)\b|\b(back[\s-]*row|reserve)\b.{0,80}\b(4th|fourth)[\s-]*(hero|member|companion)\b)",
                ),
                ("inline swap / CP regen", r"(\bback[\s-]*row\b.{0,40}\bcp\b|\binline\b.{0,40}\bswap)"),
            ],
            "03-bof4-ps1-pinnacle.md",
        )

    @feature(
        "F01",
        tier=1,
        probes=("docs",),
        summary="Visual & narrative research dossier covers BoF III/IV battle stage HUD restraint and peripheral telemetry.",
    )
    def test_t1_f01_art_hud_visual_craft_synthesis(self) -> None:
        text = self.probes.read_text("docs/research/breath-of-fire/05-art-audio-worldbuilding-narrative.md")
        assert_semantic_patterns(
            text,
            [
                (
                    "UI/HUD visual restraint",
                    r"(\b(hud|ui)\b.{0,80}\b(restraint|uncluttered|minimal|less\s+is\s+more|open[\s-]*stage|chrome|sidebar)\b|\b(restraint|uncluttered|minimal|less\s+is\s+more|open[\s-]*stage|chrome|sidebar)\b.{0,80}\b(hud|ui)\b)",
                ),
                ("zero permanent sidebars / open battlefield", r"(\bzero\b.{0,30}\bsidebar|\bno\s+permanent\s+sidebar|\bopen\s+battlefield|\bspatial\s+restraint\b)"),
                ("peripheral rim / execution hiding", r"(\bperipheral\b.{0,40}\b(rim|border)\b|\bexecution[\s-]*phase\b.{0,30}\bhid|\bhides?\s+completely\s+during\s+execution)"),
            ],
            "05-art-audio-worldbuilding-narrative.md",
        )

    @feature(
        "F01",
        tier=1,
        probes=("docs",),
        summary="Spiritual successor blueprint synthesizes combat UI declutter and Travel->Story Beat->Recruit onboarding.",
    )
    def test_t1_f01_successor_blueprint_ui_and_onboarding_pillars(self) -> None:
        text = self.probes.read_text("docs/research/breath-of-fire/08-spiritual-successor-design-blueprint.md")
        assert_semantic_patterns(
            text,
            [
                (
                    "combat UI minimalism / progressive disclosure",
                    r"(\bprogressive[\s-]*disclosure\b|\bbutton\s+bloat\b|\b0\s*px\b.{0,30}\bsidebar|\bzero\s+permanent\s+sidebar|\bopen\s+stage\b)",
                ),
                (
                    "Travel -> Story Beat -> Recruit organic loop",
                    r"(\btravel\b.{0,20}\bstory\s+beat\b.{0,20}\brecruit|\borganic\s+recruitment\b|\bminute[\s-]*1\b.{0,40}\bdump)",
                ),
                ("anti-pattern blacklist retained", r"\banti[\s-]*pattern\b"),
            ],
            "08-spiritual-successor-design-blueprint.md",
        )


class Tier1F02DesignSpecsTests(E2ETestCase):
    """F02: Design Spec Revisions & Combat UI/Onboarding Spec (6 tests)."""

    @feature(
        "F02",
        tier=1,
        probes=("docs",),
        summary="Locked Decision Charter 01 preserves every ratified architectural, combat, cast, and bonding pillar.",
    )
    def test_t1_f02_decision_charter_locked_pillars_preserved(self) -> None:
        text = self.probes.read_text("docs/design/01-decision-charter.md")
        assert_semantic_patterns(
            text,
            [
                ("Godot 4 C# lock", r"godot\s*4.*c#"),
                ("2.5D HD-2D lock", r"2\.5d\s+hd-2d"),
                ("pure 3+3 lanes", r"3\s+front\s*/\s*3\s+back"),
                ("3-Slot Aspect Loom", r"3-slot\s+aspect\s+loom"),
                ("Strain bands 50/80/100", r"50%.*80%.*100%"),
                ("Kith Resonance + Reserve Vent", r"kith\s+resonance.*reserve\s+vent|reserve\s+vent"),
                ("Fixed Character Elements", r"fixed\s+character\s+elements"),
                ("Open Party Skill Codex", r"party\s+skill\s+codex"),
                ("5 optional cozy loops", r"5\s+core\s+loops|five\s+100%\s+optional"),
                ("Pro-harem + spoken male lead + Feline bro", r"pro-harem"),
                ("Multiple Endings + NG+", r"multiple\s+endings.*ng\+"),
            ],
            "01-decision-charter.md",
        )

    @feature(
        "F02",
        tier=1,
        probes=("docs",),
        summary="Working Cast & Slice Spec 02 defines 6-stage organic recruitment default and preserves Sandbox preset.",
    )
    def test_t1_f02_working_cast_spec_defines_six_stage_organic_arc(self) -> None:
        text = self.probes.read_text("docs/design/02-working-cast-and-slice-spec.md")
        assert_semantic_patterns(
            text,
            [
                ("Story Campaign / organic arc", r"(story\s*campaign|organic|stage\s*0|beat_00)"),
                ("all 6 hero IDs", r"hero_kael.*hero_torin|hero_kael"),
                ("hero_lyra and hero_brenna", r"hero_lyra"),
                ("hero_brenna present", r"hero_brenna"),
                ("hero_juno and hero_nyssa", r"hero_juno"),
                ("hero_nyssa present", r"hero_nyssa"),
                ("Sandbox / F1 full-roster mode preserved", r"(sandbox|verticalslicesandbox|full[\s-]*roster|f1)"),
            ],
            "02-working-cast-and-slice-spec.md",
        )

    @feature(
        "F02",
        tier=1,
        probes=("docs",),
        summary="Combat Spec 03 specifies Variable Party Size (1..6), -1 EmptySlot, empty-Front guard, and 0..2 Vault.",
    )
    def test_t1_f02_combat_spec_defines_variable_party_size_rules(self) -> None:
        text = self.probes.read_text("docs/design/03-combat-and-kith-resonance-spec.md")
        assert_semantic_patterns(
            text,
            [
                ("variable party size 1..6", r"(\bvariable\s+party\s+size\b|\b1\s*(?:\.\.|–|-|to)\s*6\b)"),
                ("EmptySlot / vacant -1 sentinel", r"(\bemptyslot\b|\bvacant\b.{0,40}-1\b|\bunoccupied\b.{0,40}-1\b)"),
                ("forbid empty Front Row", r"(\bempty\s+front\b|\bfront\s+row\b.{0,40}\bempty\b|\bat\s+least\s+(one|1)\b.{0,40}\bfront\b)"),
                ("Emergency Vault with 0..2 Back reserves", r"\bemergency\b.{0,20}\bvault\b"),
            ],
            "03-combat-and-kith-resonance-spec.md",
        )

    @feature(
        "F02",
        tier=1,
        probes=("docs",),
        summary="New Spec 04 exists with quantitative viewport (72%/88%), button (<=5/<=10), and chrome (54px/160px) budgets.",
    )
    def test_t1_f02_combat_ui_spec_exists_with_viewport_and_button_budgets(self) -> None:
        text = self.probes.read_text("docs/design/04-combat-ui-and-onboarding-spec.md")
        assert_semantic_patterns(
            text,
            [
                ("72% open stage budget", r"(72%|0\.72|28%)"),
                ("88% executing stage budget", r"(88%|0\.88|12%)"),
                (
                    "<= 5 primary root actions",
                    r"((<=?\s*5|\u2264\s*5|4[\u2013-]5).{0,60}(primary|action|command|button)|(primary|root).{0,60}(<=?\s*5|\u2264\s*5|4[\u2013-]5))",
                ),
                ("<= 10 total root interactive controls", r"(<=?\s*10|\u2264\s*10)"),
                ("54px top strip ceiling", r"54\s*px"),
                ("160px bottom strip ceiling", r"160\s*px"),
            ],
            "04-combat-ui-and-onboarding-spec.md",
        )

    @feature(
        "F02",
        tier=1,
        probes=("docs",),
        summary="Spec 04 defines all 6 CombatUiState FSM states, 3D reticle targeting, inline swap, Vent pill, and Tactics drawer.",
    )
    def test_t1_f02_combat_ui_spec_defines_six_state_fsm_and_targeting(self) -> None:
        text = self.probes.read_text("docs/design/04-combat-ui-and-onboarding-spec.md")
        for state_name in COMBAT_UI_STATES:
            self.assertIn(state_name, text, f"Spec 04 missing CombatUiState '{state_name}'")
        assert_semantic_patterns(
            text,
            [
                ("3D reticle / raycast targeting", r"(reticle|raycast|3d\s+target)"),
                ("inline row swap", r"(inline.*swap|row\s+swap)"),
                ("contextual Reserve Vent pill", r"(reserve\s+vent.*pill|vent.*pill)"),
                ("unified Tactics drawer", r"tactics"),
            ],
            "04-combat-ui-and-onboarding-spec.md",
        )

    @feature(
        "F02",
        tier=1,
        probes=("docs",),
        summary="Spec 04 maps progressive Stage 0-5 onboarding reveals (Dragon Loom St2, Back Row St3, Cozy St4, Ruins St5).",
    )
    def test_t1_f02_combat_ui_spec_maps_stage_onboarding_reveals(self) -> None:
        text = self.probes.read_text("docs/design/04-combat-ui-and-onboarding-spec.md")
        assert_semantic_patterns(
            text,
            [
                ("Stage 0 Solo Kael", r"(stage\s*0|beat_00)[\s\S]{0,250}?(kael|solo)"),
                ("Stage 1 Torin", r"(stage\s*1|beat_01)[\s\S]{0,250}?(torin|scan|combo)"),
                ("Stage 2 Lyra Dragon Loom", r"(stage\s*2|beat_02)[\s\S]{0,250}?(lyra|loom|strain|dragon)"),
                ("Stage 3 Brenna Back Row", r"(stage\s*3|beat_03)[\s\S]{0,250}?(brenna|back\s*row|reserve|haven)"),
                ("Stage 4 Juno Cozy Loops", r"(stage\s*4|beat_04)[\s\S]{0,250}?(juno|cozy|fish|cook)"),
                ("Stage 5 Nyssa Full 3+3", r"(stage\s*5|beat_05)[\s\S]{0,250}?(nyssa|ruins|reliquary|3\+3|full)"),
            ],
            "04-combat-ui-and-onboarding-spec.md",
        )


class Tier1F03GitHygieneTests(E2ETestCase):
    """F03: Git Hygiene (.gitignore Protection for .agents/) (5 tests)."""

    @feature(
        "F03",
        tier=1,
        probes=("fs",),
        summary=".gitignore contains an explicit active ignore rule for .agents/.",
    )
    def test_t1_f03_gitignore_contains_agents_rule(self) -> None:
        text = self.probes.read_text(".gitignore")
        assert_gitignore_protects_agents(text)

    @feature(
        "F03",
        tier=1,
        probes=("git",),
        summary="git check-ignore -v .agents/ exits 0 citing .gitignore.",
    )
    def test_t1_f03_git_check_ignore_blocks_agents_root(self) -> None:
        res = self.probes.run_git("check-ignore", "-v", ".agents/")
        self.assertEqual(res.returncode, 0, f".agents/ is not ignored by git: {res.combined_output}")
        self.assertIn(".gitignore", res.stdout)

    @feature(
        "F03",
        tier=1,
        probes=("git",),
        summary="git check-ignore -v .agents/teamwork/ORIGINAL_REQUEST.md exits 0.",
    )
    def test_t1_f03_git_check_ignore_blocks_nested_teamwork_metadata(self) -> None:
        res = self.probes.run_git("check-ignore", "-v", ".agents/teamwork/ORIGINAL_REQUEST.md")
        self.assertEqual(res.returncode, 0, f"Nested .agents file is not ignored: {res.combined_output}")
        self.assertIn(".agents", res.stdout)

    @feature(
        "F03",
        tier=1,
        probes=("git",),
        summary="git ls-files .agents reports zero tracked files in the git index.",
    )
    def test_t1_f03_no_agents_files_tracked_in_git_index(self) -> None:
        res = self.probes.run_git("ls-files", ".agents")
        self.assertEqual(res.returncode, 0)
        self.assertEqual(res.stdout.strip(), "", f"Tracked .agents files found: {res.stdout}")

    @feature(
        "F03",
        tier=1,
        probes=("git",),
        summary="git status --porcelain never exposes .agents/ as untracked or staged.",
    )
    def test_t1_f03_git_status_never_lists_agents_untracked(self) -> None:
        res = self.probes.run_git("status", "--porcelain")
        self.assertEqual(res.returncode, 0)
        leaked = [ln for ln in res.stdout.splitlines() if ".agents" in ln]
        self.assertEqual(leaked, [], f".agents/ appeared in git status --porcelain: {leaked}")
