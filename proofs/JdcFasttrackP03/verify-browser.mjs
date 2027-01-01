// Bounded actual WASM API verification: read-only synthetic fixture host on loopback only.
import { spawn } from 'node:child_process';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join, resolve, sep } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';

const origin = 'http://127.0.0.1:18746';
const deadlineMs = 30_000;
const outcomes = [];
const blocked = [];
const errors = [];
const apiRequests = new Map();
const apiResponses = new Map();
const malformedPatient = process.argv[2] === '--malformed-patient';
const failureStatus = malformedPatient ? 200 : 503;
const failureLabel = malformedPatient ? 'Deliberate malformed patient HTTP 200 has expected two responses' : 'Deliberate fixture 503 has expected two responses';
const allowedSearches = ['Synthetic Patient A', 'synthetic   patient b', 'Synthetic unavailable'];
const allowedDates = ['2026-12-27', '2026-12-28'];
const searchKey = value => `patients:${value}`;
const dateKey = value => `appointments:${value}`;
const selectors = {
  patient: '.patient-list li', query: '#jdc-v14-patient-query', desktop: '.appointment-card',
  mobile: '.agenda-card', status: '.status-filter select', day: '#v15-clinic-date',
  totals: '.daily-summary dd', apiSearch: '#v15-api-search', refresh: '#v15-api-refresh',
  apiStatus: '.v15-api-status', apiError: '.v15-api-error'
};
const quote = value => JSON.stringify(value);
const chromeArguments = profile => [
  '--headless=new', '--disable-gpu', '--disable-background-networking', '--disable-component-update',
  '--disable-default-apps', '--disable-sync', '--no-first-run', '--no-default-browser-check',
  '--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE localhost, EXCLUDE 127.0.0.1',
  '--remote-debugging-address=127.0.0.1', '--remote-debugging-port=0',
  `--user-data-dir=${profile}`, 'about:blank'
];

function record(name) {
  outcomes.push(name);
  console.log(`PASS ${name}`);
}

async function until(name, condition) {
  const end = Date.now() + deadlineMs;
  while (Date.now() < end) {
    if (await condition()) return;
    await delay(100);
  }
  throw new Error(`Timed out: ${name}`);
}

async function activePort(profile) {
  let port;
  await until('Chrome loopback debugging port', async () => {
    const data = await readFile(join(profile, 'DevToolsActivePort'), 'utf8').catch(() => '');
    port = Number(data.split(/\r?\n/)[0]);
    return Number.isInteger(port) && port > 0 && port <= 65535;
  });
  return port;
}

async function pageEndpoint(port) {
  const response = await fetch(`http://127.0.0.1:${port}/json/list`, { signal: AbortSignal.timeout(deadlineMs) });
  if (!response.ok) throw new Error(`CDP endpoint status ${response.status}`);
  const target = (await response.json()).find(item => item.type === 'page');
  if (!target?.webSocketDebuggerUrl) throw new Error('No Chrome page target');
  const endpoint = new URL(target.webSocketDebuggerUrl);
  if (endpoint.hostname !== '127.0.0.1' || Number(endpoint.port) !== port || endpoint.protocol !== 'ws:')
    throw new Error('Rejected non-loopback CDP endpoint');
  return endpoint.href;
}

function settleSocket(timer, handler, value) {
  clearTimeout(timer);
  handler(value);
}

async function connect(endpoint) {
  const socket = new WebSocket(endpoint);
  await new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error('CDP connection timeout')), deadlineMs);
    socket.addEventListener('open', () => settleSocket(timer, resolve), { once: true });
    socket.addEventListener('error', () => settleSocket(timer, reject, new Error('CDP socket error')), { once: true });
  });
  return socket;
}

function responseHandler(pending, message) {
  const item = pending.get(message.id);
  if (!item) return;
  pending.delete(message.id);
  clearTimeout(item.timer);
  if (message.error) item.reject(new Error(`${item.method}: ${message.error.message}`));
  else item.resolve(message.result);
}

function sendCommand(socket, pending, sequence, method, params) {
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => {
      pending.delete(sequence);
      reject(new Error(`CDP timeout: ${method}`));
    }, deadlineMs);
    pending.set(sequence, { resolve, reject, timer, method });
    socket.send(JSON.stringify({ id: sequence, method, params }));
  });
}

function createClient(socket) {
  const pending = new Map();
  let sequence = 0;
  const send = (method, params = {}) => sendCommand(socket, pending, ++sequence, method, params);
  socket.addEventListener('message', event => {
    const message = JSON.parse(event.data);
    if (message.id !== undefined) responseHandler(pending, message);
    else handleEvent(send, message);
  });
  return { send, close: () => socket.close() };
}

function apiKey(target) {
  const query = [...target.searchParams];
  if (query.length !== 1) return null;
  const [name, value] = query[0];
  if (target.pathname === '/api/v1/patients' && name === 'search' && allowedSearches.includes(value)) return searchKey(value);
  if (target.pathname === '/api/v1/appointments' && name === 'clinicDate' && allowedDates.includes(value)) return dateKey(value);
  return null;
}

function isApi(target) {
  const path = decodeURIComponent(target.pathname).toLowerCase();
  return path === '/api' || path.startsWith('/api/');
}

function permitted(url, method = 'GET') {
  if (!['GET', 'HEAD'].includes(method)) return false;
  if (url.startsWith('data:') || url.startsWith(`blob:${origin}/`) || url === 'about:blank') return true;
  try {
    const target = new URL(url);
    if (target.origin !== origin || target.username || target.password) return false;
    return !isApi(target) || method === 'GET' && apiKey(target) !== null;
  } catch { return false; }
}

function hasCredentialHeaders(headers) {
  return Object.keys(headers).some(name => ['authorization', 'cookie'].includes(name.toLowerCase()));
}

function apiRequest(request) {
  const target = new URL(request.url);
  if (target.origin !== origin || !isApi(target)) return;
  const key = apiKey(target);
  if (key === null || request.method !== 'GET') return;
  if (hasCredentialHeaders(request.headers)) errors.push('Unexpected fixture API credential header');
  apiRequests.set(key, (apiRequests.get(key) || 0) + 1);
}

function cachePolicy(headers) {
  const normalized = Object.fromEntries(Object.entries(headers).map(([name, value]) => [name.toLowerCase(), String(value).toLowerCase()]));
  const directives = (normalized['cache-control'] || '').split(',').map(value => value.trim());
  return ['no-store', 'no-cache', 'must-revalidate'].every(directive => directives.includes(directive)) && normalized.pragma === 'no-cache';
}

function apiResponse(response) {
  const target = new URL(response.url);
  if (target.origin !== origin || !isApi(target)) return;
  const key = apiKey(target);
  if (key === null) return;
  const status = key === searchKey('Synthetic unavailable') ? failureStatus : 200;
  if (response.status !== status || !cachePolicy(response.headers)) errors.push(`Unexpected fixture API status or cache policy for ${key}`);
  apiResponses.set(key, (apiResponses.get(key) || 0) + 1);
}

function intercept(send, params) {
  const allow = permitted(params.request.url, params.request.method);
  if (!allow) blocked.push(params.request.url);
  const method = allow ? 'Fetch.continueRequest' : 'Fetch.failRequest';
  const details = allow ? { requestId: params.requestId }
    : { requestId: params.requestId, errorReason: 'BlockedByClient' };
  send(method, details).catch(error => errors.push(`Fetch decision: ${error.message}`));
}

function handleEvent(send, message) {
  if (message.method === 'Fetch.requestPaused') intercept(send, message.params);
  if (message.method === 'Network.requestWillBeSent') {
    const request = message.params.request;
    if (!permitted(request.url, request.method)) blocked.push(request.url);
    else apiRequest(request);
  }
  if (message.method === 'Network.requestWillBeSentExtraInfo' && hasCredentialHeaders(message.params.headers)) errors.push('Unexpected browser credential header');
  if (message.method === 'Network.responseReceived') apiResponse(message.params.response);
  if (message.method === 'Network.webSocketCreated') blocked.push(message.params.url);
  if (message.method === 'Runtime.exceptionThrown') errors.push(message.params.exceptionDetails.text);
  if (message.method === 'Runtime.consoleAPICalled' && message.params.type === 'error') errors.push(message.params.args.map(item => item.value ?? item.description ?? item.type).join(' ').slice(0, 1000));
}

async function configure(client) {
  await client.send('Page.enable');
  await client.send('Runtime.enable');
  await client.send('Network.enable');
  await client.send('Network.setCacheDisabled', { cacheDisabled: true });
  await client.send('Network.setBlockedURLs', { urls: ['ws://*', 'wss://*'] });
  await client.send('Fetch.enable', { patterns: [{ urlPattern: 'http*', requestStage: 'Request' }] });
}

async function evaluate(client, expression) {
  const result = await client.send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
  if (result.exceptionDetails) throw new Error(`Browser expression failed: ${result.exceptionDetails.text}`);
  return result.result.value;
}

async function expect(client, name, expression) {
  await until(name, () => evaluate(client, expression));
  record(name);
}

const count = (selector, total) => `document.querySelectorAll(${quote(selector)}).length === ${total}`;
const has = (selector, text) => `document.querySelector(${quote(selector)})?.textContent.includes(${quote(text)}) === true`;
const totals = values => `JSON.stringify([...document.querySelectorAll(${quote(selectors.totals)})].map(e => e.textContent.trim())) === ${quote(JSON.stringify(values.map(String)))}`;

async function control(client, selector, value, eventName) {
  const expression = `(() => { const el = document.querySelector(${quote(selector)}); if (!el || el.disabled) return false; el.value = ${quote(value)}; el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event(${quote(eventName)}, { bubbles: true })); return el.value === ${quote(value)}; })()`;
  if (!await evaluate(client, expression)) throw new Error(`Control change rejected: ${selector}`);
}

async function key(client, keyName, code, windowsVirtualKeyCode, modifiers = 0) {
  const fields = { key: keyName, code, windowsVirtualKeyCode, modifiers };
  await client.send('Input.dispatchKeyEvent', { type: 'keyDown', ...fields });
  await client.send('Input.dispatchKeyEvent', { type: 'keyUp', ...fields });
}

async function fill(client, selector, value) {
  const focused = await evaluate(client, `(() => { const el = document.querySelector(${quote(selector)}); if (!el || el.disabled) return false; el.scrollIntoView(); el.focus(); return document.activeElement === el; })()`);
  if (!focused) throw new Error('Search input could not receive focus');
  await key(client, 'a', 'KeyA', 65, 2);
  await key(client, 'Backspace', 'Backspace', 8);
  if (value) await client.send('Input.insertText', { text: value });
  await until('Search input value', () => evaluate(client, `document.querySelector(${quote(selector)}).value === ${quote(value)}`));
}

async function click(client, selector) {
  const point = await evaluate(client, `(() => { const el = document.querySelector(${quote(selector)}); if (!el || el.disabled) return null; el.scrollIntoView({block:'center'}); const rect = el.getBoundingClientRect(); return {x:rect.x+rect.width/2,y:rect.y+rect.height/2}; })()`);
  if (!point) throw new Error(`Button unavailable: ${selector}`);
  await client.send('Input.dispatchMouseEvent', { type: 'mousePressed', ...point, button: 'left', clickCount: 1 });
  await client.send('Input.dispatchMouseEvent', { type: 'mouseReleased', ...point, button: 'left', clickCount: 1 });
}

function matchesCounts(expected, observed) {
  return Object.entries(expected).every(([key, count]) => observed.get(key) === count) && observed.size === Object.keys(expected).length;
}

async function requests(expected, message) {
  await until(message, () => matchesCounts(expected, apiRequests) && matchesCounts(expected, apiResponses));
  record(message);
}

const ready = `${has(selectors.apiStatus, 'Loaded synthetic API data.')} && document.querySelector(${quote(selectors.refresh)})?.disabled === false`;
const first = '2026-12-27';
const next = '2026-12-28';
const initialSearch = 'Synthetic Patient A';
const narrowSearch = 'Synthetic Patient B';
const narrowQuery = 'synthetic   patient b';
const failedSearch = 'Synthetic unavailable';
const scopedCounts = (search, selected, unavailable, firstCount, nextCount = 0) => Object.fromEntries([
  [searchKey(initialSearch), search], [searchKey(narrowQuery), selected], [searchKey(failedSearch), unavailable],
  [dateKey(first), firstCount], [dateKey(next), nextCount]
].filter(([, count]) => count > 0));
const agendaCounts = (patientCount, appointmentCount) => `${count(selectors.patient, patientCount)} && ${count(selectors.desktop, appointmentCount)} && ${count(selectors.mobile, appointmentCount)}`;
const scopedNames = (selector, shown, hidden) => `(() => {const rows=[...document.querySelectorAll(${quote(selector)})];return rows.filter(row=>row.textContent.includes('Patient details unavailable')).length===2 && rows.some(row=>row.textContent.includes(${quote(shown)})) && !rows.some(row=>row.textContent.includes(${quote(hidden)}));})()`;

async function verifyInitial(client) {
  await expect(client, 'Actual WASM workspace initialized', has('h1', 'Clinic API workspace'));
  await expect(client, 'Synthetic-only read-only disclosure', has('.workspace-header', 'not connected to a clinic'));
  await requests(scopedCounts(1, 0, 0, 1), 'Initial exact two read API responses');
  await expect(client, 'Initial API-backed registry and agendas', `${ready} && ${agendaCounts(1, 3)} && ${has(selectors.patient, 'Synthetic Patient A')}`);
  await expect(client, 'Initial status totals: 1/1/1/0', totals([1, 1, 1, 0]));
  await expect(client, 'Initial desktop names are confined to fetched A', scopedNames(selectors.desktop, initialSearch, narrowSearch));
  await expect(client, 'Initial mobile names are confined to fetched A', scopedNames(selectors.mobile, initialSearch, narrowSearch));
  await expect(client, 'Kathmandu 10:00 and first date', `${has('.agenda-list', '10:00')} && ${has('.agenda-date', '27 Dec 2026')}`);
}

async function submitSearch(client, value) {
  await fill(client, selectors.apiSearch, value);
  await click(client, selectors.refresh);
}

async function verifyPatientSummary(client) {
  await click(client, '.patient-summary-toggle');
  await expect(client, 'Patient selection reveals scoped summary', `${has('.patient-summary', initialSearch)} && ${has('.patient-summary', 'DEMO-001')}`);
  await expect(client, 'Patient selection is announced', "document.querySelector('.patient-summary-toggle').getAttribute('aria-pressed') === 'true'");
  await expect(client, 'Selected patient sees only own loaded day appointment', `${count('.patient-day-appointment', 1)} && ${has('.patient-day-appointment', '10:00 - 10:30')} && ${has('.patient-day-appointment', 'Chair 1 / Scheduled')}`);
  await fill(client, selectors.query, 'not-a-demo-match');
  await expect(client, 'Patient filter clears hidden selection', count('.patient-summary', 0));
  await fill(client, selectors.query, '');
  await expect(client, 'Restoring patient filter does not reselect', count('.patient-summary', 0));
  await expect(client, 'Filtering clears patient appointment detail', count('.patient-day-appointments', 0));
}

async function verifySlotDraft(client) {
  await click(client, '#v16-draft-review');
  await expect(client, 'Draft detects visible scheduled chair overlap', has('.slot-review-result', 'A chair-blocking appointment overlaps'));
  await control(client, '#v16-draft-chair', '3', 'change');
  await expect(client, 'Changing draft clears previous review', count('.slot-review-result', 0));
  await click(client, '#v16-draft-review');
  await expect(client, 'Draft without visible conflict never confirms booking', has('.slot-review-result', 'Availability is not confirmed; nothing was booked.'));
  await requests(scopedCounts(1, 0, 0, 1), 'Patient selection and draft issue no additional requests');
}

async function verifyMobileFilters(client) {
  await expect(client, 'Administrative chair totals derive from loaded snapshot', `${count('.chair-summary-card', 2)} && ${has('.chair-summary-card', '2 appointment(s)')}`);
  await control(client, '#jdc-v16-agenda-chair', '1', 'change');
  await expect(client, 'Mobile chair filter narrows only agenda', `${count(selectors.mobile, 2)} && ${count(selectors.desktop, 3)} && ${totals([1, 1, 1, 0])}`);
  await control(client, '#jdc-v16-agenda-status', 'cancelled', 'change');
  await expect(client, 'Combined mobile filter shows empty state', `${count(selectors.mobile, 0)} && ${has('.agenda-empty', 'No appointments match')}`);
  await click(client, '.agenda-reset');
  await expect(client, 'Mobile filter reset restores all appointments', count(selectors.mobile, 3));
  await requests(scopedCounts(1, 0, 0, 1), 'Mobile filtering and chair summaries issue no additional requests');
}

async function verifyOriginalDraft(client) {
  await expect(client, 'Only one scoped scheduled appointment is selectable', count('#v17-original-slot option', 2));
  await control(client, '#v17-original-slot', '0', 'change');
  await click(client, '#v17-reschedule-review');
  await expect(client, 'Original slot is not its own conflict', has('.reschedule-result', 'matches the original appointment'));
}

async function verifyProposedReschedule(client) {
  await control(client, '#v17-reschedule-time', '720', 'change');
  await expect(client, 'Reschedule edit clears outcome', count('.reschedule-result', 0));
  await click(client, '#v17-reschedule-review');
  await expect(client, 'Completed chair-blocking appointment conflicts', has('.reschedule-result', 'A different chair-blocking appointment overlaps'));
  await control(client, '#v17-reschedule-chair', '2', 'change');
  await click(client, '#v17-reschedule-review');
  await expect(client, 'Different clear slot is advisory and not changed', has('.reschedule-result', 'Availability is not confirmed; no change was made.'));
}

async function verifyRescheduleDraft(client) {
  await verifyOriginalDraft(client);
  await verifyProposedReschedule(client);
}

async function verifyMobileReview(client) {
  await click(client, '.agenda-review-toggle');
  await expect(client, 'Mobile selected appointment detail is scoped', `${has('.agenda-selected-detail', initialSearch)} && ${has('.agenda-selected-detail', 'Chair 1')}`);
  await control(client, '#jdc-v16-agenda-status', 'cancelled', 'change');
  await expect(client, 'Mobile filtered-out review clears', count('.agenda-selected-detail', 0));
  await click(client, '.agenda-reset');
  await expect(client, 'Reset never reopens mobile selected detail', count('.agenda-selected-detail', 0));
  await expect(client, 'Admin scheduled and completed chair-blocking time is separate', `${has('.summary-blocking-scheduled', 'Scheduled chair-blocking minutes: 30')} && ${has('.summary-blocking-completed', 'Completed chair-blocking minutes: 30')}`);
  await requests(scopedCounts(1, 0, 0, 1), 'V17 local reviews issue no additional requests');
}

async function verifyInactiveDraft(client) {
  await expect(client, 'Inactive scoped patient draft warning', has('.slot-patient-warning', 'Retrieve one active synthetic patient'));
  await click(client, '#v16-draft-review');
  await expect(client, 'Inactive patient cannot review a draft', has('.slot-review-result', 'One active synthetic patient is required'));
}

const requiredName = `${has(selectors.apiStatus, 'Enter an exact synthetic patient name to retrieve data.')} && ${count(selectors.apiError, 0)}`;
const hiddenSnapshot = `${agendaCounts(0, 0)} && ${count(selectors.totals, 0)} && ${count('.slot-preview', 0)} && ${count('.reschedule-preview', 0)} && ${count('.lifecycle-preview', 0)}`;

async function verifyRequiredNameAttempt(client, value, label) {
  await submitSearch(client, value);
  await expect(client, `${label} retrieval announces required name rather than an outage`, requiredName);
  await expect(client, `${label} retrieval hides all prior clinic/mobile rows, totals and reviews`, hiddenSnapshot);
  await requests(scopedCounts(1, 0, 0, 1), `${label} retrieval issues no API request`);
}

async function verifyRequiredName(client) {
  await verifyPendingNarrowedPatient(client);
  await verifyRequiredNameAttempt(client, '', 'Blank');
  await verifyRequiredNameAttempt(client, '   ', 'Whitespace-only');
  await control(client, selectors.day, 'next', 'change');
  await expect(client, 'Date change without a name remains explicitly invalid', `${requiredName} && ${hiddenSnapshot}`);
  await control(client, selectors.day, 'first', 'change');
  await expect(client, 'Date reset without a name preserves invalid lookup state', `${requiredName} && ${hiddenSnapshot}`);
  await requests(scopedCounts(1, 0, 0, 1), 'Date changes with no name issue no API request');
}

async function verifyPendingNarrowedPatient(client) {
  await fill(client, selectors.apiSearch, narrowQuery);
  await expect(client, 'Unsubmitted search hides preceding clinic and mobile snapshot', `${agendaCounts(0, 0)} && ${count(selectors.totals, 0)} && ${has(selectors.apiStatus, 'Pending lookup.')}`);
  await expect(client, 'Unsubmitted search hides all advisory controls', `${count('.slot-preview', 0)} && ${count('.reschedule-preview', 0)} && ${count('.lifecycle-preview', 0)}`);
  await requests(scopedCounts(1, 0, 0, 1), 'Unsubmitted search performs no API request');
}

async function verifyNarrowedPatient(client) {
  await fill(client, selectors.apiSearch, narrowQuery);
  await expect(client, 'Correcting the required name restores pending lookup before submission', `${has(selectors.apiStatus, 'Pending lookup.')} && ${count(selectors.apiError, 0)} && ${hiddenSnapshot}`);
  await click(client, selectors.refresh);
  await requests(scopedCounts(1, 1, 0, 2), 'Submitted name search issues only expected GETs');
  await expect(client, 'Normalized API search narrows registry to B', `${ready} && ${agendaCounts(1, 3)} && ${has(selectors.patient, 'Synthetic Patient B')}`);
  await expect(client, 'Desktop/mobile names never exceed fetched scope', `${scopedNames(selectors.desktop, narrowSearch, initialSearch)} && ${scopedNames(selectors.mobile, narrowSearch, initialSearch)}`);
  await click(client, '.patient-summary-toggle');
  await expect(client, 'Narrowed patient scope includes only own completed slot', `${count('.patient-day-appointment', 1)} && ${has('.patient-day-appointment', '12:00 - 12:30')} && ${has('.patient-day-appointment', 'Chair 1 / Completed')}`);
  await verifyInactiveDraft(client);
  await expect(client, 'V18 inactive patient cannot review status', count('#v18-lifecycle-slot', 0));
  await expect(client, 'V20 inactive or unscoped appointment has no desktop handoff', count('.appointment-review-link', 0));
  await expect(client, 'Inactive patient has no reschedule selector', `${count('#v17-original-slot', 0)} && ${has('.reschedule-empty', 'No eligible scheduled')}`);
}

async function verifyRestoredPatient(client) {
  await submitSearch(client, initialSearch);
  await requests(scopedCounts(2, 1, 0, 3), 'Reset issues only expected GETs');
  await expect(client, 'API search reset restores rows and labels', `${ready} && ${agendaCounts(1, 3)} && ${scopedNames(selectors.desktop, initialSearch, narrowSearch)} && ${scopedNames(selectors.mobile, initialSearch, narrowSearch)}`);
}

async function verifyApiSearch(client) {
  await verifyRequiredName(client);
  await verifyNarrowedPatient(client);
  await verifyRestoredPatient(client);
}

async function verifyLocalRegistry(client) {
  await fill(client, selectors.query, 'DEMO-001');
  await expect(client, 'Registry local clinic-number filter selects A', `${count(selectors.patient, 1)} && ${has(selectors.patient, 'Synthetic Patient A')}`);
  await fill(client, selectors.query, 'not-a-demo-match');
  await expect(client, 'Registry no-match state', `${count(selectors.patient, 0)} && ${has('.registry-empty', 'No patients match')}`);
  await fill(client, selectors.query, '');
  await expect(client, 'Registry local filter resets', count(selectors.patient, 1));
  await requests(scopedCounts(2, 1, 0, 3), 'Local registry filters issue no additional requests');
}

async function verifyStatus(client) {
  await control(client, selectors.status, 'cancelled', 'change');
  await expect(client, 'Desktop cancelled status filters one row', `${count(selectors.desktop, 1)} && ${has(selectors.desktop, 'Cancelled')}`);
  await expect(client, 'Desktop filter does not alter shared date totals or mobile agenda', `${count(selectors.mobile, 3)} && ${totals([1, 1, 1, 0])}`);
  await control(client, selectors.status, 'no_show', 'change');
  await expect(client, 'Desktop no-match status', `${count(selectors.desktop, 0)} && ${has('.appointment-empty', 'No appointments match')}`);
  await control(client, selectors.status, '', 'change');
  await expect(client, 'Desktop status reset', count(selectors.desktop, 3));
  await requests(scopedCounts(2, 1, 0, 3), 'Local appointment status filters issue no additional requests');
}

async function prepareLifecycleDayChange(client) {
  await control(client, '#v18-lifecycle-slot', '0', 'change');
  await click(client, '#v18-lifecycle-review');
  await expect(client, 'V18 lifecycle result exists before date switch', count('.lifecycle-result', 1));
}
async function primeV20DateFilters(client) {
  await control(client, '#jdc-v19-worklist-chair', '1', 'change');
  await control(client, '#jdc-v20-worklist-time', 'am', 'change');
  await click(client, '#jdc-v20-agenda-patient-only');
}
async function prepareDayChange(client) {
  await click(client, '#v16-draft-review');
  await expect(client, 'Draft result exists before date change', count('.slot-review-result', 1));
  await control(client, '#jdc-v16-agenda-chair', '2', 'change');
  await expect(client, 'Mobile chair filter is active before date change', count(selectors.mobile, 1));
  await control(client, '#v17-original-slot', '0', 'change');
  await click(client, '#v17-reschedule-review');
  await expect(client, 'Reschedule result exists before date switch', count('.reschedule-result', 1));
  await prepareLifecycleDayChange(client);
  await primeV20DateFilters(client);
  await control(client, selectors.day, 'next', 'change');
}

async function verifyNextDaySnapshot(client) {
  await requests(scopedCounts(3, 1, 0, 3, 1), 'Date change issues only expected GETs');
  await expect(client, 'Next day updates summary to 1/0/0/0', `${ready} && ${totals([1, 0, 0, 0])}`);
  await expect(client, 'Next day updates desktop date and chair', `${count(selectors.desktop, 1)} && ${has(selectors.desktop, 'Chair 3')}`);
  await expect(client, 'Next day updates mobile date and chair', `${count(selectors.mobile, 1)} && ${has(selectors.mobile, 'Chair 3')} && ${has('.agenda-date', '28 Dec 2026')}`);
  await expect(client, 'New date resets mobile chair selection', "document.querySelector('#jdc-v16-agenda-chair').value === ''");
  await expect(client, 'Date change resets draft and chair summary', `${count('.slot-review-result', 0)} && ${count('.chair-summary-card', 1)} && ${has('.chair-summary-card', 'Chair 3')}`);
  await expect(client, 'Next day resets reschedule selection and result', `${count('.reschedule-result', 0)} && document.querySelector('#v17-original-slot').value === '-1'`);
  await expect(client, 'V18 date change resets lifecycle and worklist', `${count('.lifecycle-result', 0)} && document.querySelector('#v18-lifecycle-slot')?.value === '-1' && ${has('.scheduled-worklist-slot', 'Chair 3')}`);
  await expect(client, 'Next day chair-blocking minutes use new snapshot', `${has('.summary-blocking-scheduled', 'Scheduled chair-blocking minutes: 30')} && ${has('.summary-blocking-completed', 'Completed chair-blocking minutes: 0')}`);
}

async function verifyDayRefresh(client) {
  await click(client, selectors.refresh);
  await requests(scopedCounts(4, 1, 0, 3, 2), 'Explicit refresh issues only expected GETs');
  await expect(client, 'Refresh preserves next-day data', `${ready} && ${agendaCounts(1, 1)} && ${totals([1, 0, 0, 0])}`);
}

async function verifyNextDay(client) {
  await prepareDayChange(client);
  await verifyNextDaySnapshot(client);
  await expect(client, 'V19 admin chair filter resets with new date', "document.querySelector('#jdc-v19-worklist-chair')?.value === ''");
  await expect(client, 'V20 new day clears worklist time and mobile patient scope', "document.querySelector('#jdc-v20-worklist-time')?.value === '' && document.querySelector('#jdc-v20-agenda-patient-only')?.checked === false");
  await verifyDayRefresh(client);
}

async function verifyResetDay(client) {
  await control(client, selectors.day, 'first', 'change');
  await requests(scopedCounts(5, 1, 0, 4, 2), 'Date reset issues only expected GETs');
  await expect(client, 'Date reset restores both agendas and totals', `${ready} && ${agendaCounts(1, 3)} && ${totals([1, 1, 1, 0])}`);
}

async function prepareV19LifecycleFailure(client) {
  await control(client, '#v18-lifecycle-slot', '0', 'change');
  await click(client, '#v18-lifecycle-review');
  await expect(client, 'V19 lifecycle review exists before failed retrieval', count('.lifecycle-result', 1));
}
async function primeHandoffFailure(client) {
  await click(client, '.appointment-review-link');
  await expect(client, 'V20 linked source exists before fixture failure', "document.querySelector('.appointment-review-link')?.getAttribute('aria-pressed') === 'true' && document.querySelector('#v17-original-slot').disabled");
}
async function prepareFixtureFailure(client) {
  await click(client, '.patient-summary-toggle');
  await click(client, '#v16-draft-review');
  await expect(client, 'Scoped summary exists before API failure', count('.patient-summary', 1));
  await expect(client, 'Draft result exists before API failure', count('.slot-review-result', 1));
  await control(client, '#v17-original-slot', '0', 'change');
  await click(client, '#v17-reschedule-review');
  await click(client, '.agenda-review-toggle');
  await expect(client, 'V17 local reviews exist before failure', `${count('.reschedule-result', 1)} && ${count('.agenda-selected-detail', 1)}`);
  await prepareV19LifecycleFailure(client);
  await primeHandoffFailure(client);
}

async function verifyFixtureFailureClears(client) {
  await submitSearch(client, failedSearch);
  await requests(scopedCounts(5, 1, 1, 5, 2), failureLabel);
  await expect(client, 'API error is safe and explicit', has(selectors.apiError, 'Synthetic API data unavailable. Try again.'));
  await expect(client, 'API error clears all previous rows and totals', `${agendaCounts(0, 0)} && ${count(selectors.totals, 0)}`);
  await expect(client, 'Failure clears draft, chair totals and patient summary', `${count('.slot-preview', 0)} && ${count('.chair-summary-card', 0)} && ${count('.patient-summary', 0)}`);
  await expect(client, 'Failure clears V17 local review and admin time', `${count('.reschedule-preview', 0)} && ${count('.agenda-selected-detail', 0)} && ${count('.summary-blocking-scheduled', 0)}`);
  await expect(client, 'V19 failure removes lifecycle and worklist controls', `${count('.lifecycle-preview', 0)} && ${count('#jdc-v19-worklist-chair', 0)}`);
  await expect(client, 'V20 unavailable snapshot removes linked source and patient filter', `${count('.appointment-review-link', 0)} && ${count('#jdc-v20-agenda-patient-only', 0)}`);
}

async function verifyFixtureRecovery(client) {
  await submitSearch(client, initialSearch);
  await requests(scopedCounts(6, 1, 1, 6, 2), 'Recovery issues only expected GETs');
  await expect(client, 'Recovery never restores V17 review results', `${count('.reschedule-result', 0)} && ${count('.agenda-selected-detail', 0)}`);
  await expect(client, 'V19 recovery starts with no stale lifecycle review', `${count('.lifecycle-result', 0)} && document.querySelector('#v18-lifecycle-slot')?.value === '-1'`);
  await expect(client, 'V20 fresh recovery does not restore prior handoff', "document.querySelector('.appointment-review-link')?.getAttribute('aria-pressed') === 'false' && document.querySelector('#v17-original-slot')?.value === '-1' && !document.querySelector('#v17-original-slot').disabled");
  await expect(client, 'Recovery does not restore stale draft or selected summary', `${count('.slot-review-result', 0)} && ${count('.patient-summary', 0)}`);
  await expect(client, 'Explicit recovery restores fresh data', `${ready} && ${agendaCounts(1, 3)} && ${totals([1, 1, 1, 0])} && ${count(selectors.apiError, 0)}`);
}

async function verifyFailure(client) {
  await prepareFixtureFailure(client);
  await verifyFixtureFailureClears(client);
  await verifyFixtureRecovery(client);
}

async function viewport(client, width) {
  await client.send('Emulation.setDeviceMetricsOverride', { width, height: 844, deviceScaleFactor: 1, mobile: true });
  await expect(client, `${width}px CSS isolation active`, `getComputedStyle(document.querySelector('.workspace-grid')).display === 'grid' && getComputedStyle(document.querySelector('.agenda-list')).display === 'grid'`);
  await expect(client, `${width}px actual viewport and no horizontal overflow`, `innerWidth === ${width} && document.documentElement.scrollWidth <= document.documentElement.clientWidth`);
}

async function verifyBoundaries(client) {
  await expect(client, 'No service-worker registration or controller', `(async () => !!navigator.serviceWorker && !navigator.serviceWorker.controller && (await navigator.serviceWorker.getRegistrations()).length === 0)()`);
  await expect(client, 'No localStorage, sessionStorage or script-visible cookies', "localStorage.length === 0 && sessionStorage.length === 0 && document.cookie === ''");
  await requests(scopedCounts(6, 1, 1, 6, 2), 'Exactly 16 permitted fixture GETs and responses with expected no-cache policy');
  if (blocked.length) throw new Error(`Blocked external, unrelated API or write requests: ${blocked.join(' | ')}`);
  if (errors.length) throw new Error(`Browser boundary or runtime errors: ${errors.join(' | ')}`);
  record('No external, unrelated API or write requests; no fixture credential headers');
  record('No browser runtime errors observed');
}

async function verifyFocusedPatient(client) {
  await click(client, '.patient-summary-toggle');
  await expect(client, 'V18 selected patient filter defaults to all rows', `${count(selectors.desktop, 3)} && document.querySelector('#jdc-v18-patient-only')?.checked === false`);
  await click(client, '#jdc-v18-patient-only');
  await expect(client, 'V18 desktop scopes to selected patient only', `${count(selectors.desktop, 1)} && ${has(selectors.desktop, initialSearch)} && ${count(selectors.mobile, 3)} && ${totals([1, 1, 1, 0])}`);
  await fill(client, selectors.query, 'not-a-demo-match');
  await expect(client, 'V18 hidden patient clears scoped filter', `${count('#jdc-v18-patient-only', 0)} && ${count(selectors.desktop, 3)}`);
  await fill(client, selectors.query, '');
}

async function verifyLifecycle(client) {
  await expect(client, 'V18 lifecycle has one eligible synthetic appointment', count('#v18-lifecycle-slot option', 2));
  await control(client, '#v18-lifecycle-slot', '0', 'change');
  await control(client, '#v18-lifecycle-target', 'completed', 'change');
  await click(client, '#v18-lifecycle-review');
  await expect(client, 'V18 early completed status rejected', has('.lifecycle-result', 'before the scheduled start'));
  await control(client, '#v18-lifecycle-scenario', 'at-start', 'change');
  await expect(client, 'V18 scenario change clears review', count('.lifecycle-result', 0));
  await click(client, '#v18-lifecycle-review');
  await expect(client, 'V18 eligible status review is advisory only', `${has('.lifecycle-result', 'hypothetical scenario matches')} && ${has('.lifecycle-result', 'no status was changed')} && ${totals([1, 1, 1, 0])} && ${has(selectors.desktop, 'Scheduled')}`);
}

async function verifyMobileNavigation(client) {
  await click(client, '.agenda-review-toggle');
  await expect(client, 'V18 first mobile slot and previous boundary', `${has('.agenda-review-position', 'Slot 1 of 3')} && document.querySelector('.agenda-review-previous').disabled`);
  await click(client, '.agenda-review-next');
  await expect(client, 'V18 next slot retains restricted patient label', `${has('.agenda-review-position', 'Slot 2 of 3')} && ${has('.agenda-selected-detail', 'Patient details unavailable')}`);
  await click(client, '.agenda-review-previous');
  await expect(client, 'V18 previous slot returns to scoped patient', `${has('.agenda-review-position', 'Slot 1 of 3')} && ${has('.agenda-selected-detail', initialSearch)}`);
  await click(client, '.agenda-reset');
  await expect(client, 'V18 reset clears mobile navigation', count('.agenda-review-position', 0));
}

async function verifyV18Initial(client) {
  await verifyFocusedPatient(client);
  await verifyLifecycle(client);
  await verifyMobileNavigation(client);
  await expect(client, 'V18 admin worklist is scheduled-only', `${count('.scheduled-worklist-slot', 1)} && ${has('.scheduled-worklist-slot', 'Chair 1')} && ${has('.scheduled-worklist-slot', '10:00')}`);
  await requests(scopedCounts(1, 0, 0, 1), 'V18 connected local workflows issue no additional requests');
}
async function verifyJourneyContinuity(client) {
  await expect(client, 'V19 existing advisory reviews survive local patient selection changes', `${count('.slot-review-result', 1)} && ${count('.reschedule-result', 1)} && ${count('.lifecycle-result', 1)}`);
  await click(client, '.agenda-review-toggle');
  await click(client, '.patient-summary-toggle');
  await expect(client, 'V19 selecting patient preserves unrelated review context', `${count('.slot-review-result', 1)} && ${count('.reschedule-result', 1)} && ${count('.lifecycle-result', 1)} && ${has('.agenda-selected-detail', initialSearch)}`);
  await click(client, '.patient-summary-toggle');
  await expect(client, 'V19 deselecting patient keeps same-snapshot reviews', `${count('.reschedule-result', 1)} && ${count('.lifecycle-result', 1)} && document.querySelector('#v17-original-slot').value === '0' && document.querySelector('#v18-lifecycle-slot').value === '0'`);
}

async function activateButton(client) {
  const fields = { key: ' ', code: 'Space', windowsVirtualKeyCode: 32, nativeVirtualKeyCode: 32 };
  await client.send('Input.dispatchKeyEvent', { type: 'keyDown', text: ' ', unmodifiedText: ' ', ...fields });
  await client.send('Input.dispatchKeyEvent', { type: 'keyUp', ...fields });
}

async function pressActive(client, selector) {
  const focused = await evaluate(client, `(() => {const button=document.querySelector(${quote(selector)});if(!button || button.disabled)return false;button.focus();return document.activeElement===button;})()`);
  if (!focused) throw new Error('Review navigation button could not receive focus');
  await activateButton(client);
}

async function verifyKeyboardNavigation(client) {
  await pressActive(client, '.agenda-review-next');
  await expect(client, 'V19 native Space activates next appointment', has('.agenda-review-position', 'Slot 2 of 3'));
  await expect(client, 'V19 keyboard next moves focus to equivalent enabled control', `${has('.agenda-review-position', 'Slot 2 of 3')} && document.activeElement.matches('.agenda-review-next')`);
  await activateButton(client);
  await expect(client, 'V19 last slot has safe focus fallback', `${has('.agenda-review-position', 'Slot 3 of 3')} && document.activeElement.matches('.agenda-selected-detail') && document.querySelector('.agenda-review-next').disabled`);
  await pressActive(client, '.agenda-review-previous');
  await expect(client, 'V19 keyboard previous returns focus to equivalent button', `${has('.agenda-review-position', 'Slot 2 of 3')} && document.activeElement.matches('.agenda-review-previous')`);
  await activateButton(client);
  await expect(client, 'V19 first slot has safe focus fallback', `${has('.agenda-review-position', 'Slot 1 of 3')} && document.activeElement.matches('.agenda-selected-detail') && document.querySelector('.agenda-review-previous').disabled`);
  await click(client, '.agenda-reset');
}

async function verifyAdminWorklistFilter(client) {
  await control(client, '#jdc-v19-worklist-chair', '2', 'change');
  await expect(client, 'V19 admin chair filter has explicit empty state', `${count('.scheduled-worklist-slot', 0)} && ${count('.scheduled-worklist-empty', 1)} && ${totals([1, 1, 1, 0])}`);
  await click(client, '.scheduled-worklist-reset');
  await expect(client, 'V19 admin reset restores scheduled worklist', `${count('.scheduled-worklist-slot', 1)} && ${has('.scheduled-worklist-slot', 'Chair 1')} && ${count(selectors.desktop, 3)}`);
}
async function verifyV19Initial(client) {
  await verifyJourneyContinuity(client);
  await verifyKeyboardNavigation(client);
  await verifyAdminWorklistFilter(client);
  await requests(scopedCounts(1, 0, 0, 1), 'V19 review continuity and keyboard navigation issue no added requests');
}
async function verifyLinkedAppointment(client) {
  await expect(client, 'V20 only eligible scoped appointment has handoff control', count('.appointment-review-link', 1));
  await click(client, '.appointment-review-link');
  await expect(client, 'V20 desktop handoff preselects both local review forms', "document.querySelector('#v17-original-slot').value === '0' && document.querySelector('#v18-lifecycle-slot').value === '0'");
  await expect(client, 'V20 linked original slot controls cannot diverge', "document.querySelector('#v17-original-slot').disabled && document.querySelector('#v18-lifecycle-slot').disabled && document.querySelector('.appointment-review-link').getAttribute('aria-pressed') === 'true'");
  await expect(client, 'V20 handoff invalidates previous advisory outcomes', `${count('.reschedule-result', 0)} && ${count('.lifecycle-result', 0)}`);
  await verifyLinkedOutcomes(client);
}

async function verifyLinkedOutcomes(client) {
  await click(client, '#v17-reschedule-review');
  await expect(client, 'V20 linked reschedule result has rendered before next interaction', has('.reschedule-result', 'Availability is not confirmed; no change was made.'));
  await control(client, '#v18-lifecycle-target', 'cancelled', 'change');
  await control(client, '#v18-lifecycle-scenario', 'before', 'change');
  await click(client, '#v18-lifecycle-review');
  await expect(client, 'V20 linked lifecycle rule has been reviewed', has('.lifecycle-result', 'hypothetical scenario matches'));
  await expect(client, 'V20 linked reviews remain advisory and unchanged', `${has('.reschedule-result', 'Availability is not confirmed; no change was made.')} && ${has('.lifecycle-result', 'no status was changed')} && ${totals([1, 1, 1, 0])}`);
}

async function verifyLinkedClear(client) {
  await click(client, '.appointment-review-link');
  await expect(client, 'V20 explicit unlink clears both linked reviews', `${count('.reschedule-result', 0)} && ${count('.lifecycle-result', 0)} && document.querySelector('#v17-original-slot').value === '-1' && document.querySelector('#v18-lifecycle-slot').value === '-1' && !document.querySelector('#v17-original-slot').disabled && !document.querySelector('#v18-lifecycle-slot').disabled`);
  await click(client, '.appointment-review-link');
  await expect(client, 'V20 second handoff established before hiding it', "document.querySelector('.appointment-review-link')?.getAttribute('aria-pressed') === 'true'");
  await control(client, selectors.status, 'cancelled', 'change');
  await expect(client, 'V20 hidden linked row clears both linked selections', `${count('.appointment-review-link', 0)} && document.querySelector('#v17-original-slot').value === '-1' && document.querySelector('#v18-lifecycle-slot').value === '-1'`);
  await control(client, selectors.status, '', 'change');
  await expect(client, 'V20 returning to all statuses does not relink', `${count('.appointment-review-link', 1)} && document.querySelector('#v17-original-slot').value === '-1'`);
}

async function verifyMobilePatientFilter(client) {
  await expect(client, 'V20 mobile retrieved patient filter defaults to all rows', `${count(selectors.mobile, 3)} && document.querySelector('#jdc-v20-agenda-patient-only')?.checked === false`);
  await click(client, '.agenda-review-toggle');
  await click(client, '#jdc-v20-agenda-patient-only');
  await expect(client, 'V20 mobile opt-in scopes rows and clears old selection', `${count(selectors.mobile, 1)} && ${has(selectors.mobile, initialSearch)} && ${count('.agenda-selected-detail', 0)} && ${has('.agenda-filter-count', '1 of 3 appointments shown.')}`);
  await control(client, '#jdc-v16-agenda-chair', '2', 'change');
  await expect(client, 'V20 mobile patient and chair compose without changing desktop totals', `${count(selectors.mobile, 0)} && ${count(selectors.desktop, 3)} && ${totals([1, 1, 1, 0])}`);
  await click(client, '.agenda-reset');
  await expect(client, 'V20 mobile reset restores unscoped agenda', `${count(selectors.mobile, 3)} && document.querySelector('#jdc-v20-agenda-patient-only')?.checked === false`);
}
async function verifyAdminTimeBand(client) {
  await control(client, '#jdc-v20-worklist-time', 'pm', 'change');
  await expect(client, 'V20 afternoon worklist empty for fixture morning appointment', `${count('.scheduled-worklist-slot', 0)} && ${count('.scheduled-worklist-empty', 1)} && ${totals([1, 1, 1, 0])}`);
  await control(client, '#jdc-v20-worklist-time', 'am', 'change');
  await expect(client, 'V20 Kathmandu morning worklist contains scheduled slot', `${count('.scheduled-worklist-slot', 1)} && ${has('.scheduled-worklist-slot', '10:00')}`);
  await control(client, '#jdc-v19-worklist-chair', '2', 'change');
  await expect(client, 'V20 time and chair filters compose', count('.scheduled-worklist-slot', 0));
  await click(client, '.scheduled-worklist-reset');
  await expect(client, 'V20 worklist reset clears both filters', `${count('.scheduled-worklist-slot', 1)} && document.querySelector('#jdc-v20-worklist-time').value === '' && document.querySelector('#jdc-v19-worklist-chair').value === ''`);
}
async function verifyV20Initial(client) {
  await verifyLinkedAppointment(client);
  await verifyLinkedClear(client);
  await verifyMobilePatientFilter(client);
  await verifyAdminTimeBand(client);
  await requests(scopedCounts(1, 0, 0, 1), 'V20 desktop handoff stays within loaded fixture data');
}
async function verifyV21ClinicHandoff(client) {
  await click(client, '.patient-summary-toggle');
  await expect(client, 'V21 selected patient exposes explicit booking handoff', count('#jdc-v21-booking-handoff', 1));
  await pressActive(client, '#jdc-v21-booking-handoff');
  await expect(client, 'V21 booking handoff scopes advisory draft', `${has('#jdc-v21-booking-context', 'Linked from patient registry: Synthetic Patient A. Draft only.')} && ${count('.slot-review-result', 0)}`);
  await click(client, '#v16-draft-review');
  await expect(client, 'V21 linked booking remains advisory', `${has('.slot-review-result', 'Nothing was booked.')} || ${has('.slot-review-result', 'nothing was booked.')}`);
  await click(client, '.patient-summary-toggle');
  await expect(client, 'V21 clearing registry focus removes linked booking context and result', `${count('#jdc-v21-booking-context', 0)} && ${count('.slot-review-result', 0)} && ${count('#jdc-v21-booking-handoff', 0)}`);
}

async function verifyV21MobileHandoff(client) {
  await control(client, selectors.status, 'cancelled', 'change');
  await click(client, '.agenda-review-toggle');
  await expect(client, 'V21 eligible selected mobile slot offers explicit handoff', count('#jdc-v21-mobile-handoff', 1));
  await pressActive(client, '#jdc-v21-mobile-handoff');
  await expect(client, 'V21 mobile handoff reveals desktop selection and links both reviews', "document.querySelector('.appointment-review-link')?.getAttribute('aria-pressed') === 'true' && document.querySelector('#v17-original-slot').disabled && document.querySelector('#v18-lifecycle-slot').disabled");
  await expect(client, 'V21 mobile handoff is explicitly pressed', "document.querySelector('#jdc-v21-mobile-handoff')?.getAttribute('aria-pressed') === 'true'");
  await verifyV21Comparison(client);
  await verifyV21MobileFilterContinuity(client);
  await verifyV21Responsive(client);
  await clearV21Handoffs(client);
}

async function clearV21Handoffs(client) {
  await pressActive(client, '#jdc-v21-mobile-handoff');
  await expect(client, 'V21 mobile unlink clears both shared reviews', "document.querySelector('#v17-original-slot').value === '-1' && document.querySelector('#v18-lifecycle-slot').value === '-1' && !document.querySelector('#v17-original-slot').disabled");
  await expect(client, 'V21 mobile unlink removes shared link notice and comparison', `${count('.agenda-handoff-status', 0)} && ${count('#jdc-v21-reschedule-comparison', 0)}`);
  await pressActive(client, '#jdc-v21-booking-handoff');
  await expect(client, 'V21 keyboard unlink clears booking context at 320px', `${count('#jdc-v21-booking-context', 0)} && ${count('.slot-review-result', 0)}`);
  await click(client, '.patient-summary-toggle');
  await click(client, '.agenda-reset');
  await client.send('Emulation.clearDeviceMetricsOverride');
}

async function verifyV21Comparison(client) {
  await control(client, '#v17-reschedule-chair', '1', 'change');
  await control(client, '#v17-reschedule-time', '600', 'change');
  await click(client, '#v17-reschedule-review');
  await expect(client, 'V21 unchanged reschedule compares original and proposed', `${has('#jdc-v21-original-slot', 'Chair 1, 10:00 - 10:30')} && ${has('#jdc-v21-proposed-slot', 'Chair 1, 10:00 - 10:30')} && ${has('#jdc-v21-slot-change', 'match the original')}`);
  await control(client, '#v17-reschedule-chair', '3', 'change');
  await expect(client, 'V21 changed input invalidates prior comparison', count('#jdc-v21-reschedule-comparison', 0));
  await click(client, '#v17-reschedule-review');
  await expect(client, 'V21 changed reschedule compares proposed chair without confirming change', `${has('#jdc-v21-proposed-slot', 'Chair 3, 10:00 - 10:30')} && ${has('#jdc-v21-slot-change', 'differs from the original')} && ${has('.reschedule-result', 'Availability is not confirmed; no change was made.')}`);
}

async function verifyV21MobileFilterContinuity(client) {
  await control(client, '#jdc-v16-agenda-status', 'cancelled', 'change');
  await expect(client, 'V21 mobile filter hides linked slot but retains shared review status', `${count('.agenda-selected-detail', 0)} && ${count('#jdc-v21-mobile-handoff', 0)} && ${has('.agenda-handoff-status', 'A slot is linked to both advisory reviews.')} && document.querySelector('#v17-original-slot').disabled && document.querySelector('#v18-lifecycle-slot').disabled && ${count('#jdc-v21-reschedule-comparison', 1)}`);
  await pressActive(client, '.agenda-review-toggle');
  await expect(client, 'V21 selected cancelled mobile slot cannot link or replace shared review', `${has('.agenda-selected-detail', 'Status: Cancelled')} && ${count('#jdc-v21-mobile-handoff', 0)} && ${count('.agenda-handoff-status', 1)} && document.querySelector('#v17-original-slot').value === '0'`);
  await click(client, '.agenda-reset');
  await expect(client, 'V21 filter reset retains shared link but not old mobile selection', `${count(selectors.mobile, 3)} && ${count('.agenda-handoff-status', 1)} && ${count('.agenda-selected-detail', 0)}`);
  await pressActive(client, '.agenda-review-toggle');
  await expect(client, 'V21 restored eligible mobile slot reflects existing shared link', "document.querySelector('#jdc-v21-mobile-handoff')?.getAttribute('aria-pressed') === 'true'");
}

async function verifyV21Responsive(client) {
  await click(client, '.patient-summary-toggle');
  await expect(client, 'V21 registry focus offers booking handoff while mobile review is linked', count('#jdc-v21-booking-handoff', 1));
  await pressActive(client, '#jdc-v21-booking-handoff');
  await expect(client, 'V21 clinic and mobile context links coexist', `${count('#jdc-v21-booking-context', 1)} && ${count('.agenda-handoff-status', 1)} && ${count('#jdc-v21-reschedule-comparison', 1)}`);
  await pressActive(client, '#v16-draft-review');
  await expect(client, 'V21 both linked advisory outcomes are visible', `${count('.slot-review-result', 1)} && ${count('#jdc-v21-reschedule-comparison', 1)}`);
  await verifyV21Viewport(client, 390);
  await verifyV21Viewport(client, 320);
}

async function verifyV21Viewport(client, width) {
  const targets = ['#jdc-v21-booking-handoff', '#jdc-v21-booking-context', '#jdc-v21-mobile-handoff', '.agenda-handoff-status', '#jdc-v21-reschedule-comparison'];
  const fits = `(${quote(targets)}).every(selector => {const e=document.querySelector(selector);const r=e?.getBoundingClientRect();return r&&r.width>0&&r.left>=-1&&r.right<=innerWidth+1&&e.scrollWidth<=e.clientWidth+1;})`;
  await client.send('Emulation.setDeviceMetricsOverride', { width, height: 844, deviceScaleFactor: 1, mobile: true });
  await expect(client, `V21 ${width}px active handoffs and comparison fit without horizontal overflow`, `innerWidth===${width} && document.documentElement.scrollWidth<=document.documentElement.clientWidth && ${fits}`);
  await expect(client, `V21 ${width}px both active handoff controls are at least 44px tall`, "document.querySelector('#jdc-v21-booking-handoff').getBoundingClientRect().height>=44 && document.querySelector('#jdc-v21-mobile-handoff').getBoundingClientRect().height>=44");
}

async function verifyV21Initial(client) {
  await verifyV21ClinicHandoff(client);
  await verifyV21MobileHandoff(client);
  await requests(scopedCounts(1, 0, 0, 1), 'V21 handoffs and comparison issue no additional requests');
}

async function verifyFasttrackCatalogue(client) {
  await expect(client, 'FASTTRACK catalogue lists all three fictional treatments', `${count('.catalogue-treatment', 3)} && ${has('#jdc-v21-treatment-catalogue', 'Demo examination')} && ${has('#jdc-v21-treatment-catalogue', 'Inactive')}`);
  await expect(client, 'FASTTRACK catalogue displays decimal NPR fees and durations', `${has('#jdc-v21-treatment-catalogue', '650.25')} && ${has('#jdc-v21-treatment-catalogue', '1,250.50')} && ${has('#jdc-v21-treatment-catalogue', '45')}`);
  await pressActive(client, '#jdc-v21-catalogue-active-only');
  await expect(client, 'FASTTRACK active-only catalogue excludes archived treatment', `${count('.catalogue-treatment', 2)} && !${has('#jdc-v21-treatment-catalogue', 'Demo archived treatment')}`);
  await pressActive(client, '#jdc-v21-catalogue-active-only');
  await expect(client, 'FASTTRACK catalogue restores historical fictional treatment', count('.catalogue-treatment', 3));
}

async function verifyRegistryReviewHandoff(client) {
  await control(client, selectors.status, 'cancelled', 'change');
  await pressActive(client, '.patient-summary-toggle');
  await expect(client, 'FASTTRACK P03 selected patient offers exactly one eligible registry review', `${count('.registry-review-toggle', 1)} && ${has('.registry-review-toggle', 'Use registry slot in both reviews')}`);
  await pressActive(client, '.registry-review-toggle');
  await expect(client, 'FASTTRACK P03 registry handoff reveals desktop and both advisory reviews', "document.querySelector('.registry-review-toggle').getAttribute('aria-pressed')==='true' && document.querySelector('.appointment-review-link').getAttribute('aria-pressed')==='true' && document.querySelector('#v17-original-slot').disabled && document.querySelector('#v18-lifecycle-slot').disabled");
  await verifyGlobalMobileClear(client);
  await pressActive(client, '.patient-summary-toggle');
  await expect(client, 'FASTTRACK P03 closed registry summary hides review action', count('.registry-review-toggle', 0));
}

async function verifyGlobalMobileClear(client) {
  await control(client, '#jdc-v16-agenda-status', 'cancelled', 'change');
  await expect(client, 'FASTTRACK P03 hidden mobile shared link still has clear action', `${count('#jdc-v21-mobile-handoff', 0)} && ${count('#jdc-fasttrack-clear-shared-review', 1)} && ${has('#jdc-fasttrack-clear-shared-review', 'Clear linked advisory reviews')}`);
  await client.send('Emulation.setDeviceMetricsOverride', { width: 320, height: 844, deviceScaleFactor: 1, mobile: true });
  await expect(client, 'FASTTRACK P03 mobile global clear fits at 320px and is reachable', "innerWidth===320 && document.documentElement.scrollWidth<=document.documentElement.clientWidth && document.querySelector('#jdc-fasttrack-clear-shared-review').getBoundingClientRect().height>=44");
  await pressActive(client, '#jdc-fasttrack-clear-shared-review');
  await expect(client, 'FASTTRACK P03 global unlink clears registry and both shared reviews', "document.querySelector('.registry-review-toggle').getAttribute('aria-pressed')==='false' && document.querySelector('#v17-original-slot').value==='-1' && document.querySelector('#v18-lifecycle-slot').value==='-1' && !document.querySelector('#v17-original-slot').disabled");
  await expect(client, 'FASTTRACK P03 global clear retains mobile filter and restores focus', "document.querySelector('#jdc-v16-agenda-status').value==='cancelled' && document.activeElement?.classList.contains('agenda-reset') && !document.querySelector('#jdc-fasttrack-clear-shared-review')");
  await click(client, '.agenda-reset');
  await client.send('Emulation.clearDeviceMetricsOverride');
}

async function verifySlotAlternatives(client) {
  await control(client, '#v16-draft-chair', '1', 'change');
  await control(client, '#v16-draft-time', '600', 'change');
  await click(client, '#v16-draft-review');
  await expect(client, 'FASTTRACK P03 initial requested slot has visible conflict', has('.slot-review-result', 'A chair-blocking appointment overlaps'));
  await pressActive(client, '#jdc-fasttrack-slot-alternatives');
  await expect(client, 'FASTTRACK P03 alternatives are bounded and advisory only', `${count('.slot-alternative-choice', 6)} && ${has('#jdc-fasttrack-slot-alternatives-region', 'Availability is not confirmed.')} && ${has('.slot-alternative-choice', 'Chair 2, 10:00 - 10:30')}`);
  await verifyAlternativeSelection(client);
}

async function verifyAlternativeSelection(client) {
  await pressActive(client, '.slot-alternative-choice');
  await expect(client, 'FASTTRACK P03 choosing alternative fills local draft and clears previous result', `${count('.slot-alternative-choice', 0)} && ${count('.slot-review-result', 0)} && document.querySelector('#v16-draft-chair').value==='2' && document.querySelector('#v16-draft-time').value==='600'`);
  await pressActive(client, '#v16-draft-review');
  await expect(client, 'FASTTRACK P03 selected alternative still requires advisory review and does not book', has('.slot-review-result', 'Availability is not confirmed; nothing was booked.'));
  await control(client, '#v16-draft-chair', '1', 'change');
  await expect(client, 'FASTTRACK P03 editing draft invalidates previous result', count('.slot-review-result', 0));
}

async function verifyR01RescheduleAlternatives(client) {
  await pressActive(client, '.appointment-review-link');
  await control(client, '#v17-reschedule-chair', '1', 'change');
  await control(client, '#v17-reschedule-time', '600', 'change');
  await pressActive(client, '#v17-reschedule-review');
  await pressActive(client, '#jdc-r01-reschedule-alternatives');
  await expect(client, 'R01 linked appointment alternatives exclude unchanged original and are advisory only', `${count('.reschedule-alternative-choice', 6)} && ${has('.reschedule-alternative-choice', 'Chair 2, 10:00 - 10:30')} && ${has('#jdc-r01-reschedule-alternatives-region', 'Availability is not confirmed.')} && ![...document.querySelectorAll('.reschedule-alternative-choice')].some(e=>e.textContent.includes('Chair 1, 10:00 - 10:30'))`);
  await client.send('Emulation.setDeviceMetricsOverride', { width: 320, height: 844, deviceScaleFactor: 1, mobile: true });
  await expect(client, 'R01 alternative choices fit mobile viewport and meet touch target height', "innerWidth===320 && document.documentElement.scrollWidth<=document.documentElement.clientWidth && [...document.querySelectorAll('.reschedule-alternative-choice')].every(e=>e.getBoundingClientRect().height>=44)");
  await verifyR01RescheduleSelection(client);
  await client.send('Emulation.clearDeviceMetricsOverride');
}

async function verifyR01RescheduleSelection(client) {
  await pressActive(client, '.reschedule-alternative-choice');
  await expect(client, 'R01 choosing alternative clears old comparison and focuses explicit review', `${count('.reschedule-alternative-choice', 0)} && ${count('#jdc-v21-reschedule-comparison', 0)} && document.querySelector('#v17-reschedule-chair').value==='2' && document.querySelector('#v17-reschedule-time').value==='600' && document.activeElement?.id==='v17-reschedule-review'`);
  await pressActive(client, '#v17-reschedule-review');
  await expect(client, 'R01 explicit review compares new proposal and preserves original', `${has('#jdc-v21-original-slot', 'Chair 1, 10:00 - 10:30')} && ${has('#jdc-v21-proposed-slot', 'Chair 2, 10:00 - 10:30')} && ${has('.reschedule-result', 'Availability is not confirmed; no change was made.')}`);
  await pressActive(client, '#jdc-r01-reschedule-alternatives');
  await control(client, '#v17-reschedule-time', '630', 'change');
  await expect(client, 'R01 proposal edit invalidates comparison and alternatives', `${count('#jdc-v21-reschedule-comparison', 0)} && ${count('.reschedule-alternative-choice', 0)}`);
  await pressActive(client, '.appointment-review-link');
  await expect(client, 'R01 unlink removes reschedule alternative action and both linked selections', `${count('#jdc-r01-reschedule-alternatives', 0)} && document.querySelector('#v17-original-slot').value==='-1' && document.querySelector('#v18-lifecycle-slot').value==='-1'`);
}

async function verifyFasttrackP03(client) {
  await verifyRegistryReviewHandoff(client);
  await verifySlotAlternatives(client);
  await verifyR01RescheduleAlternatives(client);
  await requests(scopedCounts(1, 0, 0, 1), 'FASTTRACK P03 registry mobile and alternative review issue no added requests');
}

async function verifyInitialWorkflows(client) {
  await verifyInitial(client);
  await verifyPatientSummary(client);
  await verifySlotDraft(client);
  await verifyMobileFilters(client);
  await verifyRescheduleDraft(client);
  await verifyMobileReview(client);
  await verifyV18Initial(client);
  await verifyV19Initial(client);
  await verifyV20Initial(client);
  await verifyV21Initial(client);
  await verifyFasttrackCatalogue(client);
  await verifyFasttrackP03(client);
}

async function verifyWorkflowTransitions(client) {
  await verifyApiSearch(client);
  await verifyLocalRegistry(client);
  await verifyStatus(client);
  await verifyNextDay(client);
  await verifyResetDay(client);
  await verifyFailure(client);
}

async function verifyReadFlows(client) {
  await verifyInitialWorkflows(client);
  await verifyWorkflowTransitions(client);
}

async function verify(client) {
  await configure(client);
  await client.send('Page.navigate', { url: `${origin}/` });
  await verifyReadFlows(client);
  await viewport(client, 390);
  await viewport(client, 320);
  await verifyBoundaries(client);
  console.log(`PASS ${outcomes.length} bounded Chromium browser checks`);
}

function launchChrome(profile) {
  const chrome = spawn(process.env.CHROME_PATH || 'google-chrome', chromeArguments(profile), { stdio: 'ignore' });
  const state = { chrome, error: null };
  chrome.once('error', error => { state.error = error; });
  return state;
}

async function closeChrome(chrome, client) {
  client?.close();
  if (chrome.exitCode !== null || chrome.signalCode !== null || !chrome.pid) return;
  const closed = new Promise(resolve => chrome.once('close', resolve));
  chrome.kill('SIGTERM');
  await Promise.race([closed, delay(3000)]);
  if (chrome.exitCode === null && chrome.signalCode === null) chrome.kill('SIGKILL');
}

async function runChrome(profile) {
  const state = launchChrome(profile);
  let client;
  try {
    client = createClient(await connect(await pageEndpoint(await activePort(profile))));
    await verify(client);
  } catch (error) {
    if (client) console.log(`Current synthetic UI: ${await evaluate(client, `JSON.stringify({ position:document.querySelector('.agenda-review-position')?.textContent, active:document.activeElement?.className, reschedule:document.querySelector('.reschedule-result')?.textContent, lifecycle:document.querySelector('.lifecycle-result')?.textContent, main:document.querySelector('main')?.innerText.slice(0,900) })`).catch(() => '<unavailable>')}`);
    if (errors.length) console.log(`Runtime errors: ${errors.join(' | ')}`);
    throw state.error || error;
  }
  finally { await closeChrome(state.chrome, client); }
}

const temp = resolve(tmpdir());
const profile = await mkdtemp(join(temp, 'jdc-v15-browser-'));
try {
  await runChrome(profile);
} catch (error) {
  console.error(`FAIL after ${outcomes.length} checks: ${error.message}`);
  process.exitCode = 1;
} finally {
  if (!resolve(profile).startsWith(`${temp}${sep}jdc-v15-browser-`)) throw new Error('Rejected profile cleanup path');
  await rm(profile, { recursive: true, force: true, maxRetries: 3 });
}
