import { chooseFictionalRequest, requestStillDisabled, privacyReached } from './public-request-walkthrough.mjs';
import { navigationDestinations } from './public-navigation-proof.mjs';
// Bounded second-engine proof. No install or external page traffic is permitted.
import http from 'node:http';
import { spawn } from 'node:child_process';
import { setTimeout as delay } from 'node:timers/promises';

const origin = 'http://127.0.0.1:18744';
const driverOrigin = 'http://127.0.0.1:18745';
const routes = [
  { path: '/', title: 'Home', heading: 'Your smile deserves care.' },
  { path: '/Treatments', title: 'Treatments', heading: 'Treatments and pricing' },
  { path: '/Team', title: 'Team', heading: 'Our dental team' },
  { path: '/Contact', title: 'Contact', heading: 'Contact and opening hours' },
  { path: '/Request', title: 'Request a visit', heading: 'Request a visit' },
  { path: '/Privacy', title: 'Privacy', heading: 'Privacy in this preview' }
];
const traffic = { allowed: 0, blocked: 0, writes: 0, paths: new Set() };
let checks = 0;
const quote = value => JSON.stringify(value);

function expect(name, passed) {
  if (!passed) throw new Error(`FAIL Firefox ${name}`);
  checks++;
  console.log(`PASS Firefox ${name}`);
}

function parseTarget(value) {
  try {
    return new URL(value);
  } catch {
    return null;
  }
}

function denied(response, state, isApp) {
  if (isApp) state.writes++;
  else state.blocked++;
  response.writeHead(403, { 'Content-Type': 'text/plain', 'Connection': 'close' });
  response.end('Blocked by isolated read-only browser proof');
}

function forward(request, response, target) {
  const local = http.request({ hostname: '127.0.0.1', port: 18744, method: request.method, path: target.pathname + target.search }, incoming => {
    response.writeHead(incoming.statusCode, incoming.headers);
    incoming.pipe(response);
  });
  local.on('error', () => response.destroy());
  local.setTimeout(8000, () => local.destroy());
  local.end();
}

function proxyRequest(request, response, state) {
  const target = parseTarget(request.url);
  const isApp = target?.origin === origin && !target.username && !target.password;
  if (!isApp || !['GET', 'HEAD'].includes(request.method)) return denied(response, state, isApp);
  state.allowed++;
  state.paths.add(target.pathname + target.search);
  forward(request, response, target);
}

function blockTunnel(socket) {
  traffic.blocked++;
  socket.end('HTTP/1.1 403 Forbidden\r\nConnection: close\r\n\r\n');
}

async function startProxy() {
  const proxy = http.createServer((request, response) => proxyRequest(request, response, traffic));
  proxy.on('connect', (_, socket) => blockTunnel(socket));
  proxy.on('upgrade', (_, socket) => blockTunnel(socket));
  await new Promise((resolve, reject) => {
    proxy.once('error', reject);
    proxy.listen(0, '127.0.0.1', resolve);
  });
  return proxy;
}

function stopProxy(proxy) {
  proxy.closeAllConnections();
  return new Promise(resolve => proxy.close(resolve));
}

function startDriver() {
  const child = spawn('geckodriver', ['--host', '127.0.0.1', '--port', '18745', '--log', 'info'], { stdio: 'inherit', detached: true });
  child.once('error', error => console.error(`Firefox driver start failed: ${error.message}`));
  return child;
}

async function driverReady(driver) {
  for (let attempt = 0; attempt < 30; attempt++) {
    if (driver.exitCode !== null) throw new Error('Firefox driver exited before ready');
    const reply = await fetch(driverOrigin + '/status', { signal: AbortSignal.timeout(1000) }).catch(() => null);
    if (reply?.ok && (await reply.json()).value?.ready) return;
    await delay(250);
  }
  throw new Error('Firefox driver never became ready');
}

async function command(path, method = 'GET', body, timeout = 20000) {
  const options = { method, signal: AbortSignal.timeout(timeout), headers: { 'Content-Type': 'application/json' } };
  if (body !== undefined) options.body = JSON.stringify(body);
  const reply = await fetch(driverOrigin + path, options);
  const result = await reply.json();
  if (!reply.ok || result.value?.error) throw new Error(`WebDriver ${path}: ${result.value?.message ?? reply.status}`);
  return result.value;
}

function preferences(port) {
  return {
    'network.proxy.type': 1, 'network.proxy.http': '127.0.0.1', 'network.proxy.http_port': port,
    'network.proxy.ssl': '127.0.0.1', 'network.proxy.ssl_port': port,
    'network.proxy.no_proxies_on': '', 'network.proxy.allow_hijacking_localhost': true,
    'network.trr.mode': 5, 'network.dns.disablePrefetch': true, 'network.prefetch-next': false,
    'network.http.http3.enable': false, 'network.predictor.enabled': false, 'media.peerconnection.enabled': false,
    'network.captive-portal-service.enabled': false, 'network.connectivity-service.enabled': false,
    'browser.cache.disk.enable': false, 'browser.cache.memory.enable': false, 'accessibility.tabfocus': 7
  };
}

function startupPreferences() {
  return {
    'browser.startup.page': 0, 'browser.startup.homepage': 'about:blank',
    'startup.homepage_welcome_url': 'about:blank', 'startup.homepage_welcome_url.additional': '',
    'browser.shell.checkDefaultBrowser': false, 'browser.newtabpage.enabled': false,
    'datareporting.policy.dataSubmissionEnabled': false, 'datareporting.healthreport.uploadEnabled': false,
    'toolkit.telemetry.enabled': false, 'browser.discovery.enabled': false,
    'extensions.update.enabled': false, 'app.update.enabled': false
  };
}

async function startSession(port) {
  const options = { args: ['-headless'], prefs: { ...preferences(port), ...startupPreferences() } };
  if (process.env.JDC_FIREFOX_BIN) options.binary = process.env.JDC_FIREFOX_BIN;
  console.log('OBSERVED Firefox driver ready; creating isolated session (55-second bound)');
  const data = await command('/session', 'POST', { capabilities: { alwaysMatch: { browserName: 'firefox', 'moz:firefoxOptions': options } } }, 55000);
  if (!data.sessionId || data.capabilities?.browserName !== 'firefox') throw new Error('Expected Firefox WebDriver session');
  console.log(`OBSERVED Firefox ${data.capabilities.browserVersion}`);
  return '/session/' + data.sessionId;
}

async function evaluate(session, expression) {
  return command(session + '/execute/sync', 'POST', { script: `return (${expression});`, args: [] });
}

async function assertExpression(session, prefix, name, expression) {
  expect(prefix + ': ' + name, await evaluate(session, expression));
}

async function resize(session, desired) {
  await command(session + '/window/rect', 'POST', { width: desired, height: 900 });
  const dimensions = await evaluate(session, '({innerWidth,innerHeight})');
  const bounded = desired === 1280 ? dimensions.innerWidth >= 1200 && dimensions.innerWidth <= 1300
    : dimensions.innerWidth >= 450 && dimensions.innerWidth <= 600;
  expect(`bounded viewport observed ${dimensions.innerWidth}x${dimensions.innerHeight}`, bounded);
  return dimensions.innerWidth;
}

async function moveTo(session, route, width) {
  const path = route.path + '?firefox-proof=' + width;
  await command(session + '/url', 'POST', { url: origin + path });
  expect(`${width}px ${route.title} traversed local read-only proxy`, traffic.paths.has(path));
  await assertExpression(session, route.title, 'navigation complete', `location.href===${quote(origin + path)} && document.readyState==='complete'`);
}

async function checkStructure(session, prefix, route, width) {
  await assertExpression(session, prefix, 'English language and exact title', `document.documentElement.lang==='en' && document.title===${quote(route.title + ' · Janaki Dental Clinic')}`);
  await assertExpression(session, prefix, 'one visible matching main heading and preview notice', `document.querySelectorAll('h1').length===1 && document.querySelector('main h1')?.textContent.trim()===${quote(route.heading)} && document.querySelector('main h1').getBoundingClientRect().width>0 && document.querySelector('.notice')?.textContent.includes('Synthetic preview only')`);
  await assertExpression(session, prefix, 'named navigation, current page and noindex', `!!document.querySelector('nav[aria-label="Main navigation"]') && document.querySelectorAll('a[aria-current="page"]').length===1 && document.querySelector('a[aria-current="page"]')?.textContent.trim()===${quote(route.title)} && document.querySelector('meta[name=robots]')?.content==='noindex,nofollow'`);
  await assertExpression(session, prefix, 'actual viewport without document horizontal overflow', `innerWidth===${width} && document.documentElement.scrollWidth<=innerWidth+1`);
  await assertExpression(session, prefix, 'named logo loaded and alternative text attributes present', "!!document.querySelector('a.brand[aria-label=\"Janaki Dental Clinic home\"]') && document.querySelector('.brand img')?.naturalWidth===410 && [...document.images].every(img=>img.hasAttribute('alt'))");
}

async function pressKey(session, value) {
  const actions = [{ type: 'key', id: 'keyboard', actions: [{ type: 'keyDown', value }, { type: 'keyUp', value }] }];
  await command(session + '/actions', 'POST', { actions });
}

const visibleFocus = "document.activeElement?.matches(':focus-visible') && parseFloat(getComputedStyle(document.activeElement).outlineWidth)>0 && getComputedStyle(document.activeElement).outlineStyle!=='none'";
const focusInView = "(()=>{const r=document.activeElement.getBoundingClientRect();return r.bottom>0&&r.top<innerHeight&&r.right>0&&r.left<innerWidth})()";

async function checkKeyboard(session, prefix) {
  await pressKey(session, '\uE004');
  await assertExpression(session, prefix, 'actual Tab reaches visible skip link', `document.activeElement?.matches('a.skip[href="#main"]') && ${visibleFocus} && ${focusInView}`);
  await pressKey(session, '\uE007');
  await assertExpression(session, prefix, 'actual Enter focuses main', "location.hash==='#main' && document.activeElement===document.querySelector('main#main')");
  await pressKey(session, '\uE004');
  await assertExpression(session, prefix, 'Tab after skip reaches visible main/footer control', `document.activeElement?.matches('main a[href],main button,main input,main select,footer a[href]') && ${visibleFocus} && ${focusInView}`);
}

const requestValues = "JSON.stringify([...document.querySelectorAll('.request-form input:not([type=hidden]),.request-form select')].map(e=>e.value))";
const inHorizontalViewport = "(()=>{const r=document.activeElement.getBoundingClientRect();return r.width>0&&r.left>=-1&&r.right<=innerWidth+1})()";

async function tabToRequestField(session, selector) {
  for (let attempt = 0; attempt < 12; attempt++) {
    if (await evaluate(session, `document.activeElement?.matches(${quote(selector)})`)) return;
    await pressKey(session, '\uE004');
  }
}

async function checkRequestFocus(session, prefix, selector, name) {
  await tabToRequestField(session, selector);
  await assertExpression(session, prefix, `actual keyboard reaches ${name} with visible in-viewport focus`, `document.activeElement?.matches(${quote(selector)}) && ${visibleFocus} && ${focusInView} && ${inHorizontalViewport}`);
}

async function checkRequestTraversal(session, prefix) {
  const before = await evaluate(session, requestValues);
  await checkRequestFocus(session, prefix, '#Treatment', 'treatment select');
  await checkRequestFocus(session, prefix, '#PreferredDate', 'date input');
  await checkRequestFocus(session, prefix, '#Contact', 'fictional contact select');
  await checkRequestFocus(session, prefix, '#OnBehalf', 'request type select');
  await checkRequestFocus(session, prefix, '.request-form .form-note a[href]', 'preview privacy link');
  await assertExpression(session, prefix, 'submission stays disabled and all example fields remain unchanged', `${requestValues}===${quote(before)} && document.querySelector('.request-form button[type=submit]').disabled`);
}

async function checkFeatures(session, prefix, route) {
  if (route.path === '/') await assertExpression(session, prefix, 'approved hero dimensions and alternative text', "document.querySelector('.hero-media img')?.naturalWidth===960 && document.querySelector('.hero-media img')?.naturalHeight===640 && document.querySelector('.hero-media img')?.alt==='Illustration of a smiling dentist and patient talking in a warm dental treatment room'");
  if (route.path === '/Request') await assertExpression(session, prefix, 'four fields and disabled submit remain within horizontal viewport', "(()=>{const controls=[...document.querySelectorAll('.request-form input:not([type=hidden]),.request-form select,.request-form button[type=submit]')];return controls.length===5&&controls.every(e=>{const r=e.getBoundingClientRect();return r.width>0&&r.left>=-1&&r.right<=innerWidth+1})})()");
  if (route.path === '/Request') await assertExpression(session, prefix, 'four labelled controls and submission disabled', "document.querySelector('.request-form button[type=submit]')?.disabled===true && [...document.querySelectorAll('.request-form input:not([type=hidden]),.request-form select')].length===4 && [...document.querySelectorAll('.request-form input:not([type=hidden]),.request-form select')].every(e=>e.required&&[...e.labels].some(l=>l.textContent.trim()))");
}

async function openRequestPrivacy(session, prefix) {
  await pressKey(session, '\uE007');
  for (let attempt = 0; attempt < 30; attempt++) {
    if (await evaluate(session, privacyReached).catch(() => false)) break;
    await delay(200);
  }
  await assertExpression(session, prefix, 'keyboard privacy link opens exact local privacy page', privacyReached);
}

async function requestWalkthroughV12(session, prefix, route, width) {
  const initial = await evaluate(session, requestValues);
  await checkRequestTraversal(session, prefix);
  await assertExpression(session, prefix, 'fictional example values can be selected locally', chooseFictionalRequest);
  await assertExpression(session, prefix, 'valid example remains unsubmitted', requestStillDisabled);
  await openRequestPrivacy(session, prefix);
  await moveTo(session, route, width);
  await assertExpression(session, prefix, 'fresh request restores initial example fields and stays disabled', `${requestValues}===${quote(initial)} && ${requestStillDisabled}`);
}

async function verifyRoute(session, route, width) {
  const prefix = `${width}px ${route.title}`;
  await moveTo(session, route, width);
  await checkStructure(session, prefix, route, width);
  await assertExpression(session, prefix, 'exact local navigation destinations', navigationDestinations);
  await checkFeatures(session, prefix, route);
  await checkKeyboard(session, prefix);
  if (route.path === '/Request') await requestWalkthroughV12(session, prefix, route, width);
}

async function verify(session) {
  for (const desired of [1280, 480]) {
    const width = await resize(session, desired);
    for (const route of routes) await verifyRoute(session, route, width);
  }
  await assertExpression(session, 'browser', 'no local/session storage', 'localStorage.length===0 && sessionStorage.length===0');
  expect('no non-read-only app requests attempted', traffic.writes === 0);
  expect('requests forwarded only to fixed loopback origin', traffic.allowed >= 12);
  console.log(`OBSERVED Firefox ${traffic.allowed} GET/HEAD app requests; ${traffic.blocked} non-app proxy attempts blocked (browser background attempts not attributed to page traffic)`);
}

function stopDriver(driver) {
  if (!driver?.pid || driver.exitCode !== null) return;
  try {
    process.kill(-driver.pid, 'SIGTERM');
  } catch (error) {
    console.error(`Firefox driver cleanup: ${error.message}`);
  }
}

const proxy = await startProxy();
let driver;
let session;
try {
  driver = startDriver();
  await driverReady(driver);
  session = await startSession(proxy.address().port);
  await verify(session);
  console.log(`PASS ${checks} bounded Firefox browser checks`);
} finally {
  if (session) await command(session, 'DELETE').catch(error => console.error(`Firefox cleanup: ${error.message}`));
  stopDriver(driver);
  await stopProxy(proxy);
}


