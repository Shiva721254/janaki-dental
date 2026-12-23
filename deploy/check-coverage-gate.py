#!/usr/bin/env python3
"""Fail-closed coverage gate for P02 business/application logic (SS-STD-001 v1.0)."""

import glob
import sys
import xml.etree.ElementTree as ET

THRESHOLD = 80.0
TARGET_PACKAGE = "Janaki.Modules.Access"


def normalize_filename(raw: str, package_name: str) -> str:
    norm = raw.replace("\\", "/")
    marker = f"{package_name}/"
    idx = norm.find(marker)
    return norm[idx:] if idx >= 0 else norm


def collect_package_lines(package_name: str) -> dict[tuple[str, str], int]:
    line_hits: dict[tuple[str, str], int] = {}
    for path in glob.glob("TestResults/**/coverage.cobertura.xml", recursive=True):
        root = ET.parse(path).getroot()
        for pkg in root.findall(".//package"):
            if pkg.attrib.get("name") != package_name:
                continue
            for cls in pkg.findall(".//class"):
                fname = normalize_filename(cls.attrib.get("filename", ""), package_name)
                for line in cls.findall(".//line"):
                    key = (fname, line.attrib["number"])
                    hits = int(line.attrib.get("hits", "0"))
                    line_hits[key] = max(line_hits.get(key, 0), hits)
    return line_hits


def main() -> int:
    line_hits = collect_package_lines(TARGET_PACKAGE)
    if not line_hits:
        print(f"ERROR: No Cobertura coverage data found for {TARGET_PACKAGE}.")
        return 1
    total = len(line_hits)
    covered = sum(1 for hits in line_hits.values() if hits > 0)
    pct = (covered / total) * 100.0
    print(f"{TARGET_PACKAGE} line coverage: {pct:.2f}% ({covered}/{total} lines, threshold >= {THRESHOLD:.1f}%)")
    if pct < THRESHOLD:
        print(f"FAIL: {TARGET_PACKAGE} coverage {pct:.2f}% is below required {THRESHOLD:.1f}%.")
        return 1
    print("PASS: Coverage threshold gate satisfied.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
