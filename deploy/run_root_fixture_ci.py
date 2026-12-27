"""Run four fixed, synthetic kernel fixtures in an already isolated CI container."""
import os
import socket
import unittest
from pathlib import Path

from test_release_handoff_integration import KernelInspectionTests

ROOT_TEST_NAMES = (
    "test_real_root_fixture",
    "test_real_root_pin_mismatch",
    "test_real_root_preflight_match",
    "test_real_root_preflight_approval_mismatch",
)


def require(condition, reason):
    if not condition:
        raise SystemExit(reason)


def _require_capability_boundary():
    rows = Path("/proc/self/status").read_text(encoding="ascii").splitlines()
    fields = dict(line.split(":", 1) for line in rows if ":" in line)
    require(all(int(fields[key].strip(), 16) == 0 for key in ("CapEff", "CapPrm", "CapBnd")),
            "CI container capabilities not dropped")
    require(fields["NoNewPrivs"].strip() == "1", "CI no-new-privileges not set")


def _require_disposable_boundary():
    require(os.name == "posix" and os.geteuid() == os.getegid() == 0, "root fixture identity required")
    _require_capability_boundary()
    require(bool(os.statvfs("/").f_flag & os.ST_RDONLY), "CI root filesystem not read-only")
    require(bool(os.statvfs("/fixtures").f_flag & os.ST_RDONLY), "CI fixture input not read-only")
    require({name for _, name in socket.if_nameindex()} == {"lo"}, "CI fixture network not isolated")


def _require_complete_result(result):
    require(result.wasSuccessful() and not result.skipped and
            result.testsRun == len(ROOT_TEST_NAMES), "root fixture checks failed or skipped")


def main():
    _require_disposable_boundary()
    suite = unittest.TestSuite(KernelInspectionTests(name) for name in ROOT_TEST_NAMES)
    result = unittest.TextTestRunner(verbosity=2).run(suite)
    _require_complete_result(result)
    print("PASS: fixed root-owned disposable fixtures; no deployment performed.")


if __name__ == "__main__":
    main()
