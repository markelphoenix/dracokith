"""CLI runner for Dracokith 4-tier opaque-box E2E suite & isolated --self-test harness check."""

from __future__ import annotations

import argparse
import json
import pathlib
import sys
import time
import unittest
from typing import Any, Sequence

sys.dont_write_bytecode = True

from tests.e2e.contracts import CANONICAL_FEATURES, FEATURE_TITLES
from tests.e2e.harness import ProbeCache, set_active_probes
from tests.e2e.registry import DiscoveredTest, discover_tier_tests, summarize_coverage


def _parse_tiers(raw: str) -> list[int]:
    cleaned = raw.strip().lower()
    if cleaned == "all":
        return [1, 2, 3, 4]
    parts = [p.strip() for p in cleaned.split(",") if p.strip()]
    if not parts:
        raise ValueError(f"Invalid --tier value: {raw!r}")
    tiers: list[int] = []
    for p in parts:
        if p not in ("1", "2", "3", "4", "5"):
            raise ValueError(f"Invalid tier {p!r}; expected 1, 2, 3, 4, 5, or all")
        t = int(p)
        if t not in tiers:
            tiers.append(t)
    return sorted(tiers)


def _filter_tests(
    discovered: Sequence[DiscoveredTest],
    *,
    feature_filter: str | None,
    substring_filter: str | None,
) -> list[DiscoveredTest]:
    items = list(discovered)
    if feature_filter:
        fid = feature_filter.strip().upper()
        if fid not in CANONICAL_FEATURES:
            raise ValueError(f"Unknown --feature {feature_filter!r}; expected one of F01..F19")
        items = [d for d in items if fid in d.meta.features]
    if substring_filter:
        needle = substring_filter.strip().lower()
        items = [
            d
            for d in items
            if needle in d.method_name.lower()
            or needle in d.meta.summary.lower()
            or any(needle in f.lower() for f in d.meta.features)
        ]
    return items


def _print_inventory(discovered: Sequence[DiscoveredTest]) -> None:
    summary = summarize_coverage(discovered)
    tc = summary["tier_counts"]
    has_t5 = tc[5] > 0
    header_label = (
        "Dracokith E2E Test Inventory (Tiers 1-4 Opaque-Box + Tier 5 Adversarial)"
        if has_t5
        else "Dracokith E2E Test Inventory (Opaque-Box 4-Tier Suite)"
    )
    print(header_label)
    print("=" * 78)
    for tier in (1, 2, 3, 4, 5):
        tier_items = [d for d in discovered if d.tier == tier]
        if not tier_items:
            continue
        print(f"\n[Tier {tier}] ({len(tier_items)} tests)")
        for idx, item in enumerate(tier_items, start=1):
            feats = ",".join(item.meta.features)
            probes = ",".join(item.meta.probes)
            print(f"  {idx:3d}. {item.method_name}  [{feats}]  ({probes})")
            print(f"       {item.meta.summary}")

    print("\n" + "=" * 78)
    print("Per-Feature Coverage Matrix (F01-F19)")
    if has_t5:
        print(f"{'ID':<5} {'T1':>4} {'T2':>4} {'T3':>4} {'T4':>4} {'T5':>4}  Feature")
    else:
        print(f"{'ID':<5} {'T1':>4} {'T2':>4} {'T3':>4} {'T4':>4}  Feature")
    print("-" * 78)
    for fid in CANONICAL_FEATURES:
        c1 = summary["t1_per_feature"][fid]
        c2 = summary["t2_per_feature"][fid]
        c3 = summary["t3_per_feature"][fid]
        c4 = summary["t4_per_feature"][fid]
        if has_t5:
            c5 = summary["t5_per_feature"][fid]
            print(f"{fid:<5} {c1:>4} {c2:>4} {c3:>4} {c4:>4} {c5:>4}  {FEATURE_TITLES[fid]}")
        else:
            print(f"{fid:<5} {c1:>4} {c2:>4} {c3:>4} {c4:>4}  {FEATURE_TITLES[fid]}")
    print("-" * 78)
    if has_t5:
        print(
            f"Totals: Tier 1={tc[1]}, Tier 2={tc[2]}, Tier 3={tc[3]} "
            f"({summary['t3_distinct_pairs']} distinct pairs), Tier 4={tc[4]}, "
            f"Tier 5={tc[5]} | Grand Total={summary['grand_total']}"
        )
    else:
        print(
            f"Totals: Tier 1={tc[1]}, Tier 2={tc[2]}, Tier 3={tc[3]} "
            f"({summary['t3_distinct_pairs']} distinct pairs), Tier 4={tc[4]} | Grand Total={summary['grand_total']}"
        )


def _write_json_report(
    report_path_raw: str,
    *,
    mode: str,
    tiers: Sequence[int],
    result: unittest.TestResult,
    duration_s: float,
) -> None:
    report_path = pathlib.Path(report_path_raw)
    report_path.parent.mkdir(parents=True, exist_ok=True)
    payload = {
        "mode": mode,
        "tiers": list(tiers),
        "total": result.testsRun,
        "passed": result.testsRun - len(result.failures) - len(result.errors) - len(result.skipped),
        "failures": len(result.failures),
        "errors": len(result.errors),
        "skipped": len(result.skipped),
        "duration_s": round(duration_s, 4),
        "was_successful": result.wasSuccessful(),
        "tests": getattr(result, "records", []),
    }
    report_path.write_text(json.dumps(payload, indent=2), encoding="utf-8")


def _run_selftest(
    *,
    verbose: bool,
    json_report: str | None = None,
    start_dir: pathlib.Path | None = None,
) -> int:
    loader = unittest.TestLoader()
    if start_dir is None:
        selftest_dir = pathlib.Path(__file__).resolve().parent / "selftest"
        top_dir = pathlib.Path(__file__).resolve().parents[2]
    else:
        selftest_dir = pathlib.Path(start_dir).resolve()
        top_dir = selftest_dir

    suite = loader.discover(
        start_dir=str(selftest_dir),
        pattern="test_*.py",
        top_level_dir=str(top_dir),
    )
    t0 = time.monotonic()
    runner = unittest.TextTestRunner(
        verbosity=2 if verbose else 1,
        stream=sys.stdout,
        resultclass=_RecordingTestResult,
    )
    result = runner.run(suite)
    elapsed = time.monotonic() - t0
    if json_report:
        _write_json_report(
            json_report,
            mode="self-test",
            tiers=[],
            result=result,
            duration_s=elapsed,
        )
    return 0 if result.wasSuccessful() else 1


class _RecordingTestResult(unittest.TextTestResult):
    def __init__(self, stream: Any, descriptions: bool, verbosity: int) -> None:
        super().__init__(stream, descriptions, verbosity)
        self.records: list[dict[str, Any]] = []
        self._start_times: dict[str, float] = {}

    def startTest(self, test: unittest.TestCase) -> None:
        self._start_times[test.id()] = time.monotonic()
        super().startTest(test)

    def _finish_record(self, test: unittest.TestCase, status: str, detail: str | None = None) -> None:
        dur = time.monotonic() - self._start_times.get(test.id(), time.monotonic())
        self.records.append(
            {
                "id": test.id(),
                "status": status,
                "duration_s": round(dur, 4),
                "detail": detail,
            }
        )

    def addSuccess(self, test: unittest.TestCase) -> None:
        self._finish_record(test, "passed")
        super().addSuccess(test)

    def addFailure(self, test: unittest.TestCase, err: Any) -> None:
        self._finish_record(test, "failed", self._exc_info_to_string(err, test))
        super().addFailure(test, err)

    def addError(self, test: unittest.TestCase, err: Any) -> None:
        self._finish_record(test, "error", self._exc_info_to_string(err, test))
        super().addError(test, err)

    def addSkip(self, test: unittest.TestCase, reason: str) -> None:
        self._finish_record(test, "skipped", reason)
        super().addSkip(test, reason)


def build_arg_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="run_e2e.sh",
        description="Dracokith independent opaque-box 4-tier E2E test suite.",
    )
    parser.add_argument(
        "--tier",
        default="all",
        help="Tier(s) to run/list: 1, 2, 3, 4, 5, comma-separated (e.g. 1,2,3,4,5), or all (Tiers 1-4; default: all).",
    )
    parser.add_argument(
        "--self-test",
        action="store_true",
        help="Run strictly isolated harness self-validation (never executes dotnet or godot4).",
    )
    parser.add_argument(
        "--list",
        action="store_true",
        help="List discovered tests and per-feature coverage matrix without running builds/probes.",
    )
    parser.add_argument(
        "--skip-build",
        action="store_true",
        help="Skip dotnet build Dracokith.sln (verifies prebuilt assemblies exist, still runs all live probes).",
    )
    parser.add_argument(
        "--cache-dir",
        default=None,
        help="Persist cached build/probe outputs in this directory (default: auto-cleaned mktemp dir).",
    )
    parser.add_argument(
        "--feature",
        default=None,
        help="Filter tests covering a specific canonical feature ID (F01..F19).",
    )
    parser.add_argument(
        "-k",
        dest="substring",
        default=None,
        help="Filter tests matching substring in method name, feature ID, or summary.",
    )
    parser.add_argument(
        "-v",
        "--verbose",
        action="store_true",
        help="Enable verbose per-test output and [LIVE]/[CACHED] probe execution logs.",
    )
    parser.add_argument(
        "--godot-bin",
        default=None,
        help="Override Godot 4.8 binary path (default: $DRACOKITH_GODOT_BIN or /home/antigravity/.local/bin/godot4).",
    )
    parser.add_argument(
        "--json-report",
        default=None,
        help="Write structured JSON execution report to the specified file path.",
    )
    return parser


def main(argv: Sequence[str] | None = None) -> int:
    parser = build_arg_parser()
    try:
        args = parser.parse_args(argv)
    except SystemExit as exc:
        return int(exc.code) if isinstance(exc.code, int) else 2

    try:
        tiers = _parse_tiers(args.tier)
        if args.feature is not None:
            fid = args.feature.strip().upper()
            if fid not in CANONICAL_FEATURES:
                raise ValueError(f"Unknown --feature {args.feature!r}; expected one of F01..F19")
    except ValueError as exc:
        sys.stderr.write(f"ERROR: {exc}\n")
        return 2

    if args.self_test:
        return _run_selftest(verbose=args.verbose, json_report=args.json_report)

    try:
        discovered = discover_tier_tests(tiers=tiers)
        selected = _filter_tests(
            discovered,
            feature_filter=args.feature,
            substring_filter=args.substring,
        )
    except ValueError as exc:
        sys.stderr.write(f"ERROR: {exc}\n")
        return 2

    if args.list:
        _print_inventory(selected)
        return 0

    if not selected:
        sys.stderr.write("ERROR: Zero tests matched the requested filters.\n")
        return 2

    cache_path = pathlib.Path(args.cache_dir) if args.cache_dir else None
    probes = ProbeCache(
        cache_dir=cache_path,
        skip_build=args.skip_build,
        godot_bin=args.godot_bin,
        verbose=args.verbose,
    )
    set_active_probes(probes)

    suite = unittest.TestSuite()
    for item in selected:
        suite.addTest(item.test_cls(item.method_name))

    t0 = time.monotonic()
    runner = unittest.TextTestRunner(
        stream=sys.stdout,
        verbosity=2 if args.verbose else 1,
        resultclass=_RecordingTestResult,
    )
    try:
        result = runner.run(suite)
    finally:
        set_active_probes(None)
        if cache_path is None:
            probes.cleanup()

    elapsed = time.monotonic() - t0
    if args.json_report:
        _write_json_report(
            args.json_report,
            mode="e2e",
            tiers=tiers,
            result=result,
            duration_s=elapsed,
        )

    return 0 if result.wasSuccessful() else 1


if __name__ == "__main__":
    raise SystemExit(main())
