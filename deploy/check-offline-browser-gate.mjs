import { existsSync, readdirSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { join } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const ROOT = fileURLToPath(new URL("../", import.meta.url));
const TEST_DIR = "tests/Janaki.Unit.Tests/Offline";
const REQUIRED = new Map([
  ["offlineLockCoordinator.test.mjs", 7],
  ["offlineCryptoAndStore.test.mjs", 3],
  ["offlineReceiptVerifier.test.mjs", 8],
  ["browserSecurityTests.mjs", 10],
  ["receiptWireInterop.test.mjs", 7],
  ["wp07ResponsiveA11yTest.mjs", 1],
  ["offlineRecoveryCrypto.test.mjs", 1]
]);
const TIMEOUT_MS = 120_000;

export function readTapCount(output, name) {
  const matches = [...output.matchAll(new RegExp(`^# ${name} ([0-9]+)\\r?$`, "gm"))];
  if (matches.length !== 1) throw new Error(`Missing or ambiguous TAP summary: ${name}`);
  const count = Number(matches[0][1]);
  if (!Number.isSafeInteger(count)) throw new Error(`Invalid TAP count: ${name}`);
  return count;
}

export function assertCompleteTap(output, minimum) {
  const count = readTapCount(output, "tests");
  if (count < minimum || readTapCount(output, "pass") !== count) throw new Error("Required tests did not all pass.");
  for (const field of ["fail", "cancelled", "skipped", "todo"]) {
    if (readTapCount(output, field) !== 0) throw new Error(`Forbidden TAP result: ${field}`);
  }
  return count;
}

export function discoverTests(root) {
  const directory = join(root, TEST_DIR);
  if (!existsSync(directory)) throw new Error(`Missing required directory: ${TEST_DIR}`);
  const files = readdirSync(directory);
  for (const name of REQUIRED.keys()) {
    if (!files.includes(name)) throw new Error(`Missing required offline test: ${name}`);
  }
  return files.filter((name) => REQUIRED.has(name) || name.endsWith(".test.mjs") || name.endsWith("Test.mjs") || name.endsWith("Test.mjs")).sort();
}

function runFile(root, name) {
  const result = spawnSync(process.execPath, ["--test", "--test-reporter=tap", join(TEST_DIR, name)],
    { cwd: root, encoding: "utf8", timeout: TIMEOUT_MS, maxBuffer: 8 * 1024 * 1024 });
  console.log(result.stdout ?? "");
  if (result.stderr) console.error(result.stderr);
  if (result.error || result.status !== 0) throw new Error(`Offline test process failed: ${name}`);
  return assertCompleteTap(result.stdout, REQUIRED.get(name) ?? 1);
}

export function runGate(root = ROOT) {
  const files = discoverTests(root);
  let count = 0;
  const failures = [];
  for (const name of files) {
    try {
      count += runFile(root, name);
    } catch (error) {
      failures.push(`${name}: ${error.message}`);
    }
  }
  if (failures.length) throw new Error(failures.join("\n"));
  return count;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  try { console.log(`Offline browser gate passed: ${runGate()} tests, none skipped.`); }
  catch (error) {
    console.error(`Offline browser gate failed: ${error.message}`);
    process.exitCode = 1;
  }
}

