// Live WP08 End-to-End Acceptance Suite: Real PG18 + Real Clinic API + Real Blazor WASM + Two-Tab Chromium (SS-STD-001 v1.0).
import test from "node:test";
import assert from "node:assert/strict";
import crypto from "node:crypto";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import {
  sleep, findChromeExe, generateTotp, createEphemeralReceiptKeyFiles,
  startPostgres18, stopPostgres18, startClinicApi, seedSyntheticClinicData, LiveCdpClient
} from "./wp08E2eInfra.mjs";

const REPO_ROOT = path.resolve(".");
const API_DLL = path.resolve("src/Janaki.Clinic.Api/bin/Release/net10.0/Janaki.Clinic.Api.dll");
const WEB_ROOT = process.env.WP08_CLIENT_WEBROOT || path.resolve("src/Janaki.Clinic.Client/bin/Release/net10.0/wwwroot");
const CHROME_EXE = findChromeExe();

async function waitForText(cdp, sid, needle, timeoutMs = 20000) {
  const end = Date.now() + timeoutMs;
  while (Date.now() < end) {
    const text = await cdp.evalAsync(sid, `document.body?.innerText || ""`);
    if (text.includes(needle)) return text;
    await sleep(200);
  }
  const last = await cdp.evalAsync(sid, `document.body?.innerText || ""`);
  throw new Error(`Timed out waiting for "${needle}". Page text: ${last.slice(0, 1200)}`);
}

function setInput(cdp, sid, id, value) {
  const v = JSON.stringify(String(value));
  return cdp.evalAsync(sid, `(() => { const el = document.getElementById(${JSON.stringify(id)}); if (!el) throw new Error("missing #" + ${JSON.stringify(id)}); el.value = ${v}; el.dispatchEvent(new Event("input", { bubbles: true })); el.dispatchEvent(new Event("change", { bubbles: true })); })()`);
}

function clickButton(cdp, sid, label) {
  const t = JSON.stringify(label);
  return cdp.evalAsync(sid, `(() => { const b = [...document.querySelectorAll("button")].find(x => x.textContent.trim().includes(${t})); if (!b) throw new Error("missing btn " + ${t}); b.click(); })()`);
}

async function submitLoginForm(cdp, sid, { username, password, mfaCode, deviceId, deviceCredential, vaultPass = "" }) {
  await setInput(cdp, sid, "auth-user", username);
  await setInput(cdp, sid, "auth-pass", password);
  await setInput(cdp, sid, "auth-mfa", mfaCode);
  await setInput(cdp, sid, "auth-dev", deviceId);
  await setInput(cdp, sid, "auth-dev-cred", deviceCredential);
  if (vaultPass) await setInput(cdp, sid, "auth-offline-pass", vaultPass);
  await clickButton(cdp, sid, "Sign In & Unlock");
}

async function scenario01AuthAndBootstrap(cdp, sid, data) {
  await waitForText(cdp, sid, "Session Locked");
  await submitLoginForm(cdp, sid, { username: "rec.synth", password: "WrongPassword#1!", mfaCode: "000000", deviceId: data.device.deviceId, deviceCredential: data.device.deviceCredential });
  await waitForText(cdp, sid, "Invalid credentials or MFA code (401).");
  await submitLoginForm(cdp, sid, { username: "rec.synth", password: "RecSynthPassword#2026!", mfaCode: generateTotp(data.rec.totpSecretBase32, Date.now() - 30000), deviceId: data.device.deviceId, deviceCredential: data.device.deviceCredential, vaultPass: "VaultPin#2026!" });
  await waitForText(cdp, sid, "Patient Search & Directory");
}

async function scenario02PatientCrudAndRoleGating(cdp, sid) {
  await setInput(cdp, sid, "p-clinic-num", "SYN-E2E-01");
  await setInput(cdp, sid, "p-full-name", "Synthetic E2E Patient");
  await setInput(cdp, sid, "p-phone", "+977-9800000099");
  await clickButton(cdp, sid, "Save Patient");
  await waitForText(cdp, sid, "Registered patient.");
  await setInput(cdp, sid, "patient-search", "Synthetic E2E Patient");
  await clickButton(cdp, sid, "Search Patients");
  await waitForText(cdp, sid, "Synthetic E2E Patient");
  const list = await cdp.evalAsync(sid, `fetch('/api/v1/patients?search=Synthetic%20E2E%20Patient').then(r => r.json())`);
  return list[0];
}

async function verifyAssistantDeniedPatients(cdp, sid, data) {
  await clickButton(cdp, sid, "Lock Screen");
  await waitForText(cdp, sid, "Session Locked - Reauthentication Required");
  await submitLoginForm(cdp, sid, { username: "asst.synth", password: "AsstSynthPassword#2026!", mfaCode: generateTotp(data.asst.totpSecretBase32), deviceId: data.device.deviceId, deviceCredential: data.device.deviceCredential });
  await waitForText(cdp, sid, "Treatment Catalogue");
  const hasPatientsBtn = await cdp.evalAsync(sid, `[...document.querySelectorAll("nav button")].some(b => b.textContent.trim() === "Patients")`);
  const apiStatus = await cdp.evalAsync(sid, `fetch('/api/v1/patients?search=SYN').then(r => r.status)`);
  assert.equal(hasPatientsBtn, false);
  assert.equal(apiStatus, 403);
  await clickButton(cdp, sid, "Lock Screen");
  await waitForText(cdp, sid, "Session Locked - Reauthentication Required");
}

async function scenario03AppointmentAndConflict(cdp, sid, data, patient) {
  await submitLoginForm(cdp, sid, { username: "rec.synth", password: "RecSynthPassword#2026!", mfaCode: generateTotp(data.rec.totpSecretBase32, Date.now() + 30000), deviceId: data.device.deviceId, deviceCredential: data.device.deviceCredential, vaultPass: "VaultPin#2026!" });
  await waitForText(cdp, sid, "Authenticated Online Session");
  await clickButton(cdp, sid, "Schedule");
  await waitForText(cdp, sid, "Appointment Schedule");
  await fillAndSubmitAppointment(cdp, sid, patient.patientId, data.den.accountId, "09:00", "09:30");
  await waitForText(cdp, sid, "Saved Chair 1 at 09:00.");
  await fillAndSubmitAppointment(cdp, sid, patient.patientId, data.den.accountId, "09:15", "09:45");
  await waitForText(cdp, sid, "Visible chair conflict (409)");
}

async function fillAndSubmitAppointment(cdp, sid, patientId, dentistId, startTime, endTime) {
  await setInput(cdp, sid, "book-patient", patientId);
  await setInput(cdp, sid, "book-dentist", dentistId);
  await setInput(cdp, sid, "book-date", "2027-06-15");
  await setInput(cdp, sid, "book-chair", "1");
  await setInput(cdp, sid, "book-start", startTime);
  await setInput(cdp, sid, "book-end", endTime);
  await clickButton(cdp, sid, "Save Appointment");
}

async function scenario04To06OfflineReloadAndSync(cdp, sid, data, patient) {
  const opId = crypto.randomUUID();
  const payload = { full_name: "Synthetic E2E Updated", phone: "+977-9800000099", date_of_birth: null, notes_non_clinical: "Offline sealed note", confirm_duplicate: false };
  const enq = await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.enqueueDurableOperation(${JSON.stringify({ operationId: opId, authorAccountId: data.rec.accountId, deviceId: data.device.deviceId, operationType: "patient.update", resourceId: patient.patientId, expectedRowVersion: patient.rowVersion, summaryLabel: "SYN-E2E-01 offline edit", payload, nowUtcMs: Date.now() })}))`);
  assert.equal(enq.ok, true);
  const rawLeak = await cdp.evalAsync(sid, `new Promise(res => { const r = indexedDB.open('janaki-clinic-offline-v1', 1); r.onsuccess = () => { const q = r.result.transaction('sealed_outbox', 'readonly').objectStore('sealed_outbox').getAll(); q.onsuccess = () => res(JSON.stringify(q.result).includes('Offline sealed note')); }; })`);
  assert.equal(rawLeak, false);
  await cdp.send("Page.reload", {}, sid);
  await waitForText(cdp, sid, "Patient Search & Directory");
  await verifyReloadedSyncAndSignedReceipt(cdp, sid, data, patient);
}

async function verifyReloadedSyncAndSignedReceipt(cdp, sid, data, patient) {
  await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.unlockOfflineWorkspace(${JSON.stringify({ accountId: data.rec.accountId, roles: ["Receptionist"], passphrase: "VaultPin#2026!", nowUtcMs: Date.now() })}))`);
  await clickButton(cdp, sid, "Sync & Conflicts");
  await waitForText(cdp, sid, "SYN-E2E-01 offline edit");
  await clickButton(cdp, sid, "Sync Pending Now");
  await waitForText(cdp, sid, "Synced 1/1 operation(s); 0 conflict(s).");
  const updated = await cdp.evalAsync(sid, `fetch('/api/v1/patients/${patient.patientId}').then(r => r.json())`);
  assert.equal(updated.fullName, "Synthetic E2E Updated");
  assert.equal(updated.rowVersion, 2);
}

async function scenario07And08SignedConflictAndInvalidReceipt(cdp, sid, data, patient) {
  const conflictOpId = crypto.randomUUID();
  const payload = { full_name: "Stale Version Write", phone: null, date_of_birth: null, notes_non_clinical: null, confirm_duplicate: false };
  await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.enqueueDurableOperation(${JSON.stringify({ operationId: conflictOpId, authorAccountId: data.rec.accountId, deviceId: data.device.deviceId, operationType: "patient.update", resourceId: patient.patientId, expectedRowVersion: 1, summaryLabel: "Stale v1 conflict op", payload, nowUtcMs: Date.now() })}))`);
  await clickButton(cdp, sid, "Sync Pending Now");
  await waitForText(cdp, sid, "1 conflict(s)");
  await waitForText(cdp, sid, "Verified signed server conflict");
  const badOpId = crypto.randomUUID();
  await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.enqueueDurableOperation(${JSON.stringify({ operationId: badOpId, authorAccountId: data.rec.accountId, deviceId: data.device.deviceId, operationType: "patient.update", resourceId: patient.patientId, expectedRowVersion: 2, summaryLabel: "Bad receipt test", payload, nowUtcMs: Date.now() })}))`);
  const badRes = await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(async m => { const keys = await fetch('/api/v1/sync/receipt-keys').then(r => r.json()); return m.applyVerifiedReceiptToDurableOperation({ operationId: ${JSON.stringify(badOpId)}, envelope: { payload: 'e30', signature: 'AAAA' }, keyset: keys, nowUtcMs: Date.now() }); })`);
  assert.equal(badRes.isValid, false);
}

async function scenario09And10CrossTabLockAndResponsiveA11y(cdp, sidA, baseUrl) {
  const tabB = (await cdp.send("Target.createTarget", { url: baseUrl })).targetId;
  const sidB = (await cdp.send("Target.attachToTarget", { targetId: tabB, flatten: true })).sessionId;
  await waitForText(cdp, sidB, "Patient Search & Directory");
  await verifyRenderedA11y(cdp, sidB);
  await clickButton(cdp, sidA, "Lock Screen");
  await waitForText(cdp, sidB, "Session Locked");
}

async function verifyRenderedA11y(cdp, sid) {
  await cdp.send("Emulation.setDeviceMetricsOverride", { width: 375, height: 812, deviceScaleFactor: 1, mobile: true }, sid);
  const m = await cdp.evalAsync(sid, `({ overflow: document.documentElement.scrollWidth > 375, minBtn: Math.min(...[...document.querySelectorAll("button")].map(b => b.getBoundingClientRect().height)), skip: !!document.querySelector(".skip-link"), main: !!document.querySelector("main#main-content"), status: !!document.querySelector('[role="status"]') })`);
  assert.equal(m.overflow, false);
  assert.equal(m.minBtn >= 44, true);
  assert.equal(m.skip && m.main && m.status, true);
  await cdp.send("Emulation.setDeviceMetricsOverride", { width: 1280, height: 800, deviceScaleFactor: 1, mobile: false }, sid);
  const d = await cdp.evalAsync(sid, `({ overflow: document.documentElement.scrollWidth > 1280 })`);
  assert.equal(d.overflow, false);
}

async function setupLiveStack(tempDir, stack) {
  const keys = createEphemeralReceiptKeyFiles(tempDir);
  const dpDir = path.join(tempDir, "dpkeys");
  fs.mkdirSync(dpDir, { recursive: true });
  stack.pg = await startPostgres18(REPO_ROOT, 55432);
  const bootstrapToken = "wp08-synthetic-bootstrap-token";
  stack.api = await startClinicApi({ apiDll: API_DLL, webRoot: WEB_ROOT, port: 5188, connStr: stack.pg.connStr, dpDir, keys, tempDir, bootstrapToken });
  stack.data = await seedSyntheticClinicData(stack.api.baseUrl, bootstrapToken);
  stack.cdp = await LiveCdpClient.launch(CHROME_EXE);
}

async function teardownLiveStack(stack, tempDir) {
  await stack.cdp?.close();
  stack.api?.proc?.kill();
  stack.api?.proc?.unref();
  if (stack.pg?.name) stopPostgres18(stack.pg.name);
  try { fs.rmSync(tempDir, { recursive: true, force: true }); } catch {}
}

function logLiveFailure(stack) {
  if (stack.cdp?.consoleLogs?.length) console.error("BROWSER CONSOLE:\n", stack.cdp.consoleLogs.join("\n"));
  if (stack.api) console.error("API LOGS:\n", stack.api.getLogs().slice(-1500));
}

async function openPrimaryTabAndRun(stack) {
  const tabA = (await stack.cdp.send("Target.createTarget", { url: stack.api.baseUrl })).targetId;
  const sidA = (await stack.cdp.send("Target.attachToTarget", { targetId: tabA, flatten: true })).sessionId;
  await stack.cdp.send("Runtime.enable", {}, sidA);
  await runAllTenLiveWorkflows(stack.cdp, sidA, stack.data, stack.api.baseUrl);
}

test("WP08 Live E2E: PG18 + Clinic API + Blazor WASM + Two-Tab Chromium (10 acceptance workflows)", { skip: !CHROME_EXE || !fs.existsSync(API_DLL) }, async () => {
  const tempDir = fs.mkdtempSync(path.join(os.tmpdir(), "janaki-wp08-stack-"));
  const stack = {};
  try {
    await setupLiveStack(tempDir, stack);
    await openPrimaryTabAndRun(stack);
  } catch (e) {
    logLiveFailure(stack);
    throw e;
  } finally { await teardownLiveStack(stack, tempDir); }
});

async function runAllTenLiveWorkflows(cdp, sidA, data, baseUrl) {
  await scenario01AuthAndBootstrap(cdp, sidA, data);
  const patient = await scenario02PatientCrudAndRoleGating(cdp, sidA, data);
  await verifyAssistantDeniedPatients(cdp, sidA, data);
  await scenario03AppointmentAndConflict(cdp, sidA, data, patient);
  await scenario04To06OfflineReloadAndSync(cdp, sidA, data, patient);
  await scenario07And08SignedConflictAndInvalidReceipt(cdp, sidA, data, patient);
  await scenario09And10CrossTabLockAndResponsiveA11y(cdp, sidA, baseUrl);
}
