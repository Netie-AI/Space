#!/usr/bin/env python3
"""Fail when lockfile OSV findings include new critical or high advisories.

Reads osv-scanner JSON. If a base report is given, only IDs present in HEAD
and absent from BASE fail. Otherwise every critical/high ID fails.
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

HIGH = {"CRITICAL", "HIGH"}


def _load(path: str) -> dict:
    text = Path(path).read_text(encoding="utf-8")
    data = json.loads(text)
    if not isinstance(data, dict):
        raise SystemExit(f"osv json is not an object: {path}")
    return data


def high_ids(data: dict) -> set[str]:
    found: set[str] = set()
    for result in data.get("results") or []:
        for pkg in result.get("packages") or []:
            groups = pkg.get("groups") or []
            vulns = pkg.get("vulnerabilities") or []
            for vuln in vulns:
                vid = vuln.get("id")
                if not vid:
                    continue
                sev = str((vuln.get("database_specific") or {}).get("severity") or "").upper()
                if sev in HIGH:
                    found.add(vid)
                    continue
                for group in groups:
                    ids = set(group.get("ids") or [])
                    if vid not in ids:
                        continue
                    raw = group.get("max_severity") or ""
                    try:
                        if float(raw) >= 7.0:
                            found.add(vid)
                    except (TypeError, ValueError):
                        pass
    return found


def main(argv: list[str]) -> int:
    if len(argv) not in (2, 3):
        print("usage: osv-fail-high.py HEAD.json [BASE.json]", file=sys.stderr)
        return 2
    head = high_ids(_load(argv[1]))
    if len(argv) == 3:
        base = high_ids(_load(argv[2]))
        new = sorted(head - base)
        if new:
            print("new critical/high advisories:")
            for vid in new:
                print(vid)
            return 1
        print("no new critical/high advisories")
        return 0
    if head:
        print("critical/high advisories:")
        for vid in sorted(head):
            print(vid)
        return 1
    print("no critical/high advisories")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))
