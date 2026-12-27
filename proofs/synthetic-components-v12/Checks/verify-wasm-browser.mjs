// Isolated browser smoke: no npm dependencies, profile reuse, external page traffic, or live integrations.
import { spawn } from 'node:child_process';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import { verifyPublicSite } from './public-site-checks.mjs';

const publicMode = process.env.JDC_PUBLIC_PROOF === '1';
const origin = publicMode ? 'http://127.0.0.1:18744' : 'http://127.0.0.1:18743';
const deadlineMs = 20_000;
const outcomes = [];
const external = [];
const errors = [];
const id = name => `[data-testid="${name}"]`;
const quote = value => JSON.stringify(value);
const chromeArguments = profile => [
  '--headless', '--disable-gpu', '--disable-background-networking', '--disable-component-update',
  '--disable-default-apps', '--no-first-run', '--no-default-browser-check',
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

function permitted(url) {
  if (url.startsWith('data:') || url.startsWith(`blob:${origin}/`) || url === 'about:blank') return true;
  try {
    return new URL(url).origin === origin;
  } catch {
    return false;
  }
}

function intercept(send, params) {
  const readOnly = !publicMode || ['GET', 'HEAD'].includes(params.request.method);
  const allow = permitted(params.request.url) && readOnly;
  if (!allow) external.push(params.request.url);
  const method = allow ? 'Fetch.continueRequest' : 'Fetch.failRequest';
  const details = allow ? { requestId: params.requestId }
    : { requestId: params.requestId, errorReason: 'BlockedByClient' };
  send(method, details).catch(error => errors.push(`Fetch decision: ${error.message}`));
}

function handleEvent(send, message) {
  if (message.method === 'Fetch.requestPaused') intercept(send, message.params);
  if (message.method === 'Network.requestWillBeSent' && !permitted(message.params.request.url))
    external.push(message.params.request.url);
  if (message.method === 'Runtime.exceptionThrown') errors.push(message.params.exceptionDetails.text);
  if (message.method === 'Runtime.consoleAPICalled' && message.params.type === 'error')
    errors.push(message.params.args.map(item => item.value ?? item.description ?? item.type).join(' ').slice(0, 1000));
}

async function configure(client) {
  await client.send('Page.enable');
  await client.send('Runtime.enable');
  await client.send('Network.enable');
  await client.send('Network.setCacheDisabled', { cacheDisabled: true });
  await client.send('Fetch.enable', { patterns: [{ urlPattern: 'http*', requestStage: 'Request' }] });
}

async function evaluate(client, expression) {
  const result = await client.send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
  if (result.exceptionDetails) throw new Error(`Browser expression failed: ${result.exceptionDetails.text}`);
  return result.result.value;
}

function exists(client, selector) {
  return evaluate(client, `Boolean(document.querySelector(${quote(selector)}))`);
}

function hasText(client, selector, expected) {
  return evaluate(client, `document.querySelector(${quote(selector)})?.textContent.includes(${quote(expected)}) === true`);
}

function hasValue(client, selector, value) {
  return evaluate(client, `document.querySelector(${quote(selector)})?.value === ${quote(value)}`);
}

async function expect(name, test) {
  await until(name, test);
  record(name);
}

async function waitText(client, selector, expected, message = expected) {
  try {
    await expect(message, () => hasText(client, selector, expected));
  } catch (error) {
    const observed = await evaluate(client, `document.querySelector(${quote(selector)})?.textContent.trim().slice(0, 300) ?? '<element absent>'`);
    throw new Error(`${error.message}; observed ${selector}: ${JSON.stringify(observed)}`);
  }
}

async function waitExactText(client, selector, expected) {
  await expect(`Exact ${selector}: ${expected}`, () => evaluate(client,
    `document.querySelector(${quote(selector)})?.textContent.trim() === ${quote(expected)}`));
}
async function waitFocus(client, selector) {
  await expect(`Focus on ${selector}`, () => evaluate(client,
    `Boolean(document.activeElement?.matches(${quote(selector)}))`));
}
function pointOf(selector) {
  const el = document.querySelector(selector);
  if (!el || el.disabled) return null;
  el.scrollIntoView({ block: 'center', inline: 'nearest' });
  const rect = el.getBoundingClientRect();
  if (!rect.width || !rect.height) return null;
  const x = rect.x + rect.width / 2;
  const y = rect.y + rect.height / 2;
  return el.contains(document.elementFromPoint(x, y)) ? { x, y } : null;
}

async function point(client, selector) {
  const expression = `(${pointOf.toString()})(${quote(selector)})`;
  let position;
  await until(`clickable ${selector}`, async () => {
    position = await evaluate(client, expression);
    return Boolean(position);
  });
  return position;
}

async function mouseClick(client, position) {
  await client.send('Input.dispatchMouseEvent', { type: 'mousePressed', ...position, button: 'left', clickCount: 1 });
  await client.send('Input.dispatchMouseEvent', { type: 'mouseReleased', ...position, button: 'left', clickCount: 1 });
}

async function click(client, selector) {
  await mouseClick(client, await point(client, selector));
}

async function key(client, keyName, code, windowsVirtualKeyCode, modifiers = 0) {
  const fields = { key: keyName, code, windowsVirtualKeyCode, modifiers };
  await client.send('Input.dispatchKeyEvent', { type: 'keyDown', ...fields });
  await client.send('Input.dispatchKeyEvent', { type: 'keyUp', ...fields });
}

async function fill(client, selector, value) {
  await click(client, selector);
  await key(client, 'a', 'KeyA', 65, 2);
  await key(client, 'Backspace', 'Backspace', 8);
  if (value) await client.send('Input.insertText', { text: value });
  await until(`input ${selector}`, () => hasValue(client, selector, value));
}

function chooseOption(selector, value) {
  const el = document.querySelector(selector);
  if (el.disabled || ![...el.options].some(option => option.value === value)) return false;
  el.value = value;
  el.dispatchEvent(new Event('input', { bubbles: true }));
  el.dispatchEvent(new Event('change', { bubbles: true }));
  return true;
}

async function choose(client, selector, value) {
  await until(`select ${selector}`, () => exists(client, selector));
  const success = await evaluate(client, `(${chooseOption.toString()})(${quote(selector)},${quote(value)})`);
  if (!success) throw new Error(`Unknown or disabled option ${value} on ${selector}`);
  await until(`selected ${selector}`, () => hasValue(client, selector, value));
}

function hasLabel(selector) {
  const el = document.querySelector(selector);
  return Boolean(el && ([...(el.labels || [])].some(label => label.textContent.trim().length) || el.getAttribute('aria-label')));
}

async function labelled(client, selector, name) {
  await expect(name, () => evaluate(client, `(${hasLabel.toString()})(${quote(selector)})`));
}

async function geometry(client, width, section) {
  const expression = `window.innerWidth===${width} && document.documentElement.scrollWidth <= window.innerWidth+1`;
  await expect(`${width}px ${section}: no page-level horizontal overflow`, () => evaluate(client, expression));
}

async function nav(client, label, selector, width) {
  const query = `Array.from(document.querySelectorAll('nav.preview-nav button')).find(el=>el.textContent.trim()===${quote(label)})`;
  const index = await evaluate(client, `Array.from(document.querySelectorAll('nav.preview-nav button')).indexOf(${query})`);
  if (index < 0) throw new Error(`Missing preview tab: ${label}`);
  await click(client, `nav.preview-nav button:nth-of-type(${index + 1})`);
  await expect(`${width}px ${label}: rendered`, () => exists(client, selector));
  await geometry(client, width, label);
}

async function open(client, width, visit) {
  await client.send('Emulation.setDeviceMetricsOverride', { width, height: 900, deviceScaleFactor: 1, mobile: false });
  const url = `${origin}/?qa=${width}-${visit}`;
  const response = await client.send('Page.navigate', { url });
  if (response.errorText) throw new Error(response.errorText);
  await until('WASM registry startup', () => evaluate(client, `location.href===${quote(url)} && !!document.querySelector(${quote(id('clinic-register'))})`));
  await geometry(client, width, 'Clinic startup');
}

async function keyboardEntry(client, width) {
  await key(client, 'Tab', 'Tab', 9);
  await expect(`${width}px keyboard entry reaches a visible focusable control`, () => evaluate(client,
    'Boolean(document.activeElement?.matches("a,button,input,select,[tabindex]"))'));
}

async function draftPatient(client) {
  await click(client, id('clinic-register'));
  await labelled(client, id('clinic-name'), 'Clinic registration name has a label');
  await labelled(client, id('clinic-token'), 'Clinic registration token has a label');
  await fill(client, id('clinic-name'), 'Demo Patient E');
  await fill(client, id('clinic-token'), 'DEMO-1005');
  await click(client, id('clinic-review'));
  await expect('Clinic draft preview displays fictional name', () => hasText(client, '.registration-card', 'Demo Patient E'));
  await expect('Clinic preview confirmation available', () => exists(client, id('clinic-confirm')));
}

async function searchClinic(client, query) {
  await fill(client, id('clinic-query'), query);
  await click(client, id('clinic-search'));
}

async function cancellation(client) {
  await draftPatient(client);
  await click(client, id('clinic-cancel-preview'));
  await waitText(client, id('clinic-action-feedback'), 'Registration cancelled. No fictional patient added.');
  await searchClinic(client, 'Demo Patient E');
  await waitText(client, id('clinic-search-feedback'), 'No matching accessible demo records.');
}

async function confirmClinic(client) {
  await draftPatient(client);
  await click(client, id('clinic-confirm'));
  await waitText(client, id('clinic-action-feedback'), 'Fictional registration JD-1005 created in memory.');
  await waitText(client, '.clinic-panel .results', 'Demo Patient E');
  await choose(client, id('clinic-role'), 'Dentist');
  await expect('Clinic scoped role hides registration', async () => !(await exists(client, id('clinic-register'))));
  await searchClinic(client, 'JD-1005');
  await waitText(client, id('clinic-search-feedback'), 'No matching accessible demo records.');
}



async function clinicEncounterV7(client, width) {
  await waitText(client, id('clinic-visit-timeline'), 'Fictional visit timeline');
  await waitText(client, id('clinic-visit-timeline'), 'Demo arrival review');
  await waitText(client, id('clinic-encounter-readiness'), 'Preparation preview not reviewed');
  await click(client, id('clinic-encounter-review'));
  await waitText(client, id('clinic-encounter-readiness'), 'Preparation preview reviewed');
  await geometry(client, width, 'Clinic fictional visit timeline');
  await click(client, id('clinic-encounter-readiness-reset'));
  await waitText(client, id('clinic-encounter-readiness'), 'Preparation preview not reviewed');
}

async function clinicDiscardEncounter(client) {
  await click(client, id('clinic-encounter-discard'));
  await expect('Discard clears encounter preview', async () => !(await exists(client, id('clinic-encounter-preview'))));
  await expect('Discard clears fictional visit timeline', async () => !(await exists(client, id('clinic-visit-timeline'))));
}

async function dailyMobileTasks(client, width) {
  await nav(client, 'Mobile', '.mobile-workspace', width);
  await waitText(client, id('mobile-task-status-opening'), 'Pending');
  await click(client, id('mobile-task-miss-opening'));
  await waitText(client, id('mobile-task-status-opening'), 'Missed');
  await click(client, id('mobile-task-ack-opening'));
  await waitText(client, id('mobile-task-status-opening'), 'Acknowledged missed');
  await click(client, id('mobile-task-complete-agenda'));
  await waitText(client, id('mobile-task-status-agenda'), 'Completed');
  await geometry(client, width, 'Mobile daily workflow');
}

async function dailyMobileNavigation(client) {
  await click(client, id('mobile-task-reset'));
  await waitText(client, id('mobile-task-status-opening'), 'Pending');
  await click(client, id('mobile-task-complete-agenda'));
  await waitText(client, id('mobile-task-status-agenda'), 'Completed');
  await click(client, id('mobile-schedule-patient-JD-1001-0830'));
  await waitText(client, id('mobile-patient-profile'), 'Demo Patient A');
  await click(client, id('mobile-profile-back-schedule'));
  await expect('Back to schedule clears profile', async () => !(await exists(client, id('mobile-patient-profile'))));
  await waitText(client, id('mobile-task-status-agenda'), 'Pending');
}

async function appointmentFiltersV7(client) {
  await labelled(client, id('appt-filter-status'), 'Appointment status filter labelled');
  await choose(client, id('appt-filter-status'), 'Scheduled');
  await expect('Completed row excluded by scheduled filter', async () => !(await exists(client, id('appt-row-LAB-01'))));
  await choose(client, id('appt-filter-chair'), '2');
  await expect('Chair and status filters combine', async () => !(await exists(client, id('appt-row-LAB-02'))));
  await click(client, id('appt-filter-clear'));
  await expect('Clear restores original agenda', () => exists(client, id('appt-row-LAB-01')));
}

async function chairAvailabilityV7(client, width) {
  await labelled(client, id('appt-availability-time'), 'Chair availability time labelled');
  await choose(client, id('appt-availability-time'), '09:00');
  await choose(client, id('appt-availability-duration'), '30');
  await waitText(client, id('appt-availability-chair-1'), 'Occupied');
  await waitText(client, id('appt-availability-chair-2'), 'Available');
  await geometry(client, width, 'Read-only chair availability');
  await choose(client, id('appt-availability-time'), '16:50');
  await expect('Out-of-hours availability is rejected', () => exists(client, id('appt-availability-invalid')));
  await choose(client, id('appt-availability-time'), '09:00');
}


async function duplicateWaitingV7(client) {
  await click(client, id('appt-waiting-add'));
  await waitText(client, id('appt-waiting-feedback'), 'A request for this fictional patient already exists on this day.');
  await waitText(client, id('appt-agenda-count'), '4 of 4 fictional appointments');
}
async function waitingListV7(client, width) {
  await choose(client, id('appt-waiting-patient'), 'JD-1005');
  await choose(client, id('appt-waiting-treatment'), 'T01');
  await click(client, id('appt-waiting-add'));
  await waitText(client, id('appt-waiting-row-JD-1005'), 'Demo Patient E');
  await geometry(client, width, 'Synthetic waiting list');
  await duplicateWaitingV7(client);
  await expect('Waiting list did not create an appointment', async () => !(await hasText(client, '.agenda-list', 'Demo Patient E')));
  await click(client, id('appt-waiting-remove-JD-1005'));
  await expect('Remove clears fictional waiting candidate', async () => !(await exists(client, id('appt-waiting-row-JD-1005'))));
}

async function clinicAppointmentFilterV11(client) {
  await labelled(client, id('clinic-appointment-filter'), 'Clinic appointment status filter labelled');
  await choose(client, id('clinic-appointment-filter'), 'Completed');
  await waitExactText(client, id('clinic-appointment-count'), '1 matching fictional appointment(s).');
  await waitText(client, id('clinic-appointment-row-LAB-01'), 'Completed');
}

async function clinicAppointmentFilterResetV11(client) {
  await choose(client, id('clinic-appointment-filter'), 'Scheduled');
  await waitExactText(client, id('clinic-appointment-count'), '0 matching fictional appointment(s).');
  await expect('Clinic scope change clears review', async () => !(await exists(client, id('clinic-appointment-review'))));
  await choose(client, id('clinic-appointment-filter'), 'All');
  await click(client, id('clinic-appointment-review-LAB-01'));
}

async function clinicCompletedReviewV12(client) {
  await choose(client, id('clinic-visit-plan-template'), 'VisitContext');
  await click(client, id('clinic-visit-plan-preview-open'));
  await waitText(client, id('clinic-visit-plan-preview'), 'LAB-01');
  await click(client, id('clinic-visit-plan-review'));
  await click(client, id('clinic-followup-preview-open'));
  await click(client, id('clinic-followup-acknowledge'));
  await waitText(client, id('clinic-followup-status'), 'Fictional follow-up placeholder acknowledged');
  await clinicHandoverV12(client);
}

async function clinicHandoverV12(client) {
  await click(client, id('clinic-closeout-preview-open'));
  await waitText(client, id('clinic-closeout-preview'), 'LAB-01');
  await waitText(client, id('clinic-closeout-preview'), 'JD-1001');
  await click(client, id('clinic-closeout-review'));
  await waitText(client, id('clinic-closeout-status'), 'Fictional handover reviewed');
  await click(client, id('clinic-closeout-discard'));
  await waitText(client, id('clinic-followup-status'), 'Fictional follow-up placeholder acknowledged');
  await click(client, id('clinic-followup-discard'));
  await expect('Discard follow-up hides closeout', async () => !(await exists(client, id('clinic-closeout'))));
}

async function clinicAppointmentV8(client, width) {
  await clinicAppointmentFilterV11(client);
  await click(client, id('clinic-appointment-review-LAB-01'));
  await waitText(client, id('clinic-appointment-review'), 'Fictional appointment review');
  await waitText(client, id('clinic-appointment-review'), 'LAB-01');
  await geometry(client, width, 'Clinic shared appointment review');
  await clinicCompletedReviewV12(client);
  await clinicAppointmentFilterResetV11(client);
  await click(client, id('clinic-appointment-review-close'));
  await expect('Clinic appointment review closes', async () => !(await exists(client, id('clinic-appointment-review'))));
}

async function mobileSharedAgendaV8(client, width) {
  await nav(client, 'Mobile', '.mobile-workspace', width);
  await labelled(client, id('mobile-shared-agenda-status'), 'Shared agenda status filter labelled');
  await waitText(client, id('mobile-shared-appt-LAB-05'), 'Demo Patient E');
  await waitText(client, id('mobile-shared-appt-LAB-05'), 'Scheduled');
  await waitText(client, id('mobile-shared-appt-LAB-02'), 'Completed');
  await waitText(client, id('mobile-shared-appt-LAB-06'), 'Checked');
  await choose(client, id('mobile-shared-agenda-status'), 'Completed');
  await expect('Completed filter excludes newly scheduled appointment', async () => !(await exists(client, id('mobile-shared-appt-LAB-05'))));
  await geometry(client, width, 'Shared mobile appointment agenda');
}

async function mobileSharedResetV8(client) {
  await click(client, `${id('mobile-review-controls')} summary`);
  await choose(client, id('mobile-mode'), 'Locked');
  await expect('Lock hides shared appointment agenda', async () => !(await exists(client, id('mobile-shared-agenda'))));
  await click(client, id('mobile-reset-preview'));
  await waitText(client, id('mobile-shared-appt-LAB-05'), 'Demo Patient E');
  await expect('Reset restores shared agenda filter to All', () => hasValue(client, id('mobile-shared-agenda-status'), 'All'));
  await waitExactText(client, id('mobile-daily-reminder-status'), 'Pending');
}

async function waitingCandidateV8(client) {
  await choose(client, id('appt-waiting-patient'), 'JD-1001');
  await choose(client, id('appt-waiting-treatment'), 'T01');
  await click(client, id('appt-waiting-add'));
  await click(client, id('appt-waiting-review-JD-1001'));
  await expect('Waiting candidate has explicit preview', () => exists(client, id('appt-waiting-candidate-preview')));
  await click(client, id('appt-waiting-candidate-discard'));
  await expect('Discard retains waiting candidate', () => exists(client, id('appt-waiting-row-JD-1001')));
  await click(client, id('appt-waiting-review-JD-1001'));
  await click(client, id('appt-waiting-use'));
}

async function waitingConflictV8(client) {
  await choose(client, id('appt-time'), '09:00');
  await click(client, id('appt-waiting-book-confirm'));
  await waitText(client, id('appt-feedback'), 'No simulated change saved');
  await expect('Conflict leaves candidate on waiting list', () => exists(client, id('appt-waiting-row-JD-1001')));
  await expect('Conflict does not add appointment', async () => !(await exists(client, id('appt-row-LAB-06'))));
}

async function pickSuggestedSlotV9(client, start, button) {
  await choose(client, id('appt-time'), start);
  await click(client, id('appt-suggestions-show'));
  await expect('Scoped slot suggestions displayed', () => exists(client, id('appt-suggestions')));
  await click(client, id(button));
  await expect('Suggestion selects exact time', () => hasValue(client, id('appt-time'), start));
  await expect('Suggestion selects exact chair', () => hasValue(client, id('appt-chair'), '1'));
  await expect('Suggestion selection closes preview list', async () => !(await exists(client, id('appt-suggestions'))));
}

async function waitingSuggestionV9(client, width) {
  await pickSuggestedSlotV9(client, '16:00', 'appt-suggestion-1600-1');
  await expect('Slot suggestion creates no appointment', async () => !(await exists(client, id('appt-row-LAB-06'))));
  await expect('Slot suggestion retains waiting candidate', () => exists(client, id('appt-waiting-row-JD-1001')));
  await geometry(client, width, 'Waiting candidate suggested slot');
}

async function waitingBookV8(client, width) {
  await waitingSuggestionV9(client, width);
  await click(client, id('appt-waiting-book-confirm'));
  await waitText(client, id('appt-row-LAB-06'), 'Demo Patient A');
  await waitText(client, id('appt-row-LAB-06'), '16:00');
  await expect('Confirmed booking removes exact waiting candidate', async () => !(await exists(client, id('appt-waiting-row-JD-1001'))));
  await geometry(client, width, 'Waiting candidate booking');
  await click(client, id('appt-checkin-LAB-06'));
  await waitText(client, id('appt-row-LAB-06'), 'Checked in');
}


async function clinicSharedVisitV8(client, width) {
  await nav(client, 'Clinic', id('clinic-register'), width);
  await choose(client, id('clinic-role'), 'Dentist');
  await searchClinic(client, 'JD-1001');
  await click(client, id('clinic-open-profile-JD-1001'));
  await click(client, id('clinic-prepare-encounter'));
  await waitText(client, id('clinic-appointment-row-LAB-06'), 'Checked');
  await click(client, id('clinic-appointment-review-LAB-06'));
  await waitText(client, id('clinic-appointment-review'), 'LAB-06');
  await geometry(client, width, 'Clinic appointment selected from shared agenda');
}
async function checkedInCloseoutGuardV12(client) {
  await waitText(client, id('clinic-closeout-unavailable'), 'Requires a completed appointment');
  await expect('Checked-in visit cannot open handover review', async () => !(await exists(client, id('clinic-closeout-preview-open'))));
}

async function clinicFollowupV10(client, width) {
  await click(client, id('clinic-followup-preview-open'));
  await waitText(client, id('clinic-followup-preview'), 'LAB-06');
  await waitText(client, id('clinic-followup-preview'), 'JD-1001');
  await click(client, id('clinic-followup-acknowledge'));
  await waitText(client, id('clinic-followup-status'), 'Fictional follow-up placeholder acknowledged');
  await geometry(client, width, 'Fictional follow-up placeholder');
  await checkedInCloseoutGuardV12(client);
  await click(client, id('clinic-followup-discard'));
  await expect('Follow-up discard clears preview', async () => !(await exists(client, id('clinic-followup-preview'))));
  await waitText(client, id('clinic-visit-plan-status'), 'Fictional template reviewed');
}

async function clinicPlanDiscardV10(client, width) {
  await clinicFollowupV10(client, width);
  await click(client, id('clinic-visit-plan-discard'));
  await expect('Discard clears fictional visit plan preview', async () => !(await exists(client, id('clinic-visit-plan-preview'))));
  await expect('Discard clears follow-up controls', async () => !(await exists(client, id('clinic-followup-preview-open'))));
}

async function clinicVisitPlanV9(client, width) {
  await labelled(client, id('clinic-visit-plan-template'), 'Fictional template selection labelled');
  await choose(client, id('clinic-visit-plan-template'), 'VisitContext');
  await click(client, id('clinic-visit-plan-preview-open'));
  await waitText(client, id('clinic-visit-plan-preview'), 'LAB-06');
  await waitText(client, id('clinic-visit-plan-preview'), 'JD-1001');
  await click(client, id('clinic-visit-plan-review'));
  await waitText(client, id('clinic-visit-plan-status'), 'Fictional template reviewed');
  await geometry(client, width, 'Fictional visit template review');
  await clinicPlanDiscardV10(client, width);
}

async function clinicPlanWorkflowV9(client, width) {
  await clinicSharedVisitV8(client, width);
  await clinicVisitPlanV9(client, width);
}

async function mobileAgendaSearchV12(client) {
  await labelled(client, id('mobile-shared-agenda-query'), 'Mobile shared appointment search labelled');
  await fill(client, id('mobile-shared-agenda-query'), 'LAB-05');
  await waitExactText(client, id('mobile-shared-agenda-count'), '1 of 6 shared appointments');
  await waitText(client, id('mobile-shared-appt-LAB-05'), 'Demo Patient E');
  await expect('Search excludes unrelated appointment', async () => !(await exists(client, id('mobile-shared-appt-LAB-01'))));
  await waitExactText(client, id('mobile-daily-count-scheduled'), '1');
}

async function mobileSharedProfileV9(client, width) {
  await choose(client, id('mobile-shared-agenda-status'), 'All');
  await mobileAgendaSearchV12(client);
  await click(client, id('mobile-shared-open-LAB-05'));
  await waitText(client, id('mobile-patient-profile'), 'Demo Patient E');
  await waitText(client, id('mobile-shared-profile-origin'), 'LAB-05');
  await geometry(client, width, 'Shared appointment read-only mobile profile');
  await click(client, id('mobile-profile-back-schedule'));
  await expect('Back clears shared mobile profile', async () => !(await exists(client, id('mobile-patient-profile'))));
  await expect('Back resets shared search', () => hasValue(client, id('mobile-shared-agenda-query'), ''));
  await waitText(client, id('mobile-shared-appt-LAB-05'), 'Demo Patient E');
}

async function mobileDailyDashboardV10(client, width) {
  await expect('Shared daily operations dashboard displayed', () => exists(client, id('mobile-daily-dashboard')));
  await waitExactText(client, id('mobile-daily-count-scheduled'), '1');
  await waitExactText(client, id('mobile-daily-count-checked-in'), '2');
  await waitExactText(client, id('mobile-daily-count-completed'), '2');
  await waitExactText(client, id('mobile-daily-count-cancelled'), '1');
  await mobileReminderAckV10(client, width);
}

async function mobileReminderAckV10(client, width) {
  await waitText(client, id('mobile-daily-next'), 'LAB-05');
  await waitExactText(client, id('mobile-daily-reminder-status'), 'Pending');
  await click(client, id('mobile-daily-reminder-ack'));
  await waitExactText(client, id('mobile-daily-reminder-status'), 'Acknowledged');
  await waitFocus(client, id('mobile-daily-reminder-status'));
  await geometry(client, width, 'Shared daily appointment dashboard');
}

async function mobileReminderScopeV10(client) {
  await choose(client, id('mobile-shared-agenda-status'), 'Completed');
  await waitText(client, id('mobile-daily-next'), 'No scheduled appointment in this filter');
  await expect('Completed filter hides daily reminder', async () => !(await exists(client, id('mobile-daily-reminder-status'))));
  await choose(client, id('mobile-shared-agenda-status'), 'All');
  await waitExactText(client, id('mobile-daily-reminder-status'), 'Pending');
  await click(client, id('mobile-daily-reminder-dismiss'));
  await waitExactText(client, id('mobile-daily-reminder-status'), 'Dismissed');
  await waitFocus(client, id('mobile-daily-reminder-status'));
}

async function mobileChairFilterV11(client) {
  await labelled(client, id('mobile-shared-agenda-chair'), 'Mobile chair filter labelled');
  await choose(client, id('mobile-shared-agenda-chair'), 'Chair2');
  await waitText(client, id('mobile-shared-appt-LAB-03'), 'Chair 2');
  await expect('Mobile chair filter excludes chair one', async () => !(await exists(client, id('mobile-shared-appt-LAB-01'))));
  await expect('Mobile chair filter scopes each displayed row', () => evaluate(client, "[...document.querySelectorAll('[data-testid^=mobile-shared-appt-]')].every(e=>e.textContent.includes('Chair 2'))"));
  await waitExactText(client, id('mobile-daily-count-scheduled'), '1');
  await choose(client, id('mobile-shared-agenda-chair'), 'All');
}

async function mobileAgendaWorkflowV9(client, width) {
  await mobileSharedAgendaV8(client, width);
  await mobileSharedProfileV9(client, width);
  await mobileDailyDashboardV10(client, width);
  await mobileChairFilterV11(client);
  await mobileReminderScopeV10(client);
  await choose(client, id('mobile-shared-agenda-status'), 'Completed');
}

async function connectedAppointmentV8(client, width) {
  await waitingCandidateV8(client);
  await waitingConflictV8(client);
  await waitingBookV8(client, width);
  await appointmentCapacityUpdatedV10(client, width);
  await clinicPlanWorkflowV9(client, width);
  await mobileAgendaWorkflowV9(client, width);
  await mobileSharedResetV8(client);
}

async function clinicReviewV8(client, width) {
  await clinicEncounterV7(client, width);
  await clinicAppointmentV8(client, width);
  await clinicDiscardEncounter(client);
}

async function sharedAgendaResetV8(client, width) {
  await nav(client, 'Appointments', id('appt-row-LAB-05'), width);
  await waitText(client, id('appt-row-LAB-06'), 'Demo Patient A');
  await click(client, id('appt-reset'));
  await expect('Explicit reset removes added appointment', async () => !(await exists(client, id('appt-row-LAB-05'))));
  await nav(client, 'Mobile', '.mobile-workspace', width);
  await expect('Mobile observes shared appointment reset', async () => !(await exists(client, id('mobile-shared-appt-LAB-05'))));
  await waitText(client, id('mobile-shared-appt-LAB-02'), 'Scheduled');
  await resetBillingV8(client, width);
  await administrationResetV12(client, width);
}
async function clinicProfile(client, width) {
  await searchClinic(client, 'JD-1001');
  await click(client, id('clinic-open-profile-JD-1001'));
  await waitText(client, id('clinic-profile'), 'Demo Patient A');
  await expect('Clinic detail omits phone token', async () => !(await hasText(client, id('clinic-profile'), 'DEMO-1001')));
  await expect('Profile heading receives focus', () => evaluate(client, 'document.activeElement?.textContent.trim()===\"Fictional patient profile\"'));
  await click(client, id('clinic-prepare-encounter'));
  await expect('Scoped dentist encounter preview visible', () => exists(client, id('clinic-encounter-preview')));
  await geometry(client, width, 'Clinic encounter preparation');
  await clinicReviewV8(client, width);
}

async function clinicProfileScope(client) {
  await choose(client, id('clinic-role'), 'Receptionist');
  await expect('Changing role clears previous profile', async () => !(await exists(client, id('clinic-profile'))));
  await searchClinic(client, 'JD-1005');
  await click(client, id('clinic-open-profile-JD-1005'));
  await waitText(client, id('clinic-profile'), 'Demo Patient E');
  await expect('Reception cannot prepare encounter', async () => !(await exists(client, id('clinic-prepare-encounter'))));
  await expect('Reception cannot see scoped appointment summary', async () => !(await exists(client, id('clinic-appointment-summary'))));
  await click(client, id('clinic-profile-close'));
  await expect('Closing patient detail clears it', async () => !(await exists(client, id('clinic-profile'))));
}
async function searchMobile(client, query) {
  await click(client, id('mobile-nav-patients'));
  await labelled(client, id('mobile-patient-query'), 'Mobile patient query has a label');
  await fill(client, id('mobile-patient-query'), query);
  await click(client, id('mobile-patient-search'));
}

async function mobileFlow(client, width) {
  await nav(client, 'Mobile', '.mobile-workspace', width);
  await searchMobile(client, 'JD-1005');
  await waitText(client, id('mobile-patient-results'), 'Demo Patient E', 'Mobile sees the confirmed fictional clinic registration');
  await waitText(client, id('mobile-patient-results'), 'JD-1005');
  await choose(client, id('mobile-patient-status'), 'Inactive');
  await waitText(client, id('mobile-patient-count'), '0 results', 'Mobile inactive filter excludes active fictional registration');
  await geometry(client, width, 'Mobile patient search');
}

async function mobileLock(client) {
  await click(client, `${id('mobile-review-controls')} summary`);
  await labelled(client, id('mobile-mode'), 'Mobile display-state preview has a label');
  await choose(client, id('mobile-mode'), 'Locked');
  await expect('Mobile locked preview removes patient results', async () => !(await exists(client, id('mobile-patient-results'))));
  await waitText(client, id('mobile-availability'), 'Workspace locked');
  await expect('Locked mobile preview removes synchronization simulation', async () => !(await exists(client, id('mobile-sync-stage'))));
  await click(client, id('mobile-reset-preview'));
  await expect('Mobile reset returns to accessible schedule', () => exists(client, id('mobile-nav-schedule')));
}


async function verifyMobileReset(client) {
  await searchMobile(client, 'JD-1005');
  await waitText(client, id('mobile-sync-stage'), 'No demo simulation started.');
  await expect('Reset clears selected profile', async () => !(await exists(client, id('mobile-patient-profile'))));
}
async function editAppointment(client, slot) {
  await choose(client, id('appt-time'), slot);
  await click(client, id('appt-preview'));
  await expect('Appointment preview confirmation visible', () => exists(client, id('appt-confirm')));
  await click(client, id('appt-confirm'));
}

async function appointmentConflict(client) {
  await click(client, id('appt-reschedule-LAB-02'));
  await labelled(client, id('appt-time'), 'Appointment start time has a label');
  await editAppointment(client, '09:00');
  await waitText(client, id('appt-feedback'), 'the selected chair is already occupied.');
  await waitText(client, id('appt-row-LAB-02'), '09:45', 'Rejected reschedule retains original time');
}

async function appointmentSuccess(client) {
  await click(client, id('appt-edit-draft'));
  await pickSuggestedSlotV9(client, '12:00', 'appt-suggestion-1200-1');
  await waitText(client, id('appt-row-LAB-02'), '09:45');
  await editAppointment(client, '12:00');
  await waitText(client, id('appt-feedback'), 'Fictional reschedule saved in memory.');
  await waitText(client, id('appt-row-LAB-02'), '12:00', 'Successful reschedule displays the new time');
  await click(client, id('appt-checkin-LAB-02'));
  await waitText(client, id('appt-row-LAB-02'), 'Checked in');
  await click(client, id('appt-complete-LAB-02'));
  await waitText(client, id('appt-row-LAB-02'), 'Completed');
}

async function appointmentDiscard(client) {
  await click(client, id('appt-reschedule-LAB-04'));
  await choose(client, id('appt-time'), '12:00');
  await click(client, id('appt-discard'));
  await waitText(client, id('appt-row-LAB-04'), '13:00', 'Discarding edit retains original appointment');
}

async function appointmentCapacitySeedV10(client, width) {
  await waitExactText(client, id('appt-capacity-scheduled'), '2');
  await waitExactText(client, id('appt-capacity-checkedin'), '1');
  await waitExactText(client, id('appt-capacity-completed'), '1');
  await waitExactText(client, id('appt-capacity-cancelled'), '0');
  await waitText(client, id('appt-capacity-chair-1'), '95 booked minutes, 385 available minutes');
  await waitText(client, id('appt-capacity-chair-2'), '45 booked minutes, 435 available minutes');
  await appointmentCapacityInspectV10(client, width);
}

async function appointmentCapacityInspectV10(client, width) {
  await click(client, id('appt-capacity-inspect'));
  await waitFocus(client, '#appt-capacity-inspection-heading');
  await waitText(client, id('appt-capacity-inspection'), '09:30-09:45 NPT');
  await geometry(client, width, 'Fictional chair capacity inspection');
  await click(client, id('appt-capacity-close'));
  await waitFocus(client, id('appt-capacity-inspect'));
  await expect('Capacity inspection closed', async () => !(await exists(client, id('appt-capacity-inspection'))));
  await click(client, id('appt-capacity-inspect'));
}

async function appointmentCapacityDayV10(client) {
  await choose(client, id('appt-agenda-day'), '2026-12-28');
  await expect('Day change clears capacity inspection', async () => !(await exists(client, id('appt-capacity-inspection'))));
  await waitText(client, id('appt-capacity-chair-1'), '0 booked minutes, 480 available minutes');
  await waitText(client, id('appt-capacity-chair-2'), '0 booked minutes, 480 available minutes');
  await choose(client, id('appt-agenda-day'), '2026-12-27');
  await waitText(client, id('appt-capacity-chair-1'), '95 booked minutes, 385 available minutes');
}

async function receptionHandoverV11(client) {
  await labelled(client, id('appt-reception-time'), 'Reception demo review time labelled');
  await waitText(client, id('appt-reception-upcoming-LAB-02'), '09:45');
  await choose(client, id('appt-reception-time'), '09:45');
  await waitText(client, id('appt-reception-due-LAB-02'), '09:45');
  await expect('Due item leaves upcoming queue', async () => !(await exists(client, id('appt-reception-upcoming-LAB-02'))));
  await waitText(client, id('appt-reception-checkedin-LAB-03'), '10:00');
  await choose(client, id('appt-reception-time'), '09:00');
}

async function receptionNavigationV12(client) {
  await choose(client, id('appt-filter-status'), 'Completed');
  await click(client, id('appt-reception-review-LAB-03'));
  await waitFocus(client, id('appt-row-LAB-03'));
  await expect('Reception selection clears agenda status filter', () => hasValue(client, id('appt-filter-status'), 'All'));
  await expect('Checked-in reception row cannot prepare reschedule', async () => !(await exists(client, id('appt-reception-reschedule-LAB-03'))));
  await receptionRescheduleV12(client);
}

async function receptionRescheduleV12(client) {
  await choose(client, id('appt-reception-time'), '09:45');
  await click(client, id('appt-reception-reschedule-LAB-02'));
  await waitFocus(client, '#appt-editor-heading');
  await waitText(client, id('appt-original'), 'LAB-02');
  await waitText(client, id('appt-original'), '09:45');
  await expect('Reception review disabled while editor busy', () => evaluate(client, "document.querySelector('[data-testid=appt-reception-review-LAB-03]').disabled"));
  await click(client, id('appt-discard'));
  await waitText(client, id('appt-row-LAB-02'), '09:45');
  await choose(client, id('appt-reception-time'), '09:00');
}

async function appointmentCapacityV10(client, width) {
  await appointmentCapacitySeedV10(client, width);
  await receptionHandoverV11(client);
  await receptionNavigationV12(client);
  await appointmentCapacityDayV10(client);
}

async function appointmentCapacityUpdatedV10(client, width) {
  await waitExactText(client, id('appt-capacity-scheduled'), '1');
  await waitExactText(client, id('appt-capacity-checkedin'), '2');
  await waitExactText(client, id('appt-capacity-completed'), '2');
  await waitExactText(client, id('appt-capacity-cancelled'), '1');
  await waitText(client, id('appt-capacity-chair-1'), '135 booked minutes, 345 available minutes');
  await waitText(client, id('appt-capacity-chair-2'), '45 booked minutes, 435 available minutes');
  await geometry(client, width, 'Updated chair capacity');
}

async function appointmentFlow(client, width) {
  await nav(client, 'Appointments', id('appt-row-LAB-02'), width);
  await appointmentCapacityV10(client, width);
  await appointmentFiltersV7(client);
  await chairAvailabilityV7(client, width);
  await waitingListV7(client, width);
  await appointmentConflict(client);
  await appointmentSuccess(client);
  await appointmentDiscard(client);
  await geometry(client, width, 'Appointments after reschedule');
}


async function mobileProfile(client, width) {
  await choose(client, id('mobile-patient-status'), 'All');
  await click(client, id('mobile-patient-open-JD-1005'));
  await waitText(client, id('mobile-patient-profile'), 'Demo Patient E');
  await waitText(client, id('mobile-patient-profile'), 'JD-1005');
  await expect('Mobile detail omits phone token', async () => !(await hasText(client, id('mobile-patient-profile'), 'DEMO-1005')));
  await geometry(client, width, 'Mobile patient profile');
  await click(client, id('mobile-patient-profile-close'));
  await expect('Mobile profile closes', async () => !(await exists(client, id('mobile-patient-profile'))));
}

async function mobileMarkerV9(client, width) {
  await click(client, id('mobile-sync-review-marker'));
  await expect('Fictional marker has explicit review', () => exists(client, id('mobile-sync-marker-review')));
  await geometry(client, width, 'Queued fictional marker preview');
  await click(client, id('mobile-sync-review-close'));
  await expect('Closing marker review retains queue', async () => !(await exists(client, id('mobile-sync-marker-review'))));
  await click(client, id('mobile-sync-review-marker'));
  await click(client, id('mobile-sync-withdraw-marker'));
  await waitText(client, id('mobile-sync-stage'), 'Offline simulation only.');
  await click(client, id('mobile-sync-queue'));
  await waitText(client, id('mobile-sync-stage'), 'One fictional marker queued in memory.');
}

async function mobileResolveConflictV9(client, width) {
  await click(client, id('mobile-sync-reconnect-conflict'));
  await waitText(client, id('mobile-sync-stage'), 'Conflict requires a review decision.');
  await expect('Simulation shows conflicting fictional markers', () => exists(client, id('mobile-sync-conflict')));
  await geometry(client, width, 'Mobile conflict comparison');
  await click(client, id('mobile-sync-keep-remote'));
  await waitText(client, id('mobile-sync-stage'), 'Simulation resolved: retained remote marker.');
}

async function mobileSyncConflict(client, width) {
  await click(client, id('mobile-sync-offline'));
  await waitText(client, id('mobile-sync-stage'), 'Offline simulation only.');
  await click(client, id('mobile-sync-queue'));
  await waitText(client, id('mobile-sync-stage'), 'One fictional marker queued in memory.');
  await mobileMarkerV9(client, width);
  await mobileResolveConflictV9(client, width);
}

async function mobileSyncReset(client) {
  await click(client, id('mobile-sync-reset'));
  await waitText(client, id('mobile-sync-stage'), 'No demo simulation started.');
  await click(client, id('mobile-sync-offline'));
  await click(client, id('mobile-sync-queue'));
  await waitText(client, id('mobile-sync-stage'), 'One fictional marker queued in memory.');
}

async function appointmentCancellation(client, width) {
  await click(client, id('appt-cancel-LAB-04'));
  await waitText(client, id('appt-cancel-preview'), 'Review fictional cancellation');
  await click(client, id('appt-cancel-discard'));
  await waitText(client, id('appt-feedback'), 'Fictional cancellation discarded. The original slot is unchanged.');
  await waitText(client, id('appt-row-LAB-04'), 'Scheduled');
  await click(client, id('appt-cancel-LAB-04'));
  await click(client, id('appt-cancel-confirm'));
  await waitText(client, id('appt-row-LAB-04'), 'Cancelled');
  await geometry(client, width, 'Appointment cancellation');
}

async function sharedAppointmentPatient(client) {
  await labelled(client, id('appt-patient'), 'Shared patient selection has a label');
  await choose(client, id('appt-patient'), 'JD-1005');
  await choose(client, id('appt-time'), '15:00');
  await click(client, id('appt-book'));
  await waitText(client, '.agenda-list', 'Demo Patient E', 'Confirmed fictional registration used in appointment selection');
  await waitText(client, id('appt-history'), 'LAB-04', 'Cancellation recorded in history');
  await waitText(client, id('appt-history'), 'Cancelled', 'History displays cancelled status');
}
async function clinicalFlow(client, width) {
  await nav(client, 'Clinical concept', id('clinical-slot-1'), width);
  await labelled(client, id('clinical-category'), 'Clinical marker category has a label');
  await click(client, id('clinical-slot-1'));
  await choose(client, id('clinical-category'), 'ReviewMarker');
  await click(client, id('clinical-preview'));
  await waitText(client, id('clinical-draft'), 'Demonstration draft \u2014 not saved');
  await geometry(client, width, 'Clinical draft preview');
  await click(client, id('clinical-reset'));
  await waitText(client, id('clinical-draft'), 'No annotation preview.');
}

async function billingAdd(client) {
  await labelled(client, '#billing-item', 'Billing item has a label');
  await labelled(client, '#billing-qty', 'Billing quantity has a label');
  await choose(client, '#billing-item', 'T01');
  await choose(client, '#billing-qty', '2');
  await click(client, id('billing-add'));
  await waitText(client, '.billing-panel .draft-overview', 'NPR 1,000.00');
  await click(client, id('billing-preview'));
  await waitText(client, '#billing-preview-heading', 'Fictional draft review \u2014 not an invoice');
}



async function rejectBillingMutation(client) {
  await choose(client, '#billing-qty', '10');
  await click(client, id('billing-add'));
  await waitText(client, '.billing-panel .feedback', 'The total quantity of this item would exceed 10.');
  await waitText(client, id('billing-review-state'), 'Review complete');
  await waitText(client, '.billing-panel .draft-overview', 'NPR 1,000.00');
}
async function billingLifecycleV7(client, width) {
  await waitText(client, id('billing-review-state'), 'In review');
  await click(client, id('billing-review-complete'));
  await waitText(client, id('billing-review-state'), 'Review complete');
  await geometry(client, width, 'Fictional billing review complete');
  await rejectBillingMutation(client);
  await click(client, id('billing-review-reopen'));
  await waitText(client, id('billing-review-state'), 'In review');
  await click(client, id('billing-review-discard'));
  await waitText(client, id('billing-review-state'), 'Draft');
  await waitText(client, '.billing-panel .draft-overview', 'NPR 1,000.00');
}
async function billingFlow(client, width) {
  await nav(client, 'Billing concept', '#billing-heading', width);
  await billingAdd(client);
  await geometry(client, width, 'Billing draft preview');
  await billingLifecycleV7(client, width);
  await click(client, id('billing-preview'));
  await click(client, id('billing-review-complete'));
  await click(client, 'button[aria-label="Remove Consultation from draft"]');
  await waitText(client, '.billing-panel .draft-overview', 'NPR 0.00');
  await expect('Billing line removal closes stale preview', async () => !(await exists(client, '#billing-preview-heading')));
  await waitText(client, id('billing-review-state'), 'Draft');
}

async function billingAppointmentV8(client, width) {
  await labelled(client, id('billing-appointment-day'), 'Appointment billing day labelled');
  await expect('Checked-in appointment not eligible for billing', async () => !(await exists(client, id('billing-appointment-LAB-06'))));
  await expect('Scheduled appointment not eligible for billing', async () => !(await exists(client, id('billing-appointment-LAB-05'))));
  await click(client, id('billing-appointment-LAB-02'));
  await waitText(client, id('billing-appointment-preview'), 'NPR 1,500.00');
  await click(client, id('billing-appointment-discard'));
  await expect('Discard did not prepare draft', async () => !(await exists(client, id('billing-appointment-prepared-LAB-02'))));
  await click(client, id('billing-appointment-LAB-02'));
  await geometry(client, width, 'Completed appointment illustrative draft preview');
}

async function billingConfirmV8(client, width) {
  await click(client, id('billing-appointment-confirm'));
  await waitText(client, id('billing-appointment-prepared-LAB-02'), 'NPR 1,500.00');
  await waitText(client, id('billing-appointment-feedback'), 'No invoice or charge created');
  await expect('Prepared appointment cannot be selected again', async () => !(await exists(client, id('billing-appointment-LAB-02'))));
  await waitText(client, '.billing-panel .draft-overview', 'NPR 0.00');
  await geometry(client, width, 'Prepared fictional appointment draft');
}

async function billingNavigationV8(client, width) {
  await click(client, id('billing-appointment-LAB-01'));
  await waitText(client, id('billing-appointment-preview'), 'LAB-01');
  await nav(client, 'Mobile', '.mobile-workspace', width);
  await nav(client, 'Billing concept', '#billing-heading', width);
  await expect('Navigation discarded unconfirmed billing preview', async () => !(await exists(client, id('billing-appointment-preview'))));
  await expect('Navigation did not prepare unconfirmed appointment', async () => !(await exists(client, id('billing-appointment-prepared-LAB-01'))));
  await waitText(client, id('billing-appointment-prepared-LAB-02'), 'NPR 1,500.00');
  await waitText(client, id('billing-reconcile-status-LAB-02'), 'Reconciled');
}

async function billingReconcileNavigationV9(client, width) {
  await click(client, id('billing-reconcile-open-LAB-02'));
  await waitText(client, id('billing-reconcile-preview'), 'LAB-02');
  await nav(client, 'Mobile', '.mobile-workspace', width);
  await nav(client, 'Billing concept', '#billing-heading', width);
  await expect('Unconfirmed reconciliation discarded on navigation', async () => !(await exists(client, id('billing-reconcile-preview'))));
  await waitText(client, id('billing-reconcile-status-LAB-02'), 'Not reviewed');
}

async function billingReconcileV9(client, width) {
  await waitText(client, id('billing-reconcile-status-LAB-02'), 'Not reviewed');
  await click(client, id('billing-reconcile-open-LAB-02'));
  await waitText(client, id('billing-reconcile-preview'), 'LAB-02');
  await click(client, id('billing-reconcile-discard'));
  await waitText(client, id('billing-reconcile-status-LAB-02'), 'Not reviewed');
  await click(client, id('billing-reconcile-open-LAB-02'));
  await geometry(client, width, 'Illustrative billing reconciliation preview');
  await click(client, id('billing-reconcile-confirm'));
  await waitText(client, id('billing-reconcile-status-LAB-02'), 'Reconciled');
  await expect('Reconciled draft cannot be acknowledged twice', async () => !(await exists(client, id('billing-reconcile-open-LAB-02'))));
}

async function billingDailyCountsV10(client, eligible, prepared, reconciled, stale) {
  await waitExactText(client, id('billing-daily-eligible'), eligible);
  await waitExactText(client, id('billing-daily-prepared'), prepared);
  await waitExactText(client, id('billing-daily-reconciled'), reconciled);
  await waitExactText(client, id('billing-daily-stale'), stale);
}

async function billingDailyV10(client, width) {
  await billingDailyCountsV10(client, '1', '1', '1', '0');
  await waitExactText(client, id('billing-daily-prepared-total'), 'NPR 1,500.00');
  await waitExactText(client, id('billing-daily-reconciled-total'), 'NPR 1,500.00');
  await billingDailyInspectionV10(client, width);
  await billingDailyDayV10(client);
}

async function billingDailyInspectionV10(client, width) {
  await click(client, id('billing-daily-inspect'));
  await waitFocus(client, '#billing-daily-inspection-heading');
  await waitText(client, id('billing-daily-row-LAB-02'), 'Reconciled');
  await waitText(client, id('billing-daily-row-LAB-02'), 'NPR 1,500.00');
  await waitExactText(client, id('billing-attention-queue'), 'LAB-01: Awaiting fictional preparation');
  await geometry(client, width, 'Illustrative daily billing summary');
  await click(client, id('billing-daily-close'));
  await waitFocus(client, id('billing-daily-inspect'));
  await expect('Billing inspection closed', async () => !(await exists(client, id('billing-daily-inspection'))));
}
async function billingDailyDayV10(client) {
  await click(client, id('billing-daily-inspect'));
  await choose(client, id('billing-appointment-day'), '2026-12-28');
  await billingDailyCountsV10(client, '0', '0', '0', '0');
  await expect('Billing day change closes inspection', async () => !(await exists(client, id('billing-daily-inspection'))));
  await choose(client, id('billing-appointment-day'), '2026-12-27');
  await billingDailyCountsV10(client, '1', '1', '1', '0');
}
async function billingWorkflowV8(client, width) {
  await billingFlow(client, width);
  await billingAppointmentV8(client, width);
  await billingConfirmV8(client, width);
  await billingReconcileNavigationV9(client, width);
  await billingReconcileV9(client, width);
  await billingDailyV10(client, width);
  await billingNavigationV8(client, width);
}

async function adminPrintMediaV12(client) {
  await client.send('Emulation.setEmulatedMedia', { media: 'print' });
  try {
    await expect('Print media hides administration selectors and navigation', () => evaluate(client, "getComputedStyle(document.querySelector('.admin-controls')).display==='none' && getComputedStyle(document.querySelector('.preview-nav')).display==='none'"));
    await expect('Fictional aggregate report remains visible in print media', () => evaluate(client, "document.querySelector('[data-testid=admin-report]').getBoundingClientRect().width>0"));
  } finally {
    await client.send('Emulation.setEmulatedMedia', { media: '' });
  }
}

async function adminCountsV12(client) {
  await waitExactText(client, id('admin-total'), '6');
  await waitExactText(client, id('admin-scheduled'), '1');
  await waitExactText(client, id('admin-checkedin'), '2');
  await waitExactText(client, id('admin-completed'), '2');
  await waitExactText(client, id('admin-cancelled'), '1');
  await waitExactText(client, id('admin-attention'), '1');
  await waitExactText(client, id('admin-eligible'), '1');
  await waitExactText(client, id('admin-reconciled'), '1');
}

async function adminDayV12(client) {
  await labelled(client, id('admin-day'), 'Administration review day labelled');
  await choose(client, id('admin-day'), '2026-12-28');
  await waitExactText(client, id('admin-total'), '0');
  await waitExactText(client, id('admin-attention'), '0');
  await choose(client, id('admin-day'), '2026-12-27');
  await waitExactText(client, id('admin-total'), '6');
}

async function billingAndAdministrationV12(client, width) {
  await billingWorkflowV8(client, width);
  await nav(client, 'Administration', id('admin-report'), width);
  await adminCountsV12(client);
  await adminDayV12(client);
  await adminPrintMediaV12(client);
  await expect('Aggregate report omits fictional patient identifiers', () => evaluate(client, "!/(JD-|LAB-)/.test(document.querySelector('[data-testid=admin-report]').textContent)"));
}

async function administrationResetV12(client, width) {
  await nav(client, 'Administration', id('admin-report'), width);
  await waitExactText(client, id('admin-total'), '4');
  await waitExactText(client, id('admin-attention'), '1');
  await waitExactText(client, id('admin-reconciled'), '0');
}

async function resetBillingV8(client, width) {
  await nav(client, 'Billing concept', '#billing-heading', width);
  await expect('Agenda reset removes prepared appointment billing draft', async () => !(await exists(client, id('billing-appointment-prepared-LAB-02'))));
  await expect('Reset appointment no longer completed and not eligible for billing', async () => !(await exists(client, id('billing-appointment-LAB-02'))));
  await expect('Reset restores eligible seed completed appointment', () => exists(client, id('billing-appointment-LAB-01')));
  await billingDailyCountsV10(client, '1', '0', '0', '0');
  await waitExactText(client, id('billing-daily-prepared-total'), 'NPR 0.00');
}

async function reloadCheck(client, width) {
  await open(client, width, 'reset');
  await nav(client, 'Mobile', '.mobile-workspace', width);
  await searchMobile(client, 'JD-1005');
  await waitText(client, id('mobile-patient-count'), '0 results', 'Reload resets the shared fictional patient directory');
  await expect('No browser local/session data or service-worker registrations', () => evaluate(client,
    'localStorage.length===0 && sessionStorage.length===0 && navigator.serviceWorker.getRegistrations().then(registrations=>registrations.length===0)'));
}

async function registryWorkflow(client, width) {
  await cancellation(client);
  await confirmClinic(client);
  await clinicProfile(client, width);
  await clinicProfileScope(client);
}

async function mobileWorkflow(client, width) {
  await dailyMobileTasks(client, width);
  await dailyMobileNavigation(client);
  await mobileFlow(client, width);
  await mobileProfile(client, width);
  await mobileSyncConflict(client, width);
  await mobileSyncReset(client);
  await mobileLock(client);
  await verifyMobileReset(client);
}

async function schedulingWorkflow(client, width) {
  await appointmentFlow(client, width);
  await appointmentCancellation(client, width);
  await sharedAppointmentPatient(client);
  await connectedAppointmentV8(client, width);
}

async function fullWorkflow(client, width) {
  await open(client, width, 'start');
  await keyboardEntry(client, width);
  await registryWorkflow(client, width);
  await mobileWorkflow(client, width);
  await schedulingWorkflow(client, width);
  await clinicalFlow(client, width);
  await billingAndAdministrationV12(client, width);
  await sharedAgendaResetV8(client, width);
  await reloadCheck(client, width);
}

async function desktopGeometry(client) {
  const width = 1280;
  await open(client, width, 'overview');
  await nav(client, 'Mobile', '.mobile-workspace', width);
  await nav(client, 'Appointments', id('appt-row-LAB-02'), width);
  await nav(client, 'Clinical concept', id('clinical-slot-1'), width);
  await nav(client, 'Billing concept', '#billing-heading', width);
  await nav(client, 'Administration', id('admin-report'), width);
  await nav(client, 'Clinic', id('clinic-register'), width);
}

async function verifyComponentWorkflows(client) {
  await desktopGeometry(client);
  await fullWorkflow(client, 320);
}

async function verify(client) {
  await configure(client);
  if (publicMode) await verifyPublicSite(client, { origin, evaluate, expect, geometry, key, click });
  else await verifyComponentWorkflows(client);
  if (external.length) throw new Error(`External page requests: ${external.join(', ')}`);
  if (errors.length) throw new Error(`Browser runtime errors: ${errors.join(' | ')}`);
  record('No external page requests observed or permitted');
  record('No browser runtime errors observed');
  console.log(`PASS ${outcomes.length} bounded Chromium browser checks`);
}

function launchChrome(profile) {
  const chrome = spawn(process.env.CHROME_BIN || 'google-chrome', chromeArguments(profile), { stdio: 'ignore' });
  const state = { chrome, error: null };
  chrome.once('error', error => {
    state.error = error;
  });
  return state;
}

async function runChrome(profile) {
  const state = launchChrome(profile);
  let client;
  try {
    client = createClient(await connect(await pageEndpoint(await activePort(profile))));
    await verify(client);
  } catch (error) {
    throw state.error || error;
  } finally {
    await closeChrome(state.chrome, client);
  }
}

async function closeChrome(chrome, client) {
  client?.close();
  if (chrome.exitCode !== null || chrome.signalCode !== null || !chrome.pid) return;
  const closed = new Promise(resolve => chrome.once('close', resolve));
  chrome.kill('SIGTERM');
  await Promise.race([closed, delay(3000)]);
  if (chrome.exitCode === null && chrome.signalCode === null) chrome.kill('SIGKILL');
}

const profile = await mkdtemp(join(tmpdir(), 'jdc-v10-browser-'));
try {
  await runChrome(profile);
} catch (error) {
  console.error(`FAIL after ${outcomes.length} checks: ${error.message}`);
  process.exitCode = 1;
} finally {
  await rm(profile, { recursive: true, force: true, maxRetries: 3 });
}





