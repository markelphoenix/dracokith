"""Session-cached real probe execution harness (zero synthetic fallbacks)."""

from __future__ import annotations

import atexit
import hashlib
import json
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
import xml.etree.ElementTree as ET
from dataclasses import dataclass
from typing import Any, Mapping, Sequence

sys.dont_write_bytecode = True

DEFAULT_GODOT_BIN = "/home/antigravity/.local/bin/godot4"
REPO_ROOT = pathlib.Path(__file__).resolve().parents[2]
CORE_PROBE_SOURCE = pathlib.Path(__file__).resolve().parent / "probes" / "core_probe" / "Program.cs"


@dataclass(frozen=True)
class CommandResult:
    key: str
    cmd: tuple[str, ...]
    returncode: int
    stdout: str
    stderr: str
    duration_s: float
    from_cache: bool = False

    @property
    def combined_output(self) -> str:
        return f"{self.stdout}\n{self.stderr}"


@dataclass(frozen=True)
class DotnetTestResult:
    command: CommandResult
    total: int
    passed: int
    failed: int
    skipped: int
    test_names: tuple[str, ...]


@dataclass(frozen=True)
class GodotProbeResult:
    scenario: str
    command: CommandResult
    payload: dict[str, Any] | None
    raw_text: str | None
    output_path: pathlib.Path


@dataclass(frozen=True)
class CoreProbeResult:
    build_command: CommandResult
    run_command: CommandResult
    payload: dict[str, Any]


def _safe_key(raw: str) -> str:
    if re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_-]*", raw) and raw != "empty":
        return raw
    sanitized = re.sub(r"[^A-Za-z0-9_-]+", "_", raw).strip("_") or "empty"
    digest = hashlib.sha256(raw.encode("utf-8")).hexdigest()[:8]
    return f"{sanitized}_{digest}"


class ProbeCache:
    """Lazy, once-per-session cache for real repo reads, git, dotnet, core_probe, and godot4 calls."""

    def __init__(
        self,
        repo_root: pathlib.Path | None = None,
        *,
        cache_dir: pathlib.Path | None = None,
        skip_build: bool = False,
        godot_bin: str | None = None,
        verbose: bool = False,
    ) -> None:
        self.repo_root: pathlib.Path = (repo_root or REPO_ROOT).resolve()
        self.skip_build: bool = bool(skip_build)
        self.verbose: bool = bool(verbose)
        self.godot_bin: str = (
            godot_bin
            or os.environ.get("DRACOKITH_GODOT_BIN")
            or os.environ.get("GODOT4_BIN")
            or DEFAULT_GODOT_BIN
        )

        self._owns_cache_dir: bool = False
        if cache_dir is not None:
            self.cache_dir = pathlib.Path(cache_dir).resolve()
            self.cache_dir.mkdir(parents=True, exist_ok=True)
        else:
            env_cache = os.environ.get("DRACOKITH_E2E_CACHE_DIR")
            if env_cache:
                self.cache_dir = pathlib.Path(env_cache).resolve()
                self.cache_dir.mkdir(parents=True, exist_ok=True)
            else:
                self.cache_dir = pathlib.Path(tempfile.mkdtemp(prefix="dracokith_e2e_")).resolve()
                self._owns_cache_dir = True
                atexit.register(self.cleanup)

        self._text_cache: dict[str, str] = {}
        self._json_cache: dict[str, Any] = {}
        self._project_godot_cache: dict[str, Any] | None = None
        self._cmd_cache: dict[str, CommandResult] = {}
        self._dotnet_test_cache: DotnetTestResult | None = None
        self._core_probe_cache: CoreProbeResult | None = None
        self._godot_probe_cache: dict[str, GodotProbeResult] = {}

    def cleanup(self) -> None:
        if self._owns_cache_dir and self.cache_dir.exists():
            shutil.rmtree(self.cache_dir, ignore_errors=True)

    def _log(self, message: str) -> None:
        if self.verbose:
            sys.stderr.write(f"[e2e-harness] {message}\n")
            sys.stderr.flush()

    def build_isolated_xdg_env(
        self,
        key: str,
        extra_env: Mapping[str, str] | None = None,
    ) -> dict[str, str]:
        """Return process env with isolated XDG_DATA_HOME inside cache_dir while preserving HOME."""
        env = dict(os.environ)
        xdg_dir = self.cache_dir / "xdg" / _safe_key(key)
        xdg_dir.mkdir(parents=True, exist_ok=True)
        env["XDG_DATA_HOME"] = str(xdg_dir)
        env["PYTHONDONTWRITEBYTECODE"] = "1"
        if extra_env:
            env.update(extra_env)
        return env

    def run_cached_command(
        self,
        key: str,
        cmd: Sequence[str],
        *,
        cwd: pathlib.Path | None = None,
        env: Mapping[str, str] | None = None,
        timeout: int = 180,
        persist_disk: bool = True,
    ) -> CommandResult:
        """Execute a real external subprocess once per cache key (memory + optional cache_dir disk)."""
        if key in self._cmd_cache:
            cached = self._cmd_cache[key]
            return CommandResult(
                key=cached.key,
                cmd=cached.cmd,
                returncode=cached.returncode,
                stdout=cached.stdout,
                stderr=cached.stderr,
                duration_s=cached.duration_s,
                from_cache=True,
            )

        disk_path = self.cache_dir / "cmd_cache" / f"{_safe_key(key)}.json"
        if persist_disk and disk_path.is_file():
            raw = json.loads(disk_path.read_text(encoding="utf-8"))
            loaded = CommandResult(
                key=key,
                cmd=tuple(raw["cmd"]),
                returncode=int(raw["returncode"]),
                stdout=str(raw["stdout"]),
                stderr=str(raw["stderr"]),
                duration_s=float(raw["duration_s"]),
                from_cache=True,
            )
            self._cmd_cache[key] = loaded
            self._log(f"[CACHED] {key} (rc={loaded.returncode}, {loaded.duration_s:.2f}s)")
            return loaded

        run_cwd = str((cwd or self.repo_root).resolve())
        run_env = dict(env) if env is not None else dict(os.environ)
        run_env["PYTHONDONTWRITEBYTECODE"] = "1"

        self._log(f"[LIVE] {key}: {' '.join(cmd)}")
        t0 = time.monotonic()
        proc = subprocess.run(
            list(cmd),
            cwd=run_cwd,
            env=run_env,
            capture_output=True,
            text=True,
            timeout=timeout,
            check=False,
        )
        elapsed = time.monotonic() - t0
        result = CommandResult(
            key=key,
            cmd=tuple(cmd),
            returncode=proc.returncode,
            stdout=proc.stdout,
            stderr=proc.stderr,
            duration_s=elapsed,
            from_cache=False,
        )
        self._cmd_cache[key] = result
        self._log(f"[DONE] {key} (rc={result.returncode}, {elapsed:.2f}s)")

        if persist_disk:
            disk_path.parent.mkdir(parents=True, exist_ok=True)
            disk_path.write_text(
                json.dumps(
                    {
                        "key": result.key,
                        "cmd": list(result.cmd),
                        "returncode": result.returncode,
                        "stdout": result.stdout,
                        "stderr": result.stderr,
                        "duration_s": result.duration_s,
                    },
                    indent=2,
                ),
                encoding="utf-8",
            )
        return result

    # ------------------------------------------------------------------
    # Static Repository Artifact Readers (Docs, JSON, Git, project.godot)
    # ------------------------------------------------------------------

    def read_text(self, rel_path: str) -> str:
        if rel_path not in self._text_cache:
            full_path = self.repo_root / rel_path
            if not full_path.is_file():
                raise AssertionError(f"Required repository file does not exist: {rel_path}")
            self._text_cache[rel_path] = full_path.read_text(encoding="utf-8")
        return self._text_cache[rel_path]

    def read_json(self, rel_path: str) -> Any:
        if rel_path not in self._json_cache:
            text = self.read_text(rel_path)
            self._json_cache[rel_path] = json.loads(text)
        return self._json_cache[rel_path]

    def read_data_table(self, filename: str) -> dict[str, Any]:
        data = self.read_json(f"data/{filename}")
        if not isinstance(data, dict):
            raise AssertionError(f"data/{filename} root must be a JSON object")
        return data

    def parse_project_godot(self) -> dict[str, Any]:
        """Parse godot/project.godot sections and [input] action bindings cleanly."""
        if self._project_godot_cache is not None:
            return self._project_godot_cache

        text = self.read_text("godot/project.godot")
        sections: dict[str, dict[str, str]] = {"": {}}
        input_actions: dict[str, dict[str, Any]] = {}

        current_section = ""
        lines = text.splitlines()
        i = 0
        while i < len(lines):
            raw = lines[i]
            stripped = raw.strip()
            if not stripped or stripped.startswith(";"):
                i += 1
                continue
            if stripped.startswith("[") and stripped.endswith("]"):
                current_section = stripped[1:-1].strip()
                sections.setdefault(current_section, {})
                i += 1
                continue
            if "=" in raw:
                key, val = raw.split("=", 1)
                key = key.strip()
                val_lines = [val]
                # Handle multi-line ConfigFile dictionary values like [input] actions `{ ... }`.
                if val.strip().startswith("{") and not val.strip().endswith("}"):
                    brace_depth = val.count("{") - val.count("}")
                    while brace_depth > 0 and i + 1 < len(lines):
                        i += 1
                        val_lines.append(lines[i])
                        brace_depth += lines[i].count("{") - lines[i].count("}")
                full_val = "\n".join(val_lines).strip()
                sections.setdefault(current_section, {})[key] = full_val
                if current_section == "input":
                    phys = {int(m) for m in re.findall(r'"physical_keycode":\s*(\d+)', full_val) if int(m) > 0}
                    kcodes = {int(m) for m in re.findall(r'(?<!physical_)"keycode":\s*(\d+)', full_val) if int(m) > 0}
                    klabels = {int(m) for m in re.findall(r'"key_label":\s*(\d+)', full_val) if int(m) > 0}
                    joy_btns = {int(m) for m in re.findall(r'"button_index":\s*(\d+)', full_val)}
                    input_actions[key] = {
                        "physical_keycodes": phys,
                        "logical_keycodes": kcodes,
                        "key_labels": klabels,
                        "keycodes": phys | kcodes | klabels,
                        "joy_buttons": joy_btns,
                        "raw": full_val,
                    }
            i += 1

        self._project_godot_cache = {
            "sections": sections,
            "input_actions": input_actions,
            "raw_text": text,
        }
        return self._project_godot_cache

    def run_git(self, *args: str, cached: bool = False) -> CommandResult:
        cmd = ("git", *args)
        if cached:
            return self.run_cached_command(f"git_{'_'.join(args)}", cmd, persist_disk=False)
        t0 = time.monotonic()
        proc = subprocess.run(
            list(cmd),
            cwd=str(self.repo_root),
            capture_output=True,
            text=True,
            timeout=30,
            check=False,
        )
        return CommandResult(
            key=f"git_{'_'.join(args)}",
            cmd=cmd,
            returncode=proc.returncode,
            stdout=proc.stdout,
            stderr=proc.stderr,
            duration_s=time.monotonic() - t0,
            from_cache=False,
        )

    # ------------------------------------------------------------------
    # Real .NET Build, Unit Tests, and Isolated Core API Probe
    # ------------------------------------------------------------------

    def ensure_build(self) -> CommandResult:
        """Build Dracokith.sln with -warnaserror once (or verify prebuilt assemblies if --skip-build)."""
        if self.skip_build:
            core_dll = self.repo_root / "src" / "Dracokith.Core" / "bin" / "Debug" / "net10.0" / "Dracokith.Core.dll"
            tests_dll = (
                self.repo_root / "tests" / "Dracokith.Core.Tests" / "bin" / "Debug" / "net10.0" / "Dracokith.Core.Tests.dll"
            )
            godot_dll = self.repo_root / "godot" / ".godot" / "mono" / "temp" / "bin" / "Debug" / "Dracokith.dll"
            missing = [str(p.relative_to(self.repo_root)) for p in (core_dll, tests_dll, godot_dll) if not p.is_file()]
            if missing:
                return CommandResult(
                    key="dotnet_build_skip_verify",
                    cmd=("verify-prebuilt",),
                    returncode=1,
                    stdout="",
                    stderr=f"--skip-build specified, but prebuilt assembly missing: {missing}",
                    duration_s=0.0,
                    from_cache=True,
                )
            return CommandResult(
                key="dotnet_build_skip_verify",
                cmd=("verify-prebuilt",),
                returncode=0,
                stdout="Prebuilt assemblies verified cleanly.",
                stderr="",
                duration_s=0.0,
                from_cache=True,
            )

        return self.run_cached_command(
            "dotnet_build_sln",
            ("dotnet", "build", "Dracokith.sln", "--no-incremental", "-warnaserror", "--nologo"),
            timeout=240,
        )

    def run_dotnet_test(self) -> DotnetTestResult:
        """Run dotnet test Dracokith.sln --no-build once and parse the TRX report in cache_dir."""
        if self._dotnet_test_cache is not None:
            return self._dotnet_test_cache

        build_res = self.ensure_build()
        if build_res.returncode != 0:
            raise AssertionError(
                f"dotnet build failed (rc={build_res.returncode}):\n{build_res.combined_output}"
            )

        trx_dir = self.cache_dir / "trx"
        trx_dir.mkdir(parents=True, exist_ok=True)
        trx_path = trx_dir / "core_tests.trx"

        cmd_res = self.run_cached_command(
            "dotnet_test_sln",
            (
                "dotnet",
                "test",
                "Dracokith.sln",
                "--no-build",
                "--nologo",
                "--results-directory",
                str(trx_dir),
                "--logger",
                f"trx;LogFileName={trx_path.name}",
            ),
            timeout=180,
        )

        total = passed = failed = skipped = 0
        test_names: list[str] = []

        if trx_path.is_file():
            tree = ET.parse(trx_path)
            root = tree.getroot()
            ns_match = re.match(r"\{([^}]+)\}", root.tag)
            ns = {"t": ns_match.group(1)} if ns_match else {}
            counters = root.find(".//t:Counters", ns) if ns else root.find(".//Counters")
            if counters is not None:
                total = int(counters.attrib.get("total", "0"))
                passed = int(counters.attrib.get("passed", "0"))
                failed = int(counters.attrib.get("failed", "0"))
                skipped = int(counters.attrib.get("notExecuted", "0"))
            results_nodes = root.findall(".//t:UnitTestResult", ns) if ns else root.findall(".//UnitTestResult")
            for node in results_nodes:
                name = node.attrib.get("testName")
                if name:
                    test_names.append(name)
        else:
            # Fallback regex parsing of dotnet test console summary if TRX wasn't emitted.
            m_tot = re.search(r"Total:\s*(\d+)", cmd_res.combined_output)
            m_pass = re.search(r"Passed:\s*(\d+)", cmd_res.combined_output)
            m_fail = re.search(r"Failed:\s*(\d+)", cmd_res.combined_output)
            m_skip = re.search(r"Skipped:\s*(\d+)", cmd_res.combined_output)
            if m_tot:
                total = int(m_tot.group(1))
            if m_pass:
                passed = int(m_pass.group(1))
            if m_fail:
                failed = int(m_fail.group(1))
            if m_skip:
                skipped = int(m_skip.group(1))

        result = DotnetTestResult(
            command=cmd_res,
            total=total,
            passed=passed,
            failed=failed,
            skipped=skipped,
            test_names=tuple(sorted(test_names)),
        )
        self._dotnet_test_cache = result
        return result

    def run_core_probe(self) -> CoreProbeResult:
        """Compile Program.cs inside cache_dir against Dracokith.Core.dll and run once to JSON."""
        if self._core_probe_cache is not None:
            return self._core_probe_cache

        build_sln = self.ensure_build()
        if build_sln.returncode != 0:
            raise AssertionError(
                f"dotnet build Dracokith.sln failed before core_probe (rc={build_sln.returncode}):\n"
                f"{build_sln.combined_output}"
            )

        core_dll = (self.repo_root / "src" / "Dracokith.Core" / "bin" / "Debug" / "net10.0" / "Dracokith.Core.dll").resolve()
        if not core_dll.is_file():
            raise AssertionError(f"Compiled Dracokith.Core.dll not found at {core_dll}")
        if not CORE_PROBE_SOURCE.is_file():
            raise AssertionError(f"Missing core probe source: {CORE_PROBE_SOURCE}")

        probe_dir = self.cache_dir / "core_probe"
        probe_dir.mkdir(parents=True, exist_ok=True)
        out_json = self.cache_dir / "core_probe.json"

        # Copy source-only Program.cs and emit ephemeral CoreProbe.csproj using HintPath Reference (never ProjectReference).
        shutil.copy2(CORE_PROBE_SOURCE, probe_dir / "Program.cs")
        csproj_path = probe_dir / "CoreProbe.csproj"
        csproj_xml = (
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n"
            "  <PropertyGroup>\n"
            "    <OutputType>Exe</OutputType>\n"
            "    <TargetFramework>net10.0</TargetFramework>\n"
            "    <ImplicitUsings>enable</ImplicitUsings>\n"
            "    <Nullable>enable</Nullable>\n"
            "  </PropertyGroup>\n"
            "  <ItemGroup>\n"
            "    <Reference Include=\"Dracokith.Core\">\n"
            f"      <HintPath>{core_dll}</HintPath>\n"
            "    </Reference>\n"
            "  </ItemGroup>\n"
            "</Project>\n"
        )
        csproj_path.write_text(csproj_xml, encoding="utf-8")

        probe_build = self.run_cached_command(
            "core_probe_build",
            ("dotnet", "build", str(csproj_path), "--nologo", "-v", "minimal"),
            cwd=probe_dir,
            timeout=120,
        )
        if probe_build.returncode != 0:
            raise AssertionError(
                f"Ephemeral core_probe compilation failed (rc={probe_build.returncode}):\n"
                f"{probe_build.combined_output}"
            )

        probe_dll = probe_dir / "bin" / "Debug" / "net10.0" / "CoreProbe.dll"
        if not probe_dll.is_file():
            raise AssertionError(f"Compiled CoreProbe.dll not found at {probe_dll}")

        data_dir = (self.repo_root / "data").resolve()
        probe_run = self.run_cached_command(
            "core_probe_run",
            ("dotnet", str(probe_dll), str(data_dir), str(out_json), str(self.cache_dir)),
            cwd=probe_dir,
            timeout=120,
        )
        if probe_run.returncode != 0 or not out_json.is_file():
            raise AssertionError(
                f"core_probe execution failed (rc={probe_run.returncode}, json_exists={out_json.is_file()}):\n"
                f"{probe_run.combined_output}"
            )

        payload = json.loads(out_json.read_text(encoding="utf-8"))
        if not isinstance(payload, dict):
            raise AssertionError(f"core_probe.json root must be object, got {type(payload).__name__}")

        result = CoreProbeResult(build_command=probe_build, run_command=probe_run, payload=payload)
        self._core_probe_cache = result
        return result

    # ------------------------------------------------------------------
    # Real Headless Godot 4.8 Smoke & --e2e-probe Execution
    # ------------------------------------------------------------------

    def run_godot_smoke(self, suite: str = "all", *, timeout: int = 180) -> CommandResult:
        """Run godot4 --headless --path godot -- --smoke-test[=<suite>] once per suite."""
        build_res = self.ensure_build()
        if build_res.returncode != 0:
            raise AssertionError(
                f"dotnet build failed before godot smoke '{suite}' (rc={build_res.returncode}):\n"
                f"{build_res.combined_output}"
            )

        flag = "--smoke-test" if suite == "all" else f"--smoke-test={suite}"
        key = f"godot_smoke_{_safe_key(suite)}"
        env = self.build_isolated_xdg_env(key)
        return self.run_cached_command(
            key,
            (self.godot_bin, "--headless", "--path", "godot", "--", flag),
            cwd=self.repo_root,
            env=env,
            timeout=timeout,
        )

    def run_godot_smoke_invalid(self, suite: str, *, timeout: int = 30) -> CommandResult:
        """Run a negative invalid --smoke-test=<suite> probe with a bounded 30s hang-protection timeout."""
        return self.run_godot_smoke(suite, timeout=timeout)

    def run_godot_probe(self, scenario: str, *, timeout: int = 180) -> GodotProbeResult:
        """Run godot4 --headless --path godot -- --e2e-probe=<scenario> --e2e-out=<json> once per scenario."""
        cache_key = f"godot_probe_{_safe_key(scenario)}"
        if cache_key in self._godot_probe_cache:
            return self._godot_probe_cache[cache_key]

        build_res = self.ensure_build()
        if build_res.returncode != 0:
            raise AssertionError(
                f"dotnet build failed before godot probe '{scenario}' (rc={build_res.returncode}):\n"
                f"{build_res.combined_output}"
            )

        probes_dir = self.cache_dir / "probes"
        probes_dir.mkdir(parents=True, exist_ok=True)
        out_path = probes_dir / f"probe_{_safe_key(scenario)}.json"
        env = self.build_isolated_xdg_env(cache_key)

        cmd_res = self.run_cached_command(
            cache_key,
            (
                self.godot_bin,
                "--headless",
                "--path",
                "godot",
                "--",
                f"--e2e-probe={scenario}",
                f"--e2e-out={out_path}",
            ),
            cwd=self.repo_root,
            env=env,
            timeout=timeout,
        )

        raw_text: str | None = None
        payload: dict[str, Any] | None = None
        if out_path.is_file():
            raw_text = out_path.read_text(encoding="utf-8")
            try:
                parsed = json.loads(raw_text)
                if isinstance(parsed, dict):
                    payload = parsed
            except json.JSONDecodeError:
                payload = None

        probe_res = GodotProbeResult(
            scenario=scenario,
            command=cmd_res,
            payload=payload,
            raw_text=raw_text,
            output_path=out_path,
        )
        self._godot_probe_cache[cache_key] = probe_res
        return probe_res

    def run_godot_e2e_probe_invalid(self, scenario: str, *, timeout: int = 30) -> GodotProbeResult:
        """Run a negative invalid --e2e-probe=<scenario> probe with a bounded 30s hang-protection timeout."""
        return self.run_godot_probe(scenario, timeout=timeout)

    def run_godot_cli_raw(
        self,
        key: str,
        user_args: Sequence[str],
        *,
        timeout: int = 30,
    ) -> CommandResult:
        """Run headless godot4 with arbitrary user args after '--' using isolated XDG_DATA_HOME."""
        build_res = self.ensure_build()
        if build_res.returncode != 0:
            raise AssertionError(
                f"dotnet build failed before godot CLI raw '{key}' (rc={build_res.returncode}):\n"
                f"{build_res.combined_output}"
            )

        cache_key = f"godot_cli_raw_{_safe_key(key)}"
        env = self.build_isolated_xdg_env(cache_key)
        return self.run_cached_command(
            cache_key,
            (self.godot_bin, "--headless", "--path", "godot", "--", *user_args),
            cwd=self.repo_root,
            env=env,
            timeout=timeout,
        )


# ---------------------------------------------------------------------------
# Active Session Singleton Hook for unittest.TestCase Compatibility
# ---------------------------------------------------------------------------

_ACTIVE_PROBES: ProbeCache | None = None


def set_active_probes(probes: ProbeCache | None) -> None:
    global _ACTIVE_PROBES
    _ACTIVE_PROBES = probes


def get_active_probes() -> ProbeCache:
    global _ACTIVE_PROBES
    if _ACTIVE_PROBES is None:
        _ACTIVE_PROBES = ProbeCache()
    return _ACTIVE_PROBES


class E2ETestCase(unittest.TestCase):
    """Base unittest.TestCase giving Tier 1-4 tests access to the session-cached ProbeCache."""

    @property
    def probes(self) -> ProbeCache:
        return get_active_probes()

    def require_core_section(self, section_name: str) -> dict[str, Any]:
        """Return a validated core_probe sub-section dict, surfacing C# errors as clean AssertionError."""
        payload = self.probes.run_core_probe().payload
        self.assertNotEqual(
            payload.get("ok"),
            False,
            f"core_probe top-level failure: {payload.get('error', payload)}",
        )
        self.assertIn(section_name, payload, f"core_probe missing required section {section_name!r}")
        sec = payload[section_name]
        self.assertIsInstance(sec, dict, f"core_probe[{section_name!r}] must be dict, got {type(sec).__name__}")
        self.assertTrue(
            sec.get("ok") is True,
            f"core_probe[{section_name!r}] failed ({sec.get('error_type')}): {sec.get('error')}",
        )
        return sec
