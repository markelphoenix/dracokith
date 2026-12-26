"""Test metadata decorators, unittest discovery, coverage audit, and AST integrity scanner."""

from __future__ import annotations

import ast
import importlib
import inspect
import pathlib
import sys
import unittest
from dataclasses import dataclass
from typing import Any, Callable, Iterable, Sequence

sys.dont_write_bytecode = True

from tests.e2e.contracts import (
    CANONICAL_FEATURES,
    MIN_GRAND_TOTAL,
    MIN_TIER1_PER_FEATURE,
    MIN_TIER1_TOTAL,
    MIN_TIER2_PER_FEATURE,
    MIN_TIER2_TOTAL,
    MIN_TIER3_TOTAL,
    MIN_TIER4_TOTAL,
)

_CANONICAL_FEATURE_SET = frozenset(CANONICAL_FEATURES)


@dataclass(frozen=True)
class TestMetadata:
    tier: int
    features: tuple[str, ...]
    probes: tuple[str, ...]
    summary: str
    kind: str  # "feature", "combination", "scenario", or "adversarial"


@dataclass(frozen=True)
class DiscoveredTest:
    tier: int
    module_name: str
    class_name: str
    method_name: str
    test_cls: type[unittest.TestCase]
    meta: TestMetadata

    @property
    def full_id(self) -> str:
        return f"{self.module_name}.{self.class_name}.{self.method_name}"


def _validate_features(features: Sequence[str], *, min_count: int, max_count: int | None) -> tuple[str, ...]:
    if not isinstance(features, (tuple, list)) or len(features) < min_count:
        raise ValueError(f"Expected at least {min_count} feature ID(s), got {features!r}")
    if max_count is not None and len(features) > max_count:
        raise ValueError(f"Expected at most {max_count} feature ID(s), got {features!r}")
    seen: list[str] = []
    for fid in features:
        if not isinstance(fid, str) or fid not in _CANONICAL_FEATURE_SET:
            raise ValueError(f"Unknown feature ID {fid!r}; must be in F01..F19")
        if fid in seen:
            raise ValueError(f"Duplicate feature ID {fid!r} in decorator")
        seen.append(fid)
    return tuple(seen)


def _validate_probes_and_summary(probes: Sequence[str], summary: str) -> tuple[tuple[str, ...], str]:
    if not isinstance(probes, (tuple, list)) or not probes:
        raise ValueError(f"probes must be a non-empty tuple/list of probe tags, got {probes!r}")
    cleaned_probes: list[str] = []
    for p in probes:
        if not isinstance(p, str) or not p.strip():
            raise ValueError(f"Invalid probe tag {p!r}")
        cleaned_probes.append(p.strip())
    if not isinstance(summary, str) or not summary.strip():
        raise ValueError("summary must be a non-empty string")
    return tuple(cleaned_probes), summary.strip()


def feature(
    feature_id: str,
    *,
    tier: int,
    probes: Sequence[str],
    summary: str,
) -> Callable[[Callable[..., Any]], Callable[..., Any]]:
    """Mark a Tier 1 or Tier 2 unittest method covering a single canonical feature F01..F19."""
    if tier not in (1, 2):
        raise ValueError(f"@feature requires tier in (1, 2), got {tier!r}")
    fids = _validate_features((feature_id,), min_count=1, max_count=1)
    probe_tuple, clean_summary = _validate_probes_and_summary(probes, summary)
    meta = TestMetadata(
        tier=tier,
        features=fids,
        probes=probe_tuple,
        summary=clean_summary,
        kind="feature",
    )

    def decorator(fn: Callable[..., Any]) -> Callable[..., Any]:
        setattr(fn, "_e2e_meta", meta)
        return fn

    return decorator


def combination(
    feature_ids: Sequence[str],
    *,
    probes: Sequence[str],
    summary: str,
) -> Callable[[Callable[..., Any]], Callable[..., Any]]:
    """Mark a Tier 3 unittest method covering a pairwise cross-feature combination."""
    fids = _validate_features(tuple(feature_ids), min_count=2, max_count=None)
    probe_tuple, clean_summary = _validate_probes_and_summary(probes, summary)
    meta = TestMetadata(
        tier=3,
        features=fids,
        probes=probe_tuple,
        summary=clean_summary,
        kind="combination",
    )

    def decorator(fn: Callable[..., Any]) -> Callable[..., Any]:
        setattr(fn, "_e2e_meta", meta)
        return fn

    return decorator


def scenario(
    feature_ids: Sequence[str],
    *,
    probes: Sequence[str],
    summary: str,
) -> Callable[[Callable[..., Any]], Callable[..., Any]]:
    """Mark a Tier 4 end-to-end real-world scenario unittest method."""
    fids = _validate_features(tuple(feature_ids), min_count=2, max_count=None)
    probe_tuple, clean_summary = _validate_probes_and_summary(probes, summary)
    meta = TestMetadata(
        tier=4,
        features=fids,
        probes=probe_tuple,
        summary=clean_summary,
        kind="scenario",
    )

    def decorator(fn: Callable[..., Any]) -> Callable[..., Any]:
        setattr(fn, "_e2e_meta", meta)
        return fn

    return decorator


def adversarial(
    feature_ids: Sequence[str],
    *,
    probes: Sequence[str],
    summary: str,
) -> Callable[[Callable[..., Any]], Callable[..., Any]]:
    """Mark a Tier 5 white-box adversarial hardening unittest method."""
    fids = _validate_features(tuple(feature_ids), min_count=1, max_count=None)
    probe_tuple, clean_summary = _validate_probes_and_summary(probes, summary)
    meta = TestMetadata(
        tier=5,
        features=fids,
        probes=probe_tuple,
        summary=clean_summary,
        kind="adversarial",
    )

    def decorator(fn: Callable[..., Any]) -> Callable[..., Any]:
        setattr(fn, "_e2e_meta", meta)
        return fn

    return decorator


def discover_tier_tests(
    tiers: Iterable[int] = (1, 2, 3, 4),
    e2e_root: pathlib.Path | None = None,
) -> list[DiscoveredTest]:
    """Discover all Tier 1-5 unittest.TestCase test methods (strictly excluding selftest)."""
    root = e2e_root or pathlib.Path(__file__).resolve().parent
    tier_list = sorted({int(t) for t in tiers})
    for t in tier_list:
        if t not in (1, 2, 3, 4, 5):
            raise ValueError(f"Invalid tier {t!r}; expected 1, 2, 3, 4, or 5")

    discovered: list[DiscoveredTest] = []
    seen_method_names: dict[str, str] = {}

    for tier in tier_list:
        tier_dir = root / f"tier{tier}"
        if not tier_dir.is_dir():
            raise RuntimeError(f"Missing tier directory: {tier_dir}")

        for py_file in sorted(tier_dir.glob("test_*.py")):
            mod_name = f"tests.e2e.tier{tier}.{py_file.stem}"
            mod = importlib.import_module(mod_name)

            classes = [
                obj
                for _, obj in inspect.getmembers(mod, inspect.isclass)
                if issubclass(obj, unittest.TestCase)
                and obj.__module__ == mod_name
            ]
            # Sort classes by source line for deterministic ordering.
            classes.sort(key=lambda c: inspect.getsourcelines(c)[1])

            for cls in classes:
                methods: list[tuple[int, str, Any]] = []
                for name, raw_attr in cls.__dict__.items():
                    if not name.startswith("test_") or not callable(raw_attr):
                        continue
                    line_no = inspect.getsourcelines(raw_attr)[1]
                    methods.append((line_no, name, raw_attr))
                methods.sort(key=lambda item: item[0])

                for _, method_name, fn in methods:
                    meta: TestMetadata | None = getattr(fn, "_e2e_meta", None)
                    if meta is None:
                        raise ValueError(
                            f"Test method {mod_name}.{cls.__name__}.{method_name} is missing "
                            f"@feature/@combination/@scenario/@adversarial decorator"
                        )
                    if meta.tier != tier:
                        raise ValueError(
                            f"Test {method_name} declared tier={meta.tier} but lives in tier{tier}/"
                        )
                    if method_name in seen_method_names:
                        raise ValueError(
                            f"Duplicate test method name {method_name!r} in {mod_name} "
                            f"and {seen_method_names[method_name]}"
                        )
                    seen_method_names[method_name] = mod_name
                    discovered.append(
                        DiscoveredTest(
                            tier=tier,
                            module_name=mod_name,
                            class_name=cls.__name__,
                            method_name=method_name,
                            test_cls=cls,
                            meta=meta,
                        )
                    )

    return discovered


def summarize_coverage(discovered: Sequence[DiscoveredTest]) -> dict[str, Any]:
    """Compute per-tier and per-feature coverage statistics."""
    by_tier: dict[int, list[DiscoveredTest]] = {1: [], 2: [], 3: [], 4: [], 5: []}
    t1_per_feature: dict[str, int] = {f: 0 for f in CANONICAL_FEATURES}
    t2_per_feature: dict[str, int] = {f: 0 for f in CANONICAL_FEATURES}
    t3_per_feature: dict[str, int] = {f: 0 for f in CANONICAL_FEATURES}
    t4_per_feature: dict[str, int] = {f: 0 for f in CANONICAL_FEATURES}
    t5_per_feature: dict[str, int] = {f: 0 for f in CANONICAL_FEATURES}
    t3_pairs: set[tuple[str, ...]] = set()

    for item in discovered:
        by_tier[item.tier].append(item)
        if item.tier == 1:
            for f in item.meta.features:
                t1_per_feature[f] += 1
        elif item.tier == 2:
            for f in item.meta.features:
                t2_per_feature[f] += 1
        elif item.tier == 3:
            t3_pairs.add(tuple(sorted(item.meta.features)))
            for f in item.meta.features:
                t3_per_feature[f] += 1
        elif item.tier == 4:
            for f in item.meta.features:
                t4_per_feature[f] += 1
        elif item.tier == 5:
            for f in item.meta.features:
                t5_per_feature[f] += 1

    return {
        "tier_counts": {t: len(items) for t, items in by_tier.items()},
        "grand_total": len(discovered),
        "t1_per_feature": t1_per_feature,
        "t2_per_feature": t2_per_feature,
        "t3_per_feature": t3_per_feature,
        "t4_per_feature": t4_per_feature,
        "t5_per_feature": t5_per_feature,
        "t3_distinct_pairs": len(t3_pairs),
    }


def audit_coverage(discovered: Sequence[DiscoveredTest]) -> list[str]:
    """Verify all tier & per-feature F01-F19 thresholds; return list of violation messages."""
    violations: list[str] = []
    summary = summarize_coverage(discovered)

    for item in discovered:
        if "selftest" in item.module_name:
            violations.append(f"Selftest module leaked into tier discovery: {item.full_id}")

    t1 = summary["tier_counts"][1]
    t2 = summary["tier_counts"][2]
    t3 = summary["tier_counts"][3]
    t4 = summary["tier_counts"][4]
    total = summary["grand_total"]

    if t1 < MIN_TIER1_TOTAL:
        violations.append(f"Tier 1 count {t1} < required minimum {MIN_TIER1_TOTAL}")
    if t2 < MIN_TIER2_TOTAL:
        violations.append(f"Tier 2 count {t2} < required minimum {MIN_TIER2_TOTAL}")
    if t3 < MIN_TIER3_TOTAL:
        violations.append(f"Tier 3 count {t3} < required minimum {MIN_TIER3_TOTAL}")
    if summary["t3_distinct_pairs"] < MIN_TIER3_TOTAL:
        violations.append(
            f"Tier 3 distinct feature pairs {summary['t3_distinct_pairs']} < required minimum {MIN_TIER3_TOTAL}"
        )
    if t4 < MIN_TIER4_TOTAL:
        violations.append(f"Tier 4 count {t4} < required minimum {MIN_TIER4_TOTAL}")
    if total < MIN_GRAND_TOTAL:
        violations.append(f"Grand total {total} < required minimum {MIN_GRAND_TOTAL}")

    for fid in CANONICAL_FEATURES:
        c1 = summary["t1_per_feature"][fid]
        c2 = summary["t2_per_feature"][fid]
        c3 = summary["t3_per_feature"][fid]
        if c1 < MIN_TIER1_PER_FEATURE:
            violations.append(f"Feature {fid} has {c1} Tier 1 tests (< {MIN_TIER1_PER_FEATURE})")
        if c2 < MIN_TIER2_PER_FEATURE:
            violations.append(f"Feature {fid} has {c2} Tier 2 tests (< {MIN_TIER2_PER_FEATURE})")
        if c3 < 1:
            violations.append(f"Feature {fid} is uncovered in Tier 3 pairwise combinations")

    return violations


# ---------------------------------------------------------------------------
# AST Integrity Scanner (Anti-Tautology, Anti-Empty, Anti-Mock, Anti-Duplicate)
# ---------------------------------------------------------------------------

_FORBIDDEN_IMPORTS = frozenset({"unittest.mock", "mock"})
_FORBIDDEN_NAMES = frozenset({"MagicMock", "AsyncMock", "Mock", "patch", "skipTest"})
_SKIP_DECORATOR_NAMES = frozenset({"skip", "skipIf", "skipUnless", "expectedFailure"})
_HARNESS_FORBIDDEN_TOKENS = ("mock", "fake", "stub", "dry_run", "synthetic_fallback")


def _is_constant_expr(node: ast.AST) -> bool:
    if isinstance(node, ast.Constant):
        return True
    if isinstance(node, ast.UnaryOp) and isinstance(node.op, (ast.Not, ast.UAdd, ast.USub)):
        return _is_constant_expr(node.operand)
    if isinstance(node, ast.Compare):
        return _is_constant_expr(node.left) and all(_is_constant_expr(c) for c in node.comparators)
    if isinstance(node, ast.BoolOp):
        return all(_is_constant_expr(v) for v in node.values)
    if isinstance(node, (ast.List, ast.Tuple, ast.Set)):
        return all(_is_constant_expr(e) for e in node.elts)
    return False


def _is_assertion_call(call: ast.Call) -> tuple[bool, bool]:
    """Return (is_assertion, is_tautological) for a Call AST node."""
    func = call.func
    name: str | None = None
    if isinstance(func, ast.Attribute) and isinstance(func.value, ast.Name) and func.value.id == "self":
        if func.attr.startswith("assert") or func.attr == "fail":
            name = func.attr
    elif isinstance(func, ast.Name) and func.id.startswith("assert_"):
        name = func.id
    elif isinstance(func, ast.Attribute) and func.attr.startswith("assert_"):
        name = func.attr

    if name is None:
        return False, False

    # Check for tautological constant arguments on standard unittest assertions.
    if name in ("assertTrue", "assertFalse") and call.args:
        if _is_constant_expr(call.args[0]):
            return True, True
    if (
        name
        in (
            "assertEqual",
            "assertNotEqual",
            "assertIs",
            "assertIsNot",
            "assertIn",
            "assertNotIn",
            "assertGreater",
            "assertGreaterEqual",
            "assertLess",
            "assertLessEqual",
        )
        and len(call.args) >= 2
    ):
        if _is_constant_expr(call.args[0]) and _is_constant_expr(call.args[1]):
            return True, True
        if ast.dump(call.args[0]) == ast.dump(call.args[1]):
            return True, True
    return True, False


def _strip_docstring_stmts(body: list[ast.stmt]) -> list[ast.stmt]:
    if (
        body
        and isinstance(body[0], ast.Expr)
        and isinstance(body[0].value, ast.Constant)
        and isinstance(body[0].value.value, str)
    ):
        return body[1:]
    return body


def audit_ast_integrity(e2e_root: pathlib.Path | None = None) -> list[str]:
    """Audit all tier1..tier5 test modules and harness.py via AST for integrity violations."""
    root = e2e_root or pathlib.Path(__file__).resolve().parent
    violations: list[str] = []
    normalized_bodies: dict[str, str] = {}

    tier_files: list[pathlib.Path] = []
    for t in (1, 2, 3, 4, 5):
        tier_dir = root / f"tier{t}"
        if tier_dir.is_dir():
            tier_files.extend(sorted(tier_dir.glob("*.py")))

    for py_file in tier_files:
        src = py_file.read_text(encoding="utf-8")
        tree = ast.parse(src, filename=str(py_file))
        rel = py_file.relative_to(root).as_posix()

        # Check imports for forbidden mock/selftest modules.
        for node in ast.walk(tree):
            if isinstance(node, ast.Import):
                for alias in node.names:
                    if alias.name in _FORBIDDEN_IMPORTS or "selftest" in alias.name or ".mock" in alias.name:
                        violations.append(f"{rel}:{node.lineno}: Forbidden import {alias.name!r}")
            elif isinstance(node, ast.ImportFrom):
                mod = node.module or ""
                if mod in _FORBIDDEN_IMPORTS or "selftest" in mod or "mock" in mod.split("."):
                    violations.append(f"{rel}:{node.lineno}: Forbidden import from {mod!r}")
                for alias in node.names:
                    if alias.name in _FORBIDDEN_NAMES:
                        violations.append(f"{rel}:{node.lineno}: Forbidden imported symbol {alias.name!r}")

        # Inspect every test_* method inside classes (and top-level functions).
        for node in ast.walk(tree):
            if not isinstance(node, ast.FunctionDef) or not node.name.startswith("test_"):
                continue

            # Check skip decorators.
            for dec in node.decorator_list:
                dec_name = ""
                if isinstance(dec, ast.Name):
                    dec_name = dec.id
                elif isinstance(dec, ast.Attribute):
                    dec_name = dec.attr
                elif isinstance(dec, ast.Call):
                    if isinstance(dec.func, ast.Name):
                        dec_name = dec.func.id
                    elif isinstance(dec.func, ast.Attribute):
                        dec_name = dec.func.attr
                if dec_name in _SKIP_DECORATOR_NAMES:
                    violations.append(f"{rel}:{node.lineno} ({node.name}): Forbidden skip decorator @{dec_name}")

            effective_body = _strip_docstring_stmts(node.body)
            if not effective_body or all(isinstance(s, (ast.Pass, ast.Return)) for s in effective_body):
                violations.append(f"{rel}:{node.lineno} ({node.name}): Empty/pass/return-only test body")
                continue

            assertion_count = 0
            for sub in ast.walk(node):
                if isinstance(sub, ast.Assert):
                    assertion_count += 1
                    if _is_constant_expr(sub.test):
                        violations.append(
                            f"{rel}:{sub.lineno} ({node.name}): Constant/tautological assert statement"
                        )
                elif isinstance(sub, ast.Call):
                    if isinstance(sub.func, ast.Attribute) and sub.func.attr == "skipTest":
                        violations.append(f"{rel}:{sub.lineno} ({node.name}): Forbidden skipTest() call")
                    if isinstance(sub.func, ast.Name) and sub.func.id in _FORBIDDEN_NAMES:
                        violations.append(f"{rel}:{sub.lineno} ({node.name}): Forbidden symbol call {sub.func.id}")
                    is_assert, is_taut = _is_assertion_call(sub)
                    if is_assert:
                        assertion_count += 1
                    if is_taut:
                        violations.append(
                            f"{rel}:{sub.lineno} ({node.name}): Tautological assertion call"
                        )
                elif isinstance(sub, ast.ExceptHandler):
                    # Flag bare except: pass or catching AssertionError to swallow failures.
                    catches_assert = (
                        sub.type is None
                        or (isinstance(sub.type, ast.Name) and sub.type.id in ("AssertionError", "BaseException", "Exception"))
                    )
                    if catches_assert and all(isinstance(s, (ast.Pass, ast.Return)) for s in sub.body):
                        violations.append(
                            f"{rel}:{sub.lineno} ({node.name}): Swallowed exception in except handler"
                        )

            if assertion_count == 0:
                violations.append(f"{rel}:{node.lineno} ({node.name}): Zero assertions in test body")

            # Duplicate normalized AST body check across ALL Tier 1-4 tests.
            body_dump = ast.dump(ast.Module(body=effective_body, type_ignores=[]), include_attributes=False)
            if body_dump in normalized_bodies:
                violations.append(
                    f"{rel}:{node.lineno} ({node.name}): Duplicate AST body identical to {normalized_bodies[body_dump]}"
                )
            else:
                normalized_bodies[body_dump] = f"{rel}:{node.name}"

    # Audit harness.py for zero mock/fake/stub fallback paths.
    harness_path = root / "harness.py"
    if harness_path.is_file():
        harness_src = harness_path.read_text(encoding="utf-8")
        harness_tree = ast.parse(harness_src, filename=str(harness_path))
        for node in ast.walk(harness_tree):
            if isinstance(node, ast.Import):
                for alias in node.names:
                    if alias.name in _FORBIDDEN_IMPORTS or "selftest" in alias.name:
                        violations.append(f"harness.py:{node.lineno}: Forbidden import {alias.name!r}")
            elif isinstance(node, ast.ImportFrom):
                mod = node.module or ""
                if mod in _FORBIDDEN_IMPORTS or "selftest" in mod or "mock" in mod.split("."):
                    violations.append(f"harness.py:{node.lineno}: Forbidden import from {mod!r}")
            elif isinstance(node, (ast.FunctionDef, ast.AsyncFunctionDef)):
                low = node.name.lower()
                for tok in _HARNESS_FORBIDDEN_TOKENS:
                    if tok in low:
                        violations.append(f"harness.py:{node.lineno}: Forbidden fallback function name {node.name!r}")
                for arg in list(node.args.args) + list(node.args.kwonlyargs):
                    arg_low = arg.arg.lower()
                    for tok in _HARNESS_FORBIDDEN_TOKENS:
                        if tok in arg_low:
                            violations.append(
                                f"harness.py:{node.lineno}: Forbidden fallback parameter {arg.arg!r} in {node.name!r}"
                            )
            elif isinstance(node, ast.Name):
                low = node.id.lower()
                for tok in _HARNESS_FORBIDDEN_TOKENS:
                    if tok in low:
                        violations.append(f"harness.py:{node.lineno}: Forbidden fallback identifier {node.id!r}")

    return violations
