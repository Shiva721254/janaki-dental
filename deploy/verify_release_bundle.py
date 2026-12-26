"""Offline release evidence validation. This module never downloads or deploys."""
import hashlib
import json
import re
import sys
import zipfile
from pathlib import Path

REPOSITORY = "Shiva721254/janaki-dental"
DESTINATION = "janaki-dev.sannasoft.com"
MEMBERS = {"janaki-public-web.tar.gz", "SHA256SUMS", "provenance.txt"}
MAX_ARCHIVE = 512 * 1024 * 1024
HEX = re.compile(r"[0-9a-f]{64}")
COMMIT = re.compile(r"[0-9a-f]{40}")


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def digest(stream):
    result = hashlib.sha256()
    for chunk in iter(lambda: stream.read(1024 * 1024), b""):
        result.update(chunk)
    return result.hexdigest()


def read_json(path):
    with open(path, encoding="utf-8") as source:
        return json.load(source)


def check_approval(approval):
    require(approval["repository"] == REPOSITORY, "wrong approved repository")
    require(approval["destination"] == DESTINATION, "wrong approved destination")
    require(COMMIT.fullmatch(approval["source_commit"]), "invalid commit")
    for field in ("artifact_digest", "image_id", "previous_image_id"):
        require(approval[field].startswith("sha256:") and
                HEX.fullmatch(approval[field][7:]), "invalid " + field)
    for field in ("run_id", "run_attempt", "artifact_id"):
        require(type(approval[field]) is int and approval[field] > 0, "invalid " + field)


def check_run(approval, run):
    require(run["id"] == approval["run_id"], "wrong run")
    require(run["run_attempt"] == approval["run_attempt"], "wrong attempt")
    require(run["head_sha"] == approval["source_commit"], "wrong run commit")
    require(run["head_repository"]["full_name"] == REPOSITORY, "wrong run repo")
    require(run["event"] == "push" and run["head_branch"] == "develop", "wrong trigger")
    require(run["status"] == "completed" and run["conclusion"] == "success", "CI not green")
    require(run["path"] == ".github/workflows/ci.yml", "wrong workflow")


def check_artifact(approval, artifact):
    require(artifact["id"] == approval["artifact_id"], "wrong artifact")
    require(artifact["expired"] is False, "artifact expired")
    name = f"janaki-public-preview-{approval['source_commit']}-attempt-{approval['run_attempt']}"
    require(artifact["name"] == name, "wrong artifact name")
    require(artifact["digest"] == approval["artifact_digest"], "wrong artifact digest")
    require(artifact["workflow_run"]["id"] == approval["run_id"], "wrong artifact run")
    require(artifact["workflow_run"]["head_sha"] == approval["source_commit"], "wrong artifact commit")


def check_zip(path, approval, artifact):
    size = path.stat().st_size
    require(0 < size <= MAX_ARCHIVE and size == artifact["size_in_bytes"], "wrong archive size")
    with path.open("rb") as source:
        require("sha256:" + digest(source) == approval["artifact_digest"], "archive digest mismatch")


def check_members(archive):
    entries = archive.infolist()
    require(len(entries) == len(MEMBERS) and {e.filename for e in entries} == MEMBERS,
            "unexpected or duplicate archive members")
    for entry in entries:
        limit = MAX_ARCHIVE if entry.filename.endswith(".gz") else 4096
        require(0 < entry.file_size <= limit and not entry.is_dir(), "unexpected member size")


def check_provenance(archive, approval):
    expected = {"source_commit": approval["source_commit"], "image_id": approval["image_id"],
                "workflow_run": str(approval["run_id"]), "workflow_attempt": str(approval["run_attempt"])}
    lines = archive.read("provenance.txt").decode("ascii").splitlines()
    require(len(lines) == len(expected), "unexpected provenance length")
    require(dict(line.split("=", 1) for line in lines) == expected, "provenance mismatch")


def check_image(archive):
    checksum = archive.read("SHA256SUMS").decode("ascii").strip()
    match = re.fullmatch(r"([0-9a-f]{64})  janaki-public-web\.tar\.gz", checksum)
    require(match is not None, "invalid archive checksum manifest")
    with archive.open("janaki-public-web.tar.gz") as source:
        require(digest(source) == match[1], "image archive checksum mismatch")


def verify(path, approval, run, artifact):
    check_approval(approval)
    check_run(approval, run)
    check_artifact(approval, artifact)
    check_zip(path, approval, artifact)
    with zipfile.ZipFile(path) as archive:
        check_members(archive)
        check_provenance(archive, approval)
        check_image(archive)


def main(args):
    require(len(args) == 4, "usage: verify_release_bundle.py ZIP APPROVAL_JSON RUN_JSON ARTIFACT_JSON")
    verify(Path(args[0]), *(read_json(path) for path in args[1:]))
    print("Release evidence matches supplied approval record; no deployment authorized or performed.")


if __name__ == "__main__":
    try:
        main(sys.argv[1:])
    except (ValueError, KeyError, TypeError, OSError, zipfile.BadZipFile, RuntimeError) as error:
        print(f"REJECTED: {error}", file=sys.stderr)
        sys.exit(1)
