// Live WP08 End-to-End Acceptance Suite: Real PG18 + Real HTTPS Clinic API + Real Blazor WASM + Two-Tab Chromium (SS-STD-001 v1.0).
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

function assertLivePrerequisites() {
  if (!CHROME_EXE) throw new Error("Missing prerequisite: Chrome/Edge executable not found.");
  if (!fs.existsSync(API_DLL)) throw new Error(`Missing prerequisite: build Release API first (${API_DLL}).`);
  if (!fs.existsSync(path.join(WEB_ROOT, "index.html"))) throw new Error(`Missing prerequisite: publish Blazor WASM webroot (${WEB_ROOT}).`);
}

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

function readRawSealedOutbox(cdp, sid) {
  return cdp.evalAsync(sid, `new Promise(res => { const r = indexedDB.open('janaki-clinic-offline-v1', 1); r.onsuccess = () => { const q = r.result.transaction('sealed_outbox', 'readonly').objectStore('sealed_outbox').getAll(); q.onsuccess = () => res(q.result); }; })`);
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

async function verifyRolePolicyLogin(cdp, sid, creds, expected, afterNav = null) {
  await submitLoginForm(cdp, sid, creds);
  await waitForText(cdp, sid, "Authenticated Online Session");
  if (expected.patNav) { await clickButton(cdp, sid, "Patients"); await waitForText(cdp, sid, "Patient Search & Directory"); }
  const nav = await cdp.evalAsync(sid, `({ patNav: [...document.querySelectorAll("nav button")].some(b => b.textContent.trim() === "Patients"), savePat: [...document.querySelectorAll("button")].some(b => b.textContent.trim() === "Save Patient") })`);
  const status = await cdp.evalAsync(sid, `fetch(${JSON.stringify(expected.probeUrl)}).then(r => r.status)`);
  assert.equal(nav.patNav === expected.patNav && nav.savePat === expected.savePat && status === expected.probeStatus, true);
  if (afterNav) await afterNav();
  await clickButton(cdp, sid, "Lock Screen");
  await waitForText(cdp, sid, "Session Locked - Reauthentication Required");
}

async function verifyAllFiveRolesLive(cdp, sid, data) {
  await clickButton(cdp, sid, "Lock Screen");
  await waitForText(cdp, sid, "Session Locked - Reauthentication Required");
  await verifyRolePolicyLogin(cdp, sid, { username: "asst.synth", password: "AsstSynthPassword#2026!", mfaCode: generateTotp(data.asst.totpSecretBase32), deviceId: data.device.deviceId, deviceCredential: data.device.deviceCredential }, { patNav: false, savePat: false, probeUrl: "/api/v1/patients?search=SYN", probeStatus: 403 });
  await verifyRolePolicyLogin(cdp, sid, { username: "den.synth", password: "DenSynthPassword#2026!", mfaCode: generateTotp(data.den.totpSecretBase32), deviceId: data.device.deviceId, deviceCredential: data.device.deviceCredential }, { patNav: true, savePat: false, probeUrl: "/api/v1/patients?search=SYN", probeStatus: 200 });
  await verifyRolePolicyLogin(cdp, sid, { username: "admin.synth", password: "AdminSynthPassword#2026!", mfaCode: generateTotp(data.admin.totpSecretBase32, Date.now() + 30000), deviceId: data.device.deviceId, deviceCredential: data.device.deviceCredential }, { patNav: true, savePat: true, probeUrl: "/api/v1/patients?search=SYN", probeStatus: 200 }, () => verifyCatalogueEditAndLifecycle(cdp, sid));
  await verifyRolePolicyLogin(cdp, sid, { username: "owner.synth", password: "OwnerSynthPassword#2026!", mfaCode: generateTotp(data.owner.totpSecretBase32, Date.now() + 30000), deviceId: data.device.deviceId, deviceCredential: data.device.deviceCredential }, { patNav: false, savePat: false, probeUrl: "/api/v1/patients?search=SYN", probeStatus: 403 });
}

function kathmanduTodayIso() {
  return new Date(Date.now() + 345 * 60000).toISOString().slice(0, 10);
}

async function setNetworkOffline(cdp, sid, offline) {
  await cdp.send("Network.enable", {}, sid);
  await cdp.send("Network.emulateNetworkConditions", { offline, latency: 0, downloadThroughput: -1, uploadThroughput: -1 }, sid);
}

async function unlockVaultViaUi(cdp, sid, passphrase) {
  await clickButton(cdp, sid, "Sync & Conflicts");
  await waitForText(cdp, sid, "Local Offline Vault Passphrase");
  await setInput(cdp, sid, "vault-unlock-pass", passphrase);
  await clickButton(cdp, sid, "Unlock Offline Vault");
  await waitForText(cdp, sid, "Encrypted offline vault unlocked.");
}

async function refreshOfflineCacheAndReturnToPatients(cdp, sid) {
  await clickButton(cdp, sid, "Sync & Conflicts");
  await clickButton(cdp, sid, "Refresh");
  await waitForText(cdp, sid, "Sync status and offline cache refreshed.");
  await clickButton(cdp, sid, "Patients");
  await waitForText(cdp, sid, "Patient Search & Directory");
}

async function verifyCatalogueEditAndLifecycle(cdp, sid) {
  await clickButton(cdp, sid, "Treatment Catalogue");
  await waitForText(cdp, sid, "Treatment Catalogue (NPR)");
  await setInput(cdp, sid, "cat-code", "SCAL-E2E");
  await setInput(cdp, sid, "cat-name", "Ultrasonic E2E");
  await setInput(cdp, sid, "cat-dur", "30");
  await setInput(cdp, sid, "cat-fee", "1500.00");
  await clickButton(cdp, sid, "Add Treatment");
  await waitForText(cdp, sid, "Created treatment.");
  await editAndToggleCatalogueTreatment(cdp, sid);
}

async function editAndToggleCatalogueTreatment(cdp, sid) {
  await clickButton(cdp, sid, "Edit");
  await setInput(cdp, sid, "cat-name", "Ultrasonic E2E Updated");
  await clickButton(cdp, sid, "Update Treatment");
  await waitForText(cdp, sid, "Updated treatment.");
  await clickButton(cdp, sid, "Deactivate");
  await waitForText(cdp, sid, "Deactivated treatment.");
  await cdp.evalAsync(sid, `document.querySelector('input[type="checkbox"]').click()`);
  await waitForText(cdp, sid, "Reactivate");
  await clickButton(cdp, sid, "Reactivate");
  await waitForText(cdp, sid, "Reactivated treatment.");
}

async function verifyRescheduleAndRefreshCache(cdp, sid, data, patient) {
  await clickButton(cdp, sid, "Reschedule");
  await setInput(cdp, sid, "book-start", "10:00");
  await setInput(cdp, sid, "book-end", "10:30");
  await clickButton(cdp, sid, "Save Reschedule");
  await waitForText(cdp, sid, "Saved Chair 1 at 10:00.");
  await fillAndSubmitAppointment(cdp, sid, patient.patientId, data.den.accountId, "11:00", "11:30");
  await waitForText(cdp, sid, "Saved Chair 1 at 11:00.");
  await clickButton(cdp, sid, "Cancel");
  await waitForText(cdp, sid, "Appointment marked cancelled.");
  await refreshOfflineCacheAndReturnToPatients(cdp, sid);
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
  await verifyRescheduleAndRefreshCache(cdp, sid, data, patient);
}

async function fillAndSubmitAppointment(cdp, sid, patientId, dentistId, startTime, endTime) {
  await setInput(cdp, sid, "book-patient", patientId);
  await setInput(cdp, sid, "book-dentist", dentistId);
  await setInput(cdp, sid, "book-date", kathmanduTodayIso());
  await setInput(cdp, sid, "book-chair", "1");
  await setInput(cdp, sid, "book-start", startTime);
  await setInput(cdp, sid, "book-end", endTime);
  await clickButton(cdp, sid, "Save Appointment");
}

async function verifyNegativeIdentityAndBigVersion(cdp, sid, data, patient, opId) {
  const payload = { full_name: "Negative Check", phone: null, date_of_birth: null, notes_non_clinical: null, confirm_duplicate: false };
  const wrongAcct = await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.enqueueDurableOperation(${JSON.stringify({ operationId: crypto.randomUUID(), authorAccountId: data.asst.accountId, deviceId: data.device.deviceId, operationType: "patient.update", resourceId: patient.patientId, expectedRowVersion: "1", summaryLabel: "bad", payload, nowUtcMs: Date.now() })}))`);
  const wrongDev = await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.enqueueDurableOperation(${JSON.stringify({ operationId: crypto.randomUUID(), authorAccountId: data.rec.accountId, deviceId: "WRONG-DEV", operationType: "patient.update", resourceId: patient.patientId, expectedRowVersion: "1", summaryLabel: "bad", payload, nowUtcMs: Date.now() })}))`);
  const dupOp = await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.enqueueDurableOperation(${JSON.stringify({ operationId: opId, authorAccountId: data.rec.accountId, deviceId: data.device.deviceId, operationType: "patient.update", resourceId: patient.patientId, expectedRowVersion: "1", summaryLabel: "dup", payload, nowUtcMs: Date.now() })}))`);
  assert.equal(wrongAcct.reason, "session_account_mismatch");
  assert.equal(wrongDev.reason, "session_device_mismatch");
  assert.equal(dupOp.reason, "duplicate_operation_id");
}

async function performOfflineUiEditDuringOutage(cdp, sid) {
  await setNetworkOffline(cdp, sid, true);
  await setInput(cdp, sid, "patient-search", "Synthetic E2E Patient");
  await clickButton(cdp, sid, "Search Patients");
  await waitForText(cdp, sid, "Offline encrypted cache active");
  await waitForText(cdp, sid, "Synthetic E2E Patient");
  await clickButton(cdp, sid, "Edit");
  await setInput(cdp, sid, "p-full-name", "Synthetic E2E Updated");
  await setInput(cdp, sid, "p-notes", "Offline sealed note");
  await clickButton(cdp, sid, "Queue Offline Update");
  await waitForText(cdp, sid, "Encrypted offline operation queued.");
}

async function verifyColdStartOfflineUnlockViaUi(cdp, sid, accountId) {
  await clickButton(cdp, sid, "Lock Screen");
  await waitForText(cdp, sid, "Offline Local Vault Unlock (No Network)");
  const lockedCache = await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.readCachedOfflineCopy(Date.now()))`);
  assert.equal(lockedCache.reason, "session_locked");
  await setInput(cdp, sid, "cold-offline-account", accountId);
  await setInput(cdp, sid, "cold-offline-pass", "VaultPin#2026!");
  await clickButton(cdp, sid, "Unlock Offline Session");
  await waitForText(cdp, sid, "Patient Search & Directory");
}

async function scenario04To06OfflineReloadAndSync(cdp, sid, data, patient) {
  await performOfflineUiEditDuringOutage(cdp, sid);
  const rawEntries = await readRawSealedOutbox(cdp, sid);
  assert.equal(rawEntries.length, 1);
  const opId = rawEntries[0].operationId;
  await verifyNegativeIdentityAndBigVersion(cdp, sid, data, patient, opId);
  await assertZeroSecondaryDbAndZeroPlaintext(cdp, sid);
  await verifyColdStartOfflineUnlockViaUi(cdp, sid, data.rec.accountId);
  await restoreNetworkAndReloadSync(cdp, sid, data, patient, opId);
}

async function restoreNetworkAndReloadSync(cdp, sid, data, patient, opId) {
  await setNetworkOffline(cdp, sid, false);
  await cdp.send("Page.reload", {}, sid);
  await waitForText(cdp, sid, "Patient Search & Directory");
  await verifyReloadedSyncAndSealedTransition(cdp, sid, data, patient, opId);
}

function handlePausedSyncResponse(cdp, state, params, evSid) {
  if (!state.dropped) {
    state.dropped = true;
    cdp.send("Fetch.failRequest", { requestId: params.requestId, errorReason: "Failed" }, evSid);
    return;
  }
  cdp.send("Fetch.continueRequest", { requestId: params.requestId }, evSid);
}

async function dropFirstSyncResponseAndRetry(cdp, sid, patient, opId) {
  const intercept = { dropped: false };
  cdp.onEvent("Fetch.requestPaused", (p, s) => handlePausedSyncResponse(cdp, intercept, p, s));
  await cdp.send("Fetch.enable", { patterns: [{ urlPattern: "*/api/v1/sync/operations*", requestStage: "Response" }] }, sid);
  await clickButton(cdp, sid, "Sync Pending Now");
  await sleep(1500);
  await cdp.send("Fetch.disable", {}, sid);
  cdp.onEvent("Fetch.requestPaused", null);
  assert.equal(intercept.dropped, true);
  assert.equal((await readRawSealedOutbox(cdp, sid)).find((r) => r.operationId === opId).status, "pending");
  await assertCommittedOnceAndRetryAccepted(cdp, sid, patient);
}

async function assertCommittedOnceAndRetryAccepted(cdp, sid, patient) {
  const beforeRetry = await cdp.evalAsync(sid, `fetch('/api/v1/patients/${patient.patientId}').then(r => r.json())`);
  assert.equal(beforeRetry.rowVersion, 2);
  await clickButton(cdp, sid, "Sync Pending Now");
  await waitForText(cdp, sid, "Synced 1/1 operation(s); 0 conflict(s).");
  const afterRetry = await cdp.evalAsync(sid, `fetch('/api/v1/patients/${patient.patientId}').then(r => r.json())`);
  assert.equal(afterRetry.rowVersion, 2);
}

async function assertZeroSecondaryDbAndZeroPlaintext(cdp, sid) {
  const dbs = await cdp.evalAsync(sid, `indexedDB.databases().then(l => l.map(d => d.name))`);
  assert.equal(dbs.includes("janaki-clinic-ui-sync-index-v1"), false);
  const rawJson = JSON.stringify(await readRawSealedOutbox(cdp, sid));
  assert.equal(rawJson.includes("Offline sealed note"), false);
  assert.equal(rawJson.includes("Synthetic E2E Updated"), false);
  assert.equal(rawJson.includes("patient.update"), false);
}

async function verifyReloadedSyncAndSealedTransition(cdp, sid, data, patient, opId) {
  const lockedList = await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.listDurableOperations(Date.now()))`);
  assert.equal(lockedList.length, 0);
  await unlockVaultViaUi(cdp, sid, "VaultPin#2026!");
  await waitForText(cdp, sid, "Update SYN-E2E-01 (Synthetic E2E Updated)");
  await dropFirstSyncResponseAndRetry(cdp, sid, patient, opId);
  await assertSealedAcceptedPersistsAfterReload(cdp, sid, data, patient, opId);
}

async function assertSealedAcceptedPersistsAfterReload(cdp, sid, data, patient, opId) {
  const updated = await cdp.evalAsync(sid, `fetch('/api/v1/patients/${patient.patientId}').then(r => r.json())`);
  assert.equal(updated.fullName, "Synthetic E2E Updated");
  assert.equal(updated.rowVersion, 2);
  await cdp.send("Page.reload", {}, sid);
  await waitForText(cdp, sid, "Patient Search & Directory");
  const sealed = (await readRawSealedOutbox(cdp, sid)).find((r) => r.operationId === opId);
  assert.equal(sealed.status, "accepted");
  assert.equal(sealed.serverRowVersion, "2");
  assert.equal(typeof sealed.syncReceiptId, "string");
  await unlockVaultViaUi(cdp, sid, "VaultPin#2026!");
}

async function scenario07ConflictReviewAndInvalidReceipt(cdp, sid, data, patient) {
  await clickButton(cdp, sid, "Sync & Conflicts");
  const conflictOpId = crypto.randomUUID();
  const payload = { full_name: "Stale Version Write", phone: null, date_of_birth: null, notes_non_clinical: null, confirm_duplicate: false };
  await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.enqueueDurableOperation(${JSON.stringify({ operationId: conflictOpId, authorAccountId: data.rec.accountId, deviceId: data.device.deviceId, operationType: "patient.update", resourceId: patient.patientId, expectedRowVersion: "1", summaryLabel: "Stale v1 conflict op", payload, nowUtcMs: Date.now() })}))`);
  await clickButton(cdp, sid, "Sync Pending Now");
  await waitForText(cdp, sid, "Verified signed server conflict");
  await clickButton(cdp, sid, "Mark Reviewed");
  await waitForText(cdp, sid, "conflict (reviewed)");
  const sealedConflict = (await readRawSealedOutbox(cdp, sid)).find((r) => r.operationId === conflictOpId);
  assert.equal(sealedConflict.status === "conflict" && sealedConflict.conflictReviewed === true, true);
}

async function scenario08InvalidReceiptBigVersionAndLegacyRecovery(cdp, sid, data, patient) {
  const badOpId = crypto.randomUUID();
  const payload = { full_name: "BigInt Test", phone: null, date_of_birth: null, notes_non_clinical: null, confirm_duplicate: false };
  await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.enqueueDurableOperation(${JSON.stringify({ operationId: badOpId, authorAccountId: data.rec.accountId, deviceId: data.device.deviceId, operationType: "patient.update", resourceId: patient.patientId, expectedRowVersion: "9007199254740993", summaryLabel: "BigInt + invalid receipt", payload, nowUtcMs: Date.now() })}))`);
  const decBig = await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.decryptDurableOperation(${JSON.stringify(badOpId)}, Date.now()))`);
  assert.equal(decBig.expectedRowVersion, "9007199254740993");
  const badRes = await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(async m => { const keys = await fetch('/api/v1/sync/receipt-keys').then(r => r.json()); return m.applyVerifiedReceiptToDurableOperation({ operationId: ${JSON.stringify(badOpId)}, envelope: { payload: 'e30', signature: 'AAAA' }, keyset: keys, nowUtcMs: Date.now() }); })`);
  assert.equal(badRes.isValid, false);
  const sealedPending = (await readRawSealedOutbox(cdp, sid)).find((r) => r.operationId === badOpId);
  assert.equal(sealedPending.status, "pending");
  await verifyLegacyRecoveryVisibility(cdp, sid, data);
}

async function verifyLegacyRecoveryVisibility(cdp, sid, data) {
  const legacyOpId = crypto.randomUUID();
  await cdp.evalAsync(sid, `(async () => { const s = await import('/js/offlineEncryptedStore.js'); const l = await import('/js/offlineLockCoordinator.js'); const db = await s.openOfflineDatabase(indexedDB); const c = l.createCrossTabLockCoordinator(window, 'leg-tab', () => {}); const u = await s.unlockPartition(db, window, { accountId: ${JSON.stringify(data.rec.accountId)}, roles: ['Receptionist'], partition: s.PARTITION_RECEPTION, passphrase: 'VaultPin#2026!', nowUtcMs: Date.now(), lockCoordinator: c }); await s.enqueueEncryptedOutbox(db, window, u.session, { operationId: ${JSON.stringify(legacyOpId)}, expectedRowVersion: '1', createdUtcMs: Date.now(), payload: { legacyOnly: true }, nowUtcMs: Date.now() }); c.dispose(); })()`);
  await unlockVaultViaUi(cdp, sid, "VaultPin#2026!");
  await waitForText(cdp, sid, "recovery_required");
  const decLeg = await cdp.evalAsync(sid, `import('/js/clinicOfflineWorkspaceAdapter.js').then(m => m.decryptDurableOperation(${JSON.stringify(legacyOpId)}, Date.now()))`);
  assert.equal(decLeg.ok, false);
  assert.equal(decLeg.reason, "recovery_required");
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
  const m = await cdp.evalAsync(sid, `({ overflow: document.documentElement.scrollWidth > 375, minBtn: Math.min(...[...document.querySelectorAll("button")].map(b => b.getBoundingClientRect().height)), skip: !!document.querySelector(".skip-link"), main: !!document.querySelector("main#main-content"), status: !!document.querySelector('[role="status"]'), unlabeled: [...document.querySelectorAll("input:not([type=checkbox]),textarea")].filter(i => !i.id || !document.querySelector('label[for="' + i.id + '"]')).length })`);
  assert.equal(m.overflow, false);
  assert.equal(m.minBtn >= 44, true);
  assert.equal(m.skip && m.main && m.status && m.unlabeled === 0, true);
  await verifyDesktopAndContrastA11y(cdp, sid);
}

async function verifyDesktopAndContrastA11y(cdp, sid) {
  await cdp.send("Emulation.setDeviceMetricsOverride", { width: 1280, height: 800, deviceScaleFactor: 1, mobile: false }, sid);
  const d = await cdp.evalAsync(sid, `(() => { const lum = c => { const [r,g,b] = c.match(/\\d+/g).map(n => { const v = n/255; return v<=0.03928 ? v/12.92 : ((v+0.055)/1.055)**2.4; }); return 0.2126*r+0.7152*g+0.0722*b; }; const ratio = (a,b) => (Math.max(lum(a),lum(b))+0.05)/(Math.min(lum(a),lum(b))+0.05); const bs = getComputedStyle(document.body); const f = document.querySelector(".skip-link"); f?.focus(); return { overflow: document.documentElement.scrollWidth > 1280, focusable: document.activeElement === f, bodyContrast: ratio(bs.color, bs.backgroundColor) }; })()`);
  assert.equal(d.overflow, false);
  assert.equal(d.focusable, true);
  assert.equal(d.bodyContrast >= 4.5, true);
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

test("WP08 Live E2E: PG18 + HTTPS API + Blazor WASM + Two-Tab Chromium (full R03 acceptance)", async () => {
  assertLivePrerequisites();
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
  const patient = await scenario02PatientCrudAndRoleGating(cdp, sidA);
  await verifyAllFiveRolesLive(cdp, sidA, data);
  await scenario03AppointmentAndConflict(cdp, sidA, data, patient);
  await scenario04To06OfflineReloadAndSync(cdp, sidA, data, patient);
  await scenario07ConflictReviewAndInvalidReceipt(cdp, sidA, data, patient);
  await scenario08InvalidReceiptBigVersionAndLegacyRecovery(cdp, sidA, data, patient);
  await scenario09And10CrossTabLockAndResponsiveA11y(cdp, sidA, baseUrl);
}
