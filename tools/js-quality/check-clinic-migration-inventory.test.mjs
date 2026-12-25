import test from "node:test";
import assert from "node:assert/strict";
import { resolve } from "node:path";
import { readComposeEntries, readHarnessEntries, verifyMigrationParity } from "./check-clinic-migration-inventory.mjs";

const INIT = "deploy/postgres/init-clinic-db.sql";
const A = "src/Janaki.Modules.Access/Migrations/0006_offline_recovery_step_up.sql";
const B = "src/Janaki.Modules.Access/Migrations/0007_offline_recovery_candidate_reservation.sql";
const EXPECTED = [INIT, A, B];
const ROOT = resolve("synthetic-fixture");
const PREFIX = "/docker-entrypoint-initdb.d/";
const entries = (sources = EXPECTED) => sources.map((source, i) => ({ source, target: `0${i + 1}-migration.sql` }));
const config = (mounts) => ({ services: { "clinic-db": { volumes: mounts } } });
const mounts = () => entries().map(({ source, target }) => ({ type: "bind", source: resolve(ROOT, source), target: PREFIX + target, read_only: true }));
const harness = (sources = EXPECTED) => `const PG_MIGRATIONS = ${JSON.stringify(entries(sources).map(({ source, target }) => [source, target]))};`;

test("accepts equivalent complete ordered inventories", () => {
  assert.equal(verifyMigrationParity(EXPECTED, readComposeEntries(ROOT, config(mounts())), readHarnessEntries(harness())), 3);
});

test("rejects omitted clinic migration in the live harness", () => {
  assert.throws(() => verifyMigrationParity(EXPECTED, entries(), readHarnessEntries(harness([INIT, A]))), /Live E2E migration inventory mismatch/);
});

test("rejects a migration missing in both inventories", () => {
  assert.throws(() => verifyMigrationParity(EXPECTED, entries([INIT, A]), entries([INIT, A])), /Compose migration inventory mismatch/);
});

test("rejects an extra migration source", () => {
  assert.throws(() => verifyMigrationParity(EXPECTED, entries(), entries([...EXPECTED, "unexpected.sql"])), /extra: unexpected.sql/);
});

test("rejects execution order drift and initialization not first", () => {
  assert.throws(() => verifyMigrationParity(EXPECTED, entries(), entries([INIT, B, A])), /execution order differs/);
  assert.throws(() => verifyMigrationParity(EXPECTED, entries([A, INIT, B]), entries([A, INIT, B])), /initialization must execute first/);
});

test("rejects duplicate source or target", () => {
  assert.throws(() => verifyMigrationParity(EXPECTED, entries(), entries([INIT, A, A])), /Duplicate Live E2E source/);
  const duplicate = entries();
  duplicate[1].target = duplicate[0].target;
  assert.throws(() => verifyMigrationParity(EXPECTED, entries(), duplicate), /Duplicate Live E2E target/);
});

test("rejects non-read-only and outside-root mounts", () => {
  const writable = mounts();
  writable[0].read_only = false;
  assert.throws(() => readComposeEntries(ROOT, config(writable)), /read-only binds/);
  const outside = mounts();
  outside[0].source = resolve(ROOT, "..", "unexpected.sql");
  assert.throws(() => readComposeEntries(ROOT, config(outside)), /outside repository/);
});

test("rejects a whole initialization directory and missing clinic volume config", () => {
  assert.throws(() => readComposeEntries(ROOT, config([{ target: PREFIX.slice(0, -1) }])), /Whole initialization directories/);
  assert.throws(() => readComposeEntries(ROOT, {}), /Missing clinic-db/);
});

test("rejects non-static harness migration entries", () => {
  assert.throws(() => readHarnessEntries("const PG_MIGRATIONS = getMigrations();"), /non-static/);
  assert.throws(() => readHarnessEntries("const PG_MIGRATIONS = [[path, '01-init.sql']];"), /literal source\/target/);
});

test("rejects invalid mount names", () => {
  assert.throws(() => readHarnessEntries("const PG_MIGRATIONS = [['a.sql', '../01-init.sql']];"), /Invalid migration mount/);
});
