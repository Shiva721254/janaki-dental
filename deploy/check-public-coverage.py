#!/usr/bin/env python3
"""P06 meaningful application logic coverage gate; separate from existing Access gate."""
import glob
import xml.etree.ElementTree as ET

hits = {}
for path in glob.glob("TestResults/**/coverage.cobertura.xml", recursive=True):
    root = ET.parse(path).getroot()
    for package in root.findall(".//package"):
        if package.get("name") != "Janaki.Public.Web":
            continue
        for cls in package.findall(".//class"):
            filename = cls.get("filename", "").replace("\\", "/")
            if not (filename.endswith("/Application/PublicRequestService.cs") or
                    filename == "Application/PublicRequestService.cs"):
                continue
            for line in cls.findall(".//line"):
                number = line.get("number")
                hits[number] = max(hits.get(number, 0), int(line.get("hits", "0")))

if not hits:
    raise SystemExit("FAIL: no public application service coverage")
covered = sum(value > 0 for value in hits.values())
percent = 100 * covered / len(hits)
print(f"PublicRequestService: {percent:.2f}% ({covered}/{len(hits)} lines), threshold 80%")
if percent < 80:
    raise SystemExit("FAIL: public application coverage below threshold")
