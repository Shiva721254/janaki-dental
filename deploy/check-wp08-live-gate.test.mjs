import test from "node:test";
import assert from "node:assert/strict";
import { assertLiveFiles, verifyLiveResult } from "./check-wp08-live-gate.mjs";

const PASS = ["TAP version 13", "ok 1 - WP08 Live E2E: synthetic fixture", "# tests 1", "# pass 1",
  "# fail 0", "# cancelled 0", "# skipped 0", "# todo 0", ""].join("\n");

const result = (stdout = PASS, other = {}) => ({ status: 0, stdout, ...other });

test("accepts a complete named live result", () => {
  assert.equal(verifyLiveResult(result()), 1);
});

test("accepts a CRLF TAP transcript", () => {
  assert.equal(verifyLiveResult(result(PASS.replaceAll("\n", "\r\n"))), 1);
});

test("rejects either missing required harness file", () => {
  assert.throws(() => assertLiveFiles("root", (file) => !file.endsWith("wp08LiveApplicationE2e.mjs")), /Missing required live E2E file/);
  assert.throws(() => assertLiveFiles("root", (file) => !file.endsWith("wp08E2eInfra.mjs")), /Missing required live E2E file/);
});

test("accepts both required harness files", () => {
  assert.doesNotThrow(() => assertLiveFiles("root", () => true));
});

test("rejects failed, signalled or errored processes even with successful TAP", () => {
  for (const failure of [{ status: 1 }, { status: null, signal: "SIGTERM" }, { error: new Error("timeout") }]) {
    assert.throws(() => verifyLiveResult(result(PASS, failure)), /process did not complete/);
  }
});

test("rejects failed, skipped, cancelled and todo outcomes", () => {
  for (const field of ["fail", "skipped", "cancelled", "todo"]) {
    assert.throws(() => verifyLiveResult(result(PASS.replace(`# ${field} 0`, `# ${field} 1`))));
  }
});

test("rejects empty or incomplete TAP transcripts", () => {
  assert.throws(() => verifyLiveResult(result("")), /Missing or ambiguous TAP summary/);
  assert.throws(() => verifyLiveResult(result(PASS.replace("# tests 1", "# tests 0"))));
});

test("rejects an unrelated passing test", () => {
  const output = PASS.replace("WP08 Live E2E: synthetic fixture", "unrelated test");
  assert.throws(() => verifyLiveResult(result(output)), /Missing or ambiguous named WP08/);
});

test("rejects an ambiguous duplicate named pass", () => {
  const output = PASS.replace("# tests 1", "ok 2 - WP08 Live E2E: other fixture\n# tests 1");
  assert.throws(() => verifyLiveResult(result(output)), /Missing or ambiguous named WP08/);
});

test("rejects duplicate TAP summaries", () => {
  assert.throws(() => verifyLiveResult(result(`${PASS}# tests 1\n`)), /Missing or ambiguous TAP summary/);
});
