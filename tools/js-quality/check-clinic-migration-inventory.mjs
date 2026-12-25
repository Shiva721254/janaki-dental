import { parse } from "acorn";
import { execFileSync } from "node:child_process";
import { existsSync, readFileSync, readdirSync } from "node:fs";
import { isAbsolute, join, relative, resolve, sep } from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const ROOT = fileURLToPath(new URL("../../", import.meta.url));
const PREFIX = "/docker-entrypoint-initdb.d/";
const INIT = "deploy/postgres/init-clinic-db.sql";
const HARNESS = "tests/Janaki.Unit.Tests/E2E/wp08E2eInfra.mjs";
const TARGET_PATTERN = /^\d{2,}-[A-Za-z0-9._-]+\.sql$/;

function moduleScripts(root, name) {
  const directory = join(root, "src", name, "Migrations");
  if (!existsSync(directory)) return [];
  return readdirSync(directory, { withFileTypes: true })
    .filter((entry) => entry.isFile() && entry.name.endsWith(".sql"))
    .map((entry) => `src/${name}/Migrations/${entry.name}`);
}

export function discoverClinicScripts(root) {
  if (!existsSync(join(root, INIT))) throw new Error("Missing clinic initialization script.");
  const modules = readdirSync(join(root, "src"), { withFileTypes: true })
    .filter((entry) => entry.isDirectory() && entry.name.startsWith("Janaki.Modules."));
  const migrations = modules.flatMap((entry) => moduleScripts(root, entry.name));
  if (migrations.length === 0) throw new Error("No clinic module migrations found.");
  return [INIT, ...migrations];
}

function relativeSource(root, absoluteSource) {
  if (typeof absoluteSource !== "string" || !isAbsolute(absoluteSource)) throw new Error("Compose migration source must be absolute.");
  const source = relative(root, absoluteSource).split(sep).join("/");
  if (!source || isAbsolute(source) || source === ".." || source.startsWith("../")) throw new Error("Compose migration source outside repository.");
  return source;
}

function orderedEntry(source, target) {
  if (typeof source !== "string" || !TARGET_PATTERN.test(target)) throw new Error("Invalid migration mount entry.");
  return { source, target };
}

function composeEntry(root, mount) {
  if (mount.type !== "bind" || mount.read_only !== true) throw new Error("Clinic migration mounts must be read-only binds.");
  return orderedEntry(relativeSource(root, mount.source), mount.target.slice(PREFIX.length));
}

export function readComposeEntries(root, config) {
  const mounts = config?.services?.["clinic-db"]?.volumes;
  if (!Array.isArray(mounts)) throw new Error("Missing clinic-db volume configuration.");
  if (mounts.some((mount) => mount.target === PREFIX.slice(0, -1))) throw new Error("Whole initialization directories are not permitted.");
  return mounts.filter((mount) => typeof mount.target === "string" && mount.target.startsWith(PREFIX))
    .map((mount) => composeEntry(root, mount));
}

function findMigrationArray(source) {
  const ast = parse(source, { ecmaVersion: "latest", sourceType: "module" });
  const declarations = ast.body.filter((node) => node.type === "VariableDeclaration")
    .flatMap((node) => node.declarations).filter((node) => node.id?.name === "PG_MIGRATIONS");
  if (declarations.length !== 1 || declarations[0].init?.type !== "ArrayExpression")
    throw new Error("Missing or non-static PG_MIGRATIONS array.");
  return declarations[0].init.elements;
}

function literalEntry(node) {
  if (node?.type !== "ArrayExpression" || node.elements.length !== 2 || !node.elements.every((item) => item?.type === "Literal" && typeof item.value === "string"))
    throw new Error("Harness migrations must be literal source/target pairs.");
  return orderedEntry(node.elements[0].value, node.elements[1].value);
}

export function readHarnessEntries(source) {
  return findMigrationArray(source).map(literalEntry);
}

function assertUnique(values, label) {
  if (new Set(values).size !== values.length) throw new Error(`Duplicate ${label}.`);
}

function assertInventory(expected, entries, label) {
  const sources = entries.map((entry) => entry.source);
  assertUnique(sources, `${label} source`);
  assertUnique(entries.map((entry) => entry.target), `${label} target`);
  const missing = expected.filter((source) => !sources.includes(source));
  const extra = sources.filter((source) => !expected.includes(source));
  if (missing.length || extra.length) throw new Error(`${label} migration inventory mismatch; missing: ${missing.join(", ") || "none"}; extra: ${extra.join(", ") || "none"}`);
}

function orderedSources(entries) {
  return [...entries].sort((a, b) => a.target < b.target ? -1 : a.target > b.target ? 1 : 0).map((entry) => entry.source);
}

export function verifyMigrationParity(expected, compose, harness) {
  assertUnique(expected, "expected migration source");
  assertInventory(expected, compose, "Compose");
  assertInventory(expected, harness, "Live E2E");
  const ordered = orderedSources(compose);
  if (ordered[0] !== INIT) throw new Error("Clinic initialization must execute first.");
  if (JSON.stringify(ordered) !== JSON.stringify(orderedSources(harness))) throw new Error("Live E2E migration execution order differs from Compose.");
  return ordered.length;
}

export function runInventoryGate(root = ROOT) {
  const output = execFileSync("docker", ["compose", "-f", "deploy/docker-compose.yml", "config", "--format", "json"],
    { cwd: root, encoding: "utf8", timeout: 30_000 });
  const compose = readComposeEntries(root, JSON.parse(output));
  const harness = readHarnessEntries(readFileSync(join(root, HARNESS), "utf8"));
  return verifyMigrationParity(discoverClinicScripts(root), compose, harness);
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  try { console.log(`Clinic migration inventory parity passed: ${runInventoryGate()} scripts in matching order.`); }
  catch (error) {
    console.error(`Clinic migration inventory parity failed: ${error.message}`);
    process.exitCode = 1;
  }
}
