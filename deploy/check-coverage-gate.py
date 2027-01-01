#!/usr/bin/env python3
"""Fail-closed coverage gate for enabled business/application modules (SS-STD-001 v1.0)."""

import glob
import sys
import xml.etree.ElementTree as ET

THRESHOLD = 80.0
TARGET_PACKAGES = ("Janaki.Modules.Access", "Janaki.Modules.Patients", "Janaki.Modules.Catalogue", "Janaki.Modules.Appointments", "Janaki.Modules.Clinical", "Janaki.Modules.Billing")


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


def report_coverage(package_name: str, line_hits: dict[tuple[str, str], int]) -> bool:
    total = len(line_hits)
    covered = sum(1 for hits in line_hits.values() if hits > 0)
    pct = covered / total * 100.0
    print(f"{package_name} line coverage: {pct:.2f}% ({covered}/{total} lines, threshold >= {THRESHOLD:.1f}%)")
    if pct < THRESHOLD:
        print(f"FAIL: {package_name} coverage {pct:.2f}% is below required {THRESHOLD:.1f}%.")
    return pct >= THRESHOLD


def check_package(package_name: str) -> bool:
    line_hits = collect_package_lines(package_name)
    if not line_hits:
        print(f"ERROR: No Cobertura coverage data found for {package_name}.")
        return False
    return report_coverage(package_name, line_hits)


def main() -> int:
    results = [check_package(package_name) for package_name in TARGET_PACKAGES]
    if not all(results):
        return 1
    print("PASS: Coverage threshold gates satisfied.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
