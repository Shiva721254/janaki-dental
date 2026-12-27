"""Hosted CI-only disposable container lifecycle rehearsal; never a VPS adapter."""
import os
import re
import subprocess
import time

ID = re.compile(r"[0-9a-f]{64}")
IMAGE_ID = re.compile(r"sha256:[0-9a-f]{64}")


def require(condition, reason):
    if not condition:
        raise RuntimeError(reason)


def docker(*args):
    return subprocess.run(["docker", "--context", "default", *args], check=True,
                          text=True, capture_output=True, timeout=30).stdout.strip()


def ci_suffix():
    require(os.environ.get("GITHUB_ACTIONS") == "true" and
            os.environ.get("RUNNER_ENVIRONMENT") == "github-hosted", "hosted CI only")
    run = os.environ.get("GITHUB_RUN_ID", "")
    attempt = os.environ.get("GITHUB_RUN_ATTEMPT", "")
    require(run.isdecimal() and attempt.isdecimal(), "invalid hosted run identity")
    return f"{run}-{attempt}"


def image_identity(tag):
    value = docker("image", "inspect", "--format", "{{.Id}}", tag)
    require(IMAGE_ID.fullmatch(value), "invalid fixture image id")
    return value


class Rehearsal:
    def __init__(self, suffix):
        self.name = f"janaki-fixture-service-{suffix}"
        self.baseline = image_identity(f"janaki-rollback-fixture-baseline:{suffix}")
        self.candidate = image_identity(f"janaki-rollback-fixture-candidate:{suffix}")
        require(self.baseline != self.candidate, "fixture image identities must differ")
        self.container = None

    def start(self, image, failed=False):
        self.container = docker("create", "--pull", "never", "--name", self.name, "--network", "none", "--user", "65534:65534",
                                "--read-only", "--cap-drop", "ALL", "--security-opt", "no-new-privileges:true",
                                "--memory", "128m", "--pids-limit", "32", "--cpus", "0.5",
                                "--env", f"FIXTURE_FAILURE={'yes' if failed else 'no'}", image)
        require(ID.fullmatch(self.container), "invalid fixture container identity")
        docker("start", self.container)

    def stop(self):
        if self.container is None:
            return
        require(ID.fullmatch(self.container), "invalid fixture container identity")
        docker("rm", "-f", self.container)
        self.container = None

    def verify_identity(self, image):
        value = docker("inspect", "--format", "{{.Image}} {{.State.Running}}", self.container)
        require(value == f"{image} true", "fixture running identity mismatch")

    def probe(self, version, failed=False):
        return subprocess.run(["docker", "--context", "default", "exec", self.container,
                               "python3", "-B", "/fixture/fixture_app.py", "probe", version,
                               "unhealthy" if failed else "healthy"],
                              text=True, capture_output=True, timeout=5).returncode == 0

    def observed(self, image, version, failed=False):
        self.verify_identity(image)
        for _ in range(10):
            if self.probe(version, failed):
                self.verify_identity(image)
                return True
            time.sleep(1)
        return False

    def replace(self, image, failed=False):
        self.stop()
        self.start(image, failed)

    def restore(self):
        self.replace(self.baseline)
        require(self.observed(self.baseline, "baseline"), "fixture restoration unconfirmed")

    def run(self):
        self.start(self.baseline)
        require(self.observed(self.baseline, "baseline"), "fixture baseline unhealthy")
        try:
            self.replace(self.candidate)
            require(self.observed(self.candidate, "candidate"), "fixture candidate unhealthy")
        finally:
            self.restore()
        print("PASS: actual baseline/candidate identity, health, request-disabled marker and restoration.", flush=True)
        self.failure_rehearsal()

    def failure_rehearsal(self):
        try:
            self.replace(self.candidate, failed=True)
            require(self.observed(self.candidate, "candidate", failed=True), "injected 503 not observed")
        finally:
            self.restore()
        print("PASS: actual failed-candidate 503 and verified baseline restoration.", flush=True)


def main():
    drill = Rehearsal(ci_suffix())
    try:
        drill.run()
    finally:
        drill.stop()
    print("PASS: fixture container teardown; no live deployment performed.", flush=True)


if __name__ == "__main__":
    main()
