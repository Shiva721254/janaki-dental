import { existsSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { join, resolve } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { assertCompleteTap } from "./check-offline-browser-gate.mjs";

const ROOT = fileURLToPath(new URL("../", import.meta.url));
const DIRECTORY = "tests/Janaki.Unit.Tests/E2E";
const SUITE = join(DIRECTORY, "wp08LiveApplicationE2e.mjs");
const INFRA = join(DIRECTORY, "wp08E2eInfra.mjs");
const TIMEOUT_MS = 15 * 60 * 1000;
const LIVE_TITLE = /^ok \d+ - WP08 Live E2E: [^\r\n]+$/gm;

export function assertLiveFiles(root, exists = existsSync) {
  for (const file of [SUITE, INFRA]) {
    if (!exists(join(root, file))) throw new Error(`Missing required live E2E file: ${file}`);
  }
}

export function verifyLiveResult(result) {
  if (result.error || result.signal || result.status !== 0) throw new Error("Live E2E process did not complete successfully.");
  const output = result.stdout ?? "";
  const count = assertCompleteTap(output, 1);
  const namedPasses = [...output.matchAll(LIVE_TITLE)];
  if (namedPasses.length !== 1) throw new Error("Missing or ambiguous named WP08 live E2E pass.");
  return count;
}

export function runLiveGate(root = ROOT) {
  assertLiveFiles(root);
  const result = spawnSync(process.execPath, ["--test", "--test-reporter=tap", SUITE],
    { cwd: root, encoding: "utf8", timeout: TIMEOUT_MS, maxBuffer: 8 * 1024 * 1024 });
  console.log(result.stdout ?? "");
  if (result.stderr) console.error(result.stderr);
  return verifyLiveResult(result);
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  try { console.log(`WP08 live E2E gate passed: ${runLiveGate()} TAP test(s), none skipped.`); }
  catch (error) {
    console.error(`WP08 live E2E gate failed: ${error.message}`);
    process.exitCode = 1;
  }
}
