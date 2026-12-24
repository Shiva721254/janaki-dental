import test from "node:test";
import assert from "node:assert/strict";
import { assertCompleteTap, readTapCount, discoverTests } from "./check-offline-browser-gate.mjs";

const PASS = "# tests 3\n# pass 3\n# fail 0\n# cancelled 0\n# skipped 0\n# todo 0\n";

test("accepts complete TAP success with the required minimum", () => {
  assert.equal(assertCompleteTap(PASS, 3), 3);
});

test("rejects missing and ambiguous TAP summaries", () => {
  assert.throws(() => readTapCount("", "tests"));
  assert.throws(() => readTapCount(PASS + "# tests 3\n", "tests"));
});

test("rejects zero or fewer passing tests than required", () => {
  assert.throws(() => assertCompleteTap(PASS, 4));
  assert.throws(() => assertCompleteTap(PASS.replaceAll(" 3\n", " 0\n"), 1));
});

for (const field of ["fail", "cancelled", "skipped", "todo"]) {
  test(`rejects ${field} despite a successful process exit`, () => {
    assert.throws(() => assertCompleteTap(PASS.replace(`# ${field} 0`, `# ${field} 1`), 3));
  });
}

test("rejects a missing required test directory", () => {
  assert.throws(() => discoverTests(new URL("./nonexistent-gate-fixture/", import.meta.url).pathname), /Missing required directory/);
});

