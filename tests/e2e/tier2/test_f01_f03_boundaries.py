"""Tier 2 Boundaries & Corner Cases: F01 Research Docs, F02 Design Specs, F03 Git Hygiene (16 tests)."""

from __future__ import annotations

import re
import sys

sys.dont_write_bytecode = True

from tests.e2e.assertions import (
    assert_markdown_hygiene,
    assert_semantic_patterns,
)
from tests.e2e.contracts import (
    CANONICAL_RECRUIT_ORDER,
    DESIGN_DOCS_M1,
    RESEARCH_DOCS_M1,
)
from tests.e2e.harness import E2ETestCase
from tests.e2e.registry import feature


class Tier2F01ResearchBoundariesTests(E2ETestCase):
    """F01 Boundary & Negative Checks (5 tests)."""

    @feature(
        "F01",
        tier=2,
        probes=("docs",),
        summary="All 4 updated research dossiers contain zero TODO/TBD/FIXME/LOREM IPSUM placeholders.",
    )
    def test_t2_f01_research_docs_contain_no_placeholder_markers(self) -> None:
        for path in RESEARCH_DOCS_M1:
            text = self.probes.read_text(path)
            match = re.search(r"\b(TODO|TBD|FIXME|LOREM\s+IPSUM)\b", text)
            self.assertIsNone(match, f"{path} contains placeholder {match.group(0) if match else ''!r}")

    @feature(
        "F01",
        tier=2,
        probes=("docs",),
        summary="Spiritual successor blueprint preserves 100% original IP identity while analyzing BoF lineage.",
    )
    def test_t2_f01_research_docs_preserve_ip_hygiene_and_original_identity(self) -> None:
        text = self.probes.read_text("docs/research/breath-of-fire/08-spiritual-successor-design-blueprint.md")
        assert_semantic_patterns(
            text,
            [
                ("original IP separation", r"(original|spiritual\s+successor|dracokith|distinct)"),
                ("10 anti-pattern blacklist preserved", r"(\|\s*\*\*10\*\*\s*\||10\s+failure\s+modes|^\s*10\.\s+)"),
            ],
            "08-spiritual-successor-design-blueprint.md",
        )

    @feature(
        "F01",
        tier=2,
        probes=("docs",),
        summary="BoF III (02) and BoF IV (03) dossiers remain distinct with entry-specific UI and onboarding lessons.",
    )
    def test_t2_f01_bof3_and_bof4_dossiers_distinguish_unique_ui_lessons(self) -> None:
        bof3 = self.probes.read_text("docs/research/breath-of-fire/02-bof3-ps1-golden-era.md")
        bof4 = self.probes.read_text("docs/research/breath-of-fire/03-bof4-ps1-pinnacle.md")
        self.assertNotEqual(bof3, bof4)
        self.assertRegex(bof3, re.compile(r"(gene|examine|teepo|rei)", re.IGNORECASE))
        self.assertRegex(bof4, re.compile(r"(3\+3|back[\s-]*row|ershin|combo|rim)", re.IGNORECASE))

    @feature(
        "F01",
        tier=2,
        probes=("docs",),
        summary="All 4 updated research dossiers have valid H1 headings, balanced code fences, and substantial length.",
    )
    def test_t2_f01_research_dossiers_have_valid_markdown_heading_hierarchy(self) -> None:
        for path in RESEARCH_DOCS_M1:
            text = self.probes.read_text(path)
            assert_markdown_hygiene(text, path, min_lines=200)

    @feature(
        "F01",
        tier=2,
        probes=("docs",),
        summary="Research dossiers explicitly diagnose combat button-bloat, sidebar clutter, and all-at-once party dumps.",
    )
    def test_t2_f01_research_covers_anti_clutter_failure_modes(self) -> None:
        combined = "\n".join(
            self.probes.read_text(p)
            for p in (
                "docs/research/breath-of-fire/02-bof3-ps1-golden-era.md",
                "docs/research/breath-of-fire/03-bof4-ps1-pinnacle.md",
                "docs/research/breath-of-fire/08-spiritual-successor-design-blueprint.md",
            )
        )
        assert_semantic_patterns(
            combined,
            [
                (
                    "combat HUD clutter / button bloat diagnosis",
                    r"(\bbutton\s+bloat\b|\bwall\s+of\s+buttons\b|\bbutton\s+clutter\b|\bpermanent\s+sidebar|\bless\s+is\s+more\b)",
                ),
                (
                    "all-at-once / Minute-1 party dump critique",
                    r"(\ball[\s-]*at[\s-]*once\b|\bminute[\s-]*1\b.{0,40}\b(dump|full[\s-]*cast|roster)|\bturn\s+1\b.{0,40}\bdump|\bfront[\s-]*loading\b)",
                ),
            ],
            "research dossiers (02+03+08)",
        )


class Tier2F02DesignSpecBoundariesTests(E2ETestCase):
    """F02 Boundary & Negative Checks (6 tests)."""

    @feature(
        "F02",
        tier=2,
        probes=("docs",),
        summary="Decision Charter 01 retains all 10 numbered Anti-Pattern Guardrails intact and forbids blacklisted mechanics.",
    )
    def test_t2_f02_decision_charter_rejects_all_ten_anti_patterns(self) -> None:
        text = self.probes.read_text("docs/design/01-decision-charter.md")
        for n in range(1, 11):
            self.assertRegex(text, re.compile(rf"^\s*{n}\.\s+", re.MULTILINE), f"Charter missing rule #{n}")
        self.assertRegex(text, re.compile(r"zero\s+consumable\s+skill\s+ink|no\s+spatial\s+grid\s+hazards", re.IGNORECASE))

    @feature(
        "F02",
        tier=2,
        probes=("docs",),
        summary="All 4 design specs (01-04) pass markdown hygiene with zero placeholders and balanced code fences.",
    )
    def test_t2_f02_design_docs_contain_no_placeholder_or_broken_fences(self) -> None:
        for path in DESIGN_DOCS_M1:
            text = self.probes.read_text(path)
            assert_markdown_hygiene(text, path, min_lines=80)

    @feature(
        "F02",
        tier=2,
        probes=("docs",),
        summary="Design Spec 04 explicitly forbids permanent sidebars (0px) and caps buttons/chrome ceilings.",
    )
    def test_t2_f02_design_spec_04_forbids_permanent_sidebars_and_unbounded_buttons(self) -> None:
        text = self.probes.read_text("docs/design/04-combat-ui-and-onboarding-spec.md")
        assert_semantic_patterns(
            text,
            [
                ("zero permanent sidebars", r"(0\s*px|no\s+permanent|zero\s+permanent|remove.*sidebar).*sidebar|sidebar.*(0\s*px|removed|forbidden|eliminated)"),
                ("primary button cap <= 5", r"(<=?\s*5|\u2264\s*5)"),
                ("total control cap <= 10", r"(<=?\s*10|\u2264\s*10)"),
                ("top chrome <= 54px", r"54\s*px"),
                ("bottom chrome <= 160px", r"160\s*px"),
            ],
            "04-combat-ui-and-onboarding-spec.md",
        )

    @feature(
        "F02",
        tier=2,
        probes=("docs",),
        summary="Design Spec 03 explicitly documents edge behaviors at party == 1 (empty front guard) and party == 4 (3+1 Reserve).",
    )
    def test_t2_f02_design_spec_03_handles_edge_party_sizes_1_and_4(self) -> None:
        text = self.probes.read_text("docs/design/03-combat-and-kith-resonance-spec.md")
        assert_semantic_patterns(
            text,
            [
                ("party size 1 / solo edge case", r"(party\s*(size)?\s*(==|=|of)?\s*1|solo|1\s+hero)"),
                ("party size 4 / 3+1 reserve edge case", r"(3\+1|4th\s+hero|party\s*(size)?\s*(==|=|of)?\s*4|fourth\s+hero)"),
                ("0 back reserves defeat rule", r"(0\s+back|zero\s+back|no\s+back[\s-]*row|defeat)"),
            ],
            "03-combat-and-kith-resonance-spec.md",
        )

    @feature(
        "F02",
        tier=2,
        probes=("docs", "json_data"),
        summary="Design Spec 02 matches all 6 canonical hero IDs in data/heroes.json without contradicting locked Charter roles.",
    )
    def test_t2_f02_design_spec_02_does_not_contradict_locked_charter_cast(self) -> None:
        spec02 = self.probes.read_text("docs/design/02-working-cast-and-slice-spec.md")
        heroes = {h["id"] for h in self.probes.read_data_table("heroes.json")["heroes"]}
        self.assertEqual(heroes, set(CANONICAL_RECRUIT_ORDER))
        for hid in CANONICAL_RECRUIT_ORDER:
            self.assertIn(hid, spec02, f"Spec 02 missing canonical hero ID {hid}")
        # Must clearly document StoryCampaign default rather than claiming all 6 start together as sole default.
        self.assertNotIn("All six heroes travel together continuously from Minute 1 of the vertical slice", spec02)

    @feature(
        "F02",
        tier=2,
        probes=("docs",),
        summary="Design Spec 04 explicitly covers Cancel/Esc step-back semantics and Tab/focus hygiene rules.",
    )
    def test_t2_f02_design_spec_04_covers_cancel_and_focus_edge_rules(self) -> None:
        text = self.probes.read_text("docs/design/04-combat-ui-and-onboarding-spec.md")
        assert_semantic_patterns(
            text,
            [
                (
                    "Cancel/Esc step-back",
                    r"(\b(cancel|esc)\b.{0,80}\b(step[\s-]*back|previous|hero\s*n-1|hero\s*1)\b|\b(step[\s-]*back|previous\s+hero)\b.{0,80}\b(cancel|esc)\b)",
                ),
                ("Tab / ui_focus_next hygiene", r"(\btab\b|\bui_focus_next\b|\bfocus\b)"),
            ],
            "04-combat-ui-and-onboarding-spec.md",
        )


class Tier2F03GitHygieneBoundariesTests(E2ETestCase):
    """F03 Boundary & Negative Checks (5 tests)."""

    @feature(
        "F03",
        tier=2,
        probes=("git",),
        summary="git check-ignore blocks deeply nested .agents subpaths.",
    )
    def test_t2_f03_git_ignore_blocks_deeply_nested_agents_subpaths(self) -> None:
        res = self.probes.run_git(
            "check-ignore", "-v", ".agents/teamwork/sub_orch_e2e_track/explorer_1_r1/handoff.md"
        )
        self.assertEqual(res.returncode, 0, res.combined_output)

    @feature(
        "F03",
        tier=2,
        probes=("git",),
        summary=".gitignore does NOT accidentally ignore legitimate repo source, data, doc, or godot files.",
    )
    def test_t2_f03_git_ignore_does_not_block_legitimate_repo_directories(self) -> None:
        protected_files = (
            "src/Dracokith.Core/Dracokith.Core.csproj",
            "data/world_slice.json",
            "docs/design/01-decision-charter.md",
            "godot/project.godot",
        )
        for rel in protected_files:
            res = self.probes.run_git("check-ignore", "-q", rel)
            self.assertEqual(res.returncode, 1, f"Legitimate file {rel!r} is erroneously ignored by git!")

    @feature(
        "F03",
        tier=2,
        probes=("git",),
        summary=".gitignore still ignores .NET bin/, obj/, and godot/.godot/ build artifacts.",
    )
    def test_t2_f03_git_ignore_still_blocks_dotnet_and_godot_build_artifacts(self) -> None:
        for artifact in ("src/Dracokith.Core/bin/Debug/test.dll", "src/Dracokith.Core/obj/test.cache", "godot/.godot/uid_cache.bin"):
            res = self.probes.run_git("check-ignore", "-q", artifact)
            self.assertEqual(res.returncode, 0, f"Build artifact path {artifact!r} is no longer ignored!")

    @feature(
        "F03",
        tier=2,
        probes=("git",),
        summary=".gitignore ignores hidden dotfiles and JSON state files under .agents/.",
    )
    def test_t2_f03_git_ignore_blocks_agents_dotfiles_and_json(self) -> None:
        for target in (".agents/.hidden", ".agents/state.json"):
            res = self.probes.run_git("check-ignore", "-q", target)
            self.assertEqual(res.returncode, 0, f"{target!r} is not ignored by .gitignore")

    @feature(
        "F03",
        tier=2,
        probes=("git",),
        summary="Zero tracked files exist in git index matching .agents/, */bin/*, or */obj/*.",
    )
    def test_t2_f03_no_staged_or_tracked_artifacts_in_agents_or_bin_obj(self) -> None:
        res = self.probes.run_git("ls-files")
        self.assertEqual(res.returncode, 0)
        bad = [
            ln
            for ln in res.stdout.splitlines()
            if ln.startswith(".agents/") or re.search(r"(?:^|/)(?:bin|obj)/", ln)
        ]
        self.assertEqual(bad, [], f"Forbidden tracked artifacts in git index: {bad}")
