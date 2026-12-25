"""Fail closed on unreviewed workflow action pins and runtime bypasses."""
import datetime
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
REFERENCE = r"[A-Za-z0-9_.-]+(?:/[A-Za-z0-9_.-]+)+@[0-9a-f]{40}"
USES_KEY = re.compile(r"""(?<![\w-])(?:uses|["']uses["'])\s*:""")
CANONICAL = re.compile(rf"^\s*(?:-\s+)?uses:\s+({REFERENCE})\s*(?:#.*)?$")
BYPASSES = ("ACTIONS_ALLOW_USE_UNSECURE_NODE_VERSION", "FORCE_JAVASCRIPT_ACTIONS_TO_NODE24")
SUPPORTED = {"node24"}


def parse_reference(line):
    if line.lstrip().startswith("#"):
        return None
    if any(flag in line for flag in BYPASSES):
        raise ValueError("Runtime override is forbidden")
    if not USES_KEY.search(line):
        return None
    match = CANONICAL.fullmatch(line)
    if not match:
        raise ValueError("Use a canonical single-line uses: owner/repo@full-sha")
    return match.group(1)


def workflow_references(directory):
    refs = set()
    for path in sorted(directory.glob("**/*")):
        if path.suffix not in {".yml", ".yaml"} or not path.is_file():
            continue
        for line in path.read_text(encoding="utf-8").splitlines():
            ref = parse_reference(line)
            if ref:
                refs.add(ref)
    return refs


def validate_review_window(lock, today):
    reviewed = datetime.date.fromisoformat(lock["reviewed_on"])
    deadline = datetime.date.fromisoformat(lock["review_by"])
    if not reviewed <= today <= deadline or (deadline - reviewed).days > 92:
        raise ValueError("Action runtime review is overdue or review window invalid")


def validate_pin(ref, metadata):
    if not re.fullmatch(REFERENCE, ref):
        raise ValueError(f"Unpinned action: {ref}")
    if metadata["runtime"] not in SUPPORTED:
        raise ValueError(f"Unsupported action runtime: {ref}")
    if not re.fullmatch(r"v\d+\.\d+\.\d+", metadata["version"]):
        raise ValueError(f"Missing reviewed release version: {ref}")


def validate_references(refs, lock, today):
    validate_review_window(lock, today)
    approved = lock["actions"]
    for ref, metadata in approved.items():
        validate_pin(ref, metadata)
    if not refs or refs != set(approved):
        raise ValueError(f"Action lock mismatch: unreviewed={sorted(refs - set(approved))}, "
                         f"unused={sorted(set(approved) - refs)}")


def main():
    directory = ROOT / ".github"
    lock = json.loads((directory / "action-runtime-lock.json").read_text(encoding="utf-8"))
    refs = workflow_references(directory / "workflows")
    today = datetime.datetime.now(datetime.timezone.utc).date()
    validate_references(refs, lock, today)
    print(f"Reviewed action runtime policy passed: {len(refs)} immutable Node.js 24 pins.")


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError, TypeError) as error:
        raise SystemExit(f"Action runtime policy failed: {error}") from error
