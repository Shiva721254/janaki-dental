// Bounded actual WASM UI verification: synthetic fixture host on loopback only.
import { spawn } from 'node:child_process';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join, resolve, sep } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';

const origin = 'http://127.0.0.1:18745';
const deadlineMs = 30_000;
const outcomes = [];
const blocked = [];
const errors = [];
const selectors = {
  patient: '.patient-list li', query: '#jdc-v14-patient-query', desktop: '.appointment-card',
  mobile: '.agenda-card', status: '.status-filter select', day: '#v14-clinic-date',
  totals: '.daily-summary dd'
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

function permitted(url, method = 'GET') {
  if (!['GET', 'HEAD'].includes(method)) return false;
  if (url.startsWith('data:') || url.startsWith(`blob:${origin}/`) || url === 'about:blank') return true;
  try {
    const target = new URL(url);
    const path = decodeURIComponent(target.pathname).toLowerCase();
    return target.origin === origin && path !== '/api' && !path.startsWith('/api/');
  } catch { return false; }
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
  if (message.method === 'Network.requestWillBeSent' && !permitted(message.params.request.url, message.params.request.method))
    blocked.push(message.params.request.url);
  if (message.method === 'Network.webSocketCreated') blocked.push(message.params.url);
  if (message.method === 'Runtime.exceptionThrown') errors.push(message.params.exceptionDetails.text);
  if (message.method === 'Runtime.consoleAPICalled' && message.params.type === 'error')
    errors.push(message.params.args.map(item => item.value ?? item.description ?? item.type).join(' ').slice(0, 1000));
}

async function configure(client) {
  await client.send('Page.enable');
  await client.send('Runtime.enable');
  await client.send('Network.enable');
  await client.send('Network.setCacheDisabled', { cacheDisabled: true });
  await client.send('Network.setBlockedURLs', { urls: [`${origin}/api`, `${origin}/api/*`, 'ws://*', 'wss://*'] });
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

async function fillRegistry(client, value) {
  const focused = await evaluate(client, `(() => { const el = document.querySelector(${quote(selectors.query)}); el.scrollIntoView(); el.focus(); return document.activeElement === el; })()`);
  if (!focused) throw new Error('Registry search could not receive focus');
  await key(client, 'a', 'KeyA', 65, 2);
  await key(client, 'Backspace', 'Backspace', 8);
  if (value) await client.send('Input.insertText', { text: value });
  await until('Registry input value', () => evaluate(client, `document.querySelector(${quote(selectors.query)}).value === ${quote(value)}`));
}

async function verifyInitial(client) {
  await expect(client, 'Actual WASM workspace initialized', has('h1', 'Clinic workspace'));
  await expect(client, 'Synthetic-only read-only disclosure', has('.workspace-header', 'not connected to a clinic'));
  await expect(client, 'Initial scoped registry has two rows', count(selectors.patient, 2));
  await expect(client, 'Initial appointment date has three desktop rows', count(selectors.desktop, 3));
  await expect(client, 'Initial appointment date has three mobile rows', count(selectors.mobile, 3));
  await expect(client, 'Initial status totals: 1/1/1/0', totals([1, 1, 1, 0]));
  await expect(client, 'Initial scoped unavailable patient desktop', has('.appointment-list', 'Patient details unavailable'));
  await expect(client, 'Initial scoped unavailable patient mobile', has('.agenda-list', 'Patient details unavailable'));
  await expect(client, 'Kathmandu 10:00 and first date', `${has('.agenda-list', '10:00')} && ${has('.agenda-date', '27 Dec 2026')}`);
}

async function verifyRegistry(client) {
  await fillRegistry(client, 'DEMO-002');
  await expect(client, 'Registry clinic-number search selects only B', `${count(selectors.patient, 1)} && ${has(selectors.patient, 'Synthetic Patient B')}`);
  await fillRegistry(client, 'not-a-demo-match');
  await expect(client, 'Registry no-match state', `${count(selectors.patient, 0)} && ${has('.registry-empty', 'No patients match')}`);
  await fillRegistry(client, '');
  await expect(client, 'Registry search reset', count(selectors.patient, 2));
}

async function verifyStatus(client) {
  await control(client, selectors.status, 'cancelled', 'change');
  await expect(client, 'Desktop cancelled status filters one row', `${count(selectors.desktop, 1)} && ${has(selectors.desktop, 'Cancelled')}`);
  await expect(client, 'Desktop filter does not alter shared date totals or mobile agenda', `${count(selectors.mobile, 3)} && ${totals([1, 1, 1, 0])}`);
  await control(client, selectors.status, 'no_show', 'change');
  await expect(client, 'Desktop no-match status', `${count(selectors.desktop, 0)} && ${has('.appointment-empty', 'No appointments match')}`);
  await control(client, selectors.status, '', 'change');
  await expect(client, 'Desktop status reset', count(selectors.desktop, 3));
}

async function verifyNextDay(client) {
  await control(client, selectors.day, 'next', 'change');
  await expect(client, 'Next day updates summary to 1/0/0/0', totals([1, 0, 0, 0]));
  await expect(client, 'Next day updates desktop date and chair', `${count(selectors.desktop, 1)} && ${has(selectors.desktop, 'Chair 3')}`);
  await expect(client, 'Next day updates mobile date and chair', `${count(selectors.mobile, 1)} && ${has(selectors.mobile, 'Chair 3')} && ${has('.agenda-date', '28 Dec 2026')}`);
  await control(client, selectors.day, 'first', 'change');
  await expect(client, 'Date reset restores both agendas and totals', `${count(selectors.desktop, 3)} && ${count(selectors.mobile, 3)} && ${totals([1, 1, 1, 0])}`);
}

async function viewport(client, width) {
  await client.send('Emulation.setDeviceMetricsOverride', { width, height: 844, deviceScaleFactor: 1, mobile: true });
  await expect(client, `${width}px CSS isolation active`, `getComputedStyle(document.querySelector('.workspace-grid')).display === 'grid' && getComputedStyle(document.querySelector('.agenda-list')).display === 'grid'`);
  await expect(client, `${width}px actual viewport and no horizontal overflow`, `innerWidth === ${width} && document.documentElement.scrollWidth <= document.documentElement.clientWidth`);
}

async function verifyBoundaries(client) {
  await expect(client, 'No service-worker registration or controller', `(async () => !!navigator.serviceWorker && !navigator.serviceWorker.controller && (await navigator.serviceWorker.getRegistrations()).length === 0)()`);
  await expect(client, 'No persistent browser storage entries', 'localStorage.length === 0 && sessionStorage.length === 0');
  if (blocked.length) throw new Error(`Blocked external, API or write requests: ${blocked.join(' | ')}`);
  if (errors.length) throw new Error(`Browser runtime errors: ${errors.join(' | ')}`);
  record('No external, API or write requests observed or permitted');
  record('No browser runtime errors observed');
}

async function verify(client) {
  await configure(client);
  await client.send('Page.navigate', { url: `${origin}/` });
  await verifyInitial(client);
  await verifyRegistry(client);
  await verifyStatus(client);
  await verifyNextDay(client);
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
    if (client) console.log(`Current synthetic UI: ${await evaluate(client, `document.querySelector('main')?.innerText.slice(0, 900)`).catch(() => '<unavailable>')}`);
    if (errors.length) console.log(`Runtime errors: ${errors.join(' | ')}`);
    throw state.error || error;
  }
  finally { await closeChrome(state.chrome, client); }
}

const temp = resolve(tmpdir());
const profile = await mkdtemp(join(temp, 'jdc-v14-browser-'));
try {
  await runChrome(profile);
} catch (error) {
  console.error(`FAIL after ${outcomes.length} checks: ${error.message}`);
  process.exitCode = 1;
} finally {
  if (!resolve(profile).startsWith(`${temp}${sep}jdc-v14-browser-`)) throw new Error('Rejected profile cleanup path');
  await rm(profile, { recursive: true, force: true, maxRetries: 3 });
}
