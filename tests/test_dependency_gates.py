"""Contract: dependency floors, lock-constrained installs, and the Security workflow."""
from __future__ import annotations

import json
import re
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
REQ = ROOT / "requirements.txt"
LOCK = ROOT / "requirements-ship.lock"
SETUP = ROOT / "scripts/setup.ps1"
CI = ROOT / ".github/workflows/ci.yml"
SECURITY = ROOT / ".github/workflows/security.yml"
GITLEAKS = ROOT / ".gitleaks.toml"
OSV = ROOT / "scripts/osv-fail-high.py"
PKG = ROOT / "license-api/package.json"
PKG_LOCK = ROOT / "license-api/package-lock.json"


def _req_floor(name: str) -> str:
    for raw in REQ.read_text(encoding="utf-8").splitlines():
        line = raw.split("#", 1)[0].strip()
        if line.lower().startswith(name.lower()):
            m = re.search(r">=(\S+)", line)
            assert m, raw
            return m.group(1)
    raise AssertionError(f"missing {name} in requirements.txt")


def _lock_pin(name: str) -> str:
    n = re.sub(r"[-_.]+", "-", name).lower()
    pins = {
        re.sub(r"[-_.]+", "-", m.group(1)).lower(): m.group(2)
        for m in re.finditer(r"^([A-Za-z0-9_.-]+)==([^\s\\]+)", LOCK.read_text(encoding="utf-8"), re.M)
    }
    assert n in pins, n
    return pins[n]


def _at_least(floor: str, pin: str) -> bool:
    if floor.isdigit() and pin.isdigit():
        return int(floor) >= int(pin)
    def parts(v: str) -> list[int]:
        return [int(x) for x in re.findall(r"\d+", v)]
    return parts(floor) >= parts(pin)


def test_python_floors_match_the_ship_lock():
    for name in ("Pillow", "pdfminer.six"):
        floor = _req_floor(name)
        pin = _lock_pin(name)
        assert _at_least(floor, pin), f"{name} floor {floor} is below lock {pin}"


def test_dev_installs_use_the_ship_lock():
    setup = SETUP.read_text(encoding="utf-8")
    assert "requirements-ship.lock" in setup
    assert "-c $constraints" in setup
    assert "install -q -r requirements.txt -c $constraints" in setup
    ci = CI.read_text(encoding="utf-8")
    assert "requirements-ship.lock" in ci
    assert "-c /tmp/ship-constraints.txt" in ci
    assert "-r requirements.txt" in ci


def test_license_api_overrides_fixed_versions():
    pkg = json.loads(PKG.read_text(encoding="utf-8"))
    overrides = pkg.get("overrides") or {}
    want = {"sharp": "0.35.6", "zod": "4.6.7", "undici": "7.30.5", "ws": "8.23.4"}
    for name, ver in want.items():
        assert overrides.get(name) == ver, (name, overrides.get(name))
    lock = json.loads(PKG_LOCK.read_text(encoding="utf-8"))
    packages = lock["packages"]
    for name, ver in want.items():
        assert packages[f"node_modules/{name}"]["version"] == ver, name


def test_security_workflow_osv_and_gitleaks():
    yml = SECURITY.read_text(encoding="utf-8")
    assert "osv-scanner scan source" in yml
    assert "--lockfile=" in yml
    assert "requirements.txt:" in yml
    assert "osv-fail-high.py" in yml
    assert "gitleaks detect --redact" in yml
    assert "--config .gitleaks.toml" in yml
    cfg = GITLEAKS.read_text(encoding="utf-8")
    assert "tests/fixtures/" in cfg
    assert "license-api/test/" in cfg
    assert r"docs/PROVIDERS\.env\.example" in cfg
    assert "useDefault = true" in cfg


def _osv_report(ids_sevs: list[tuple[str, str, str]]) -> dict:
    vulns = []
    groups = []
    for vid, sev, maxs in ids_sevs:
        item = {"id": vid, "database_specific": {}}
        if sev:
            item["database_specific"]["severity"] = sev
        vulns.append(item)
        groups.append({"ids": [vid], "max_severity": maxs})
    return {"results": [{"packages": [{"vulnerabilities": vulns, "groups": groups}]}]}


def test_osv_fail_high_only_new_critical_high(tmp_path: Path | None = None):
    tmp = tmp_path or Path(tempfile.mkdtemp(prefix="osv-fail-high-"))
    head = tmp / "osv-head.json"
    base = tmp / "osv-base.json"
    head.write_text(json.dumps(_osv_report([
        ("GHSA-old", "HIGH", "8.0"),
        ("GHSA-med", "MODERATE", "5.7"),
        ("GHSA-new", "HIGH", "7.5"),
    ])), encoding="utf-8")
    base.write_text(json.dumps(_osv_report([
        ("GHSA-old", "HIGH", "8.0"),
        ("GHSA-med", "MODERATE", "5.7"),
    ])), encoding="utf-8")
    py = sys.executable
    r = subprocess.run([py, str(OSV), str(head), str(base)], capture_output=True, text=True)
    assert r.returncode == 1, r.stdout + r.stderr
    assert "GHSA-new" in r.stdout
    assert "GHSA-old" not in r.stdout
    assert "GHSA-med" not in r.stdout
    r = subprocess.run([py, str(OSV), str(base), str(base)], capture_output=True, text=True)
    assert r.returncode == 0, r.stdout + r.stderr
    empty = tmp / "osv-empty.json"
    empty.write_text(json.dumps({"results": []}), encoding="utf-8")
    r = subprocess.run([py, str(OSV), str(empty)], capture_output=True, text=True)
    assert r.returncode == 0, r.stdout + r.stderr


if __name__ == "__main__":
    for name, fn in list(globals().items()):
        if name.startswith("test_") and callable(fn):
            fn()
            print(f"PASS {name}")
    print("PASS test_dependency_gates")
