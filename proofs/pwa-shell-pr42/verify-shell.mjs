// Review-only synthetic PWA shell browser harness. Never starts an app or connects to a live service.
import assert from 'node:assert/strict';
import { mkdir, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { join } from 'node:path';
import { chromium } from 'playwright';

const source = '26b2c8e6ff1c96fb466a2e251d5c93ed15a40d23';
const sizes = [[320,844], [360,844], [375,844], [768,1024], [1280,1000]];
const allowedStatic = /^\/(?:_framework\/[^?#]+|images\/brand\/[^?#]+|css\/brand-(?:shell|tokens)\.css|manifest\.webmanifest)?$/;
const icuName = /^\/_framework\/icudt_(?:CJK|EFIGS|no_CJK)\.[a-z0-9]+\.dat$/;

function parseOrigin(raw) {
  const url = new URL(raw ?? 'invalid');
  assert.equal(url.protocol, 'http:', 'Synthetic loopback HTTP only');
  assert.equal(url.hostname, '127.0.0.1', 'Synthetic IPv4 loopback only');
  assert.ok(Number(url.port) >= 1024 && Number(url.port) <= 65535, 'Dedicated high port required');
  assert.equal(url.href, `${url.origin}/`, 'No credentials, path, query, or fragment');
  assert.equal(process.argv[3], '--confirm-disposable-synthetic', 'Confirm independently verified disposable environment');
  return url.origin;
}

function isAllowed(request, origin) {
  const url = new URL(request.url());
  return url.origin === origin && !url.search && allowedStatic.test(url.pathname)
    && ['GET', 'HEAD'].includes(request.method());
}

function networkDiagnostics(page, diagnostics) {
  page.on('pageerror', () => diagnostics.pageErrors++);
  page.on('console', message => { if (message.type() === 'error') diagnostics.consoleErrors++; });
  page.on('requestfailed', request => diagnostics.failedRequests.push(new URL(request.url()).pathname));
  page.on('response', response => recordResponse(response, diagnostics));
}

function recordResponse(response, diagnostics) {
  const path = new URL(response.url()).pathname;
  if (response.status() >= 400) diagnostics.httpErrors.push({ path, status: response.status() });
  if (icuName.test(path)) diagnostics.icu.push({ path, status: response.status(), contentType: response.headers()['content-type'] });
}

async function guardRequests(context, origin, diagnostics) {
  await context.route('**/*', async route => {
    if (isAllowed(route.request(), origin)) return route.continue();
    diagnostics.blockedRequests++;
    return route.abort('blockedbyclient');
  });
}

function readShell() {
  const logo = document.querySelector('.brand-shell-logo');
  const shell = document.querySelector('main.brand-shell');
  return { loaded: logo?.complete && logo?.naturalWidth > 0, alt: logo?.getAttribute('alt'),
    width: logo?.getBoundingClientRect().width, height: logo?.getBoundingClientRect().height,
    overflow: Math.max(document.body.scrollWidth, document.documentElement.scrollWidth) > innerWidth,
    title: shell?.querySelector('h1')?.textContent?.trim(), headings: shell?.querySelectorAll('h1').length,
    background: getComputedStyle(document.body).backgroundColor, loadingGone: !document.querySelector('.brand-loading') };
}

function verifyShell(shell) {
  assert.equal(shell.loaded, true, 'Logo did not hydrate/load');
  assert.equal(shell.alt, '', 'Expected decorative logo');
  assert.ok(shell.width > 0 && shell.height > 0);
  assert.equal(shell.overflow, false);
  assert.equal(shell.title, 'Janaki Dental Clinic');
  assert.equal(shell.headings, 1);
  assert.equal(shell.background, 'rgb(251, 247, 240)');
  assert.equal(shell.loadingGone, true);
}

function verifyManifest(manifest) {
  assert.equal(manifest.name, 'Janaki Dental Clinic Staff');
  assert.equal(manifest.short_name, 'Janaki Clinic');
  assert.equal(manifest.start_url, '/');
  assert.equal(manifest.display, 'standalone');
  assert.equal(manifest.background_color, '#FBF7F0');
  assert.equal(manifest.theme_color, '#15574E');
  assert.deepEqual(manifest.icons, [expectedIcon('light-192', 192, 'any'), expectedIcon('light-512', 512, 'any'), expectedIcon('maskable-512', 512, 'maskable')]);
}

function expectedIcon(name, size, purpose) {
  return { src: `images/brand/app-icon-${name}.png`, sizes: `${size}x${size}`, type: 'image/png', purpose };
}

async function readManifest(page) {
  return page.evaluate(async () => {
    const response = await fetch('/manifest.webmanifest', { cache: 'no-store' });
    if (!response.ok) throw new Error('Manifest response failed');
    return response.json();
  });
}

function verifyDiagnostics(diagnostics) {
  assert.equal(diagnostics.blockedRequests, 0, 'Unexpected external/API/non-static request attempted');
  assert.equal(diagnostics.pageErrors, 0);
  assert.equal(diagnostics.consoleErrors, 0);
  assert.deepEqual(diagnostics.failedRequests, []);
  assert.deepEqual(diagnostics.httpErrors, []);
  for (const asset of diagnostics.icu) {
    assert.ok(asset.status >= 200 && asset.status < 300);
    assert.match(asset.contentType ?? '', /^application\/octet-stream(?:;|$)/i);
  }
}

async function inspectPage(page, origin, result, output) {
  await page.goto(`${origin}/`, { waitUntil: 'domcontentloaded', timeout: 30000 });
  await page.locator('main.brand-shell h1').waitFor({ state: 'visible', timeout: 30000 });
  await page.waitForFunction(() => document.querySelector('.brand-shell-logo')?.naturalWidth > 0);
  result.shell = await page.evaluate(readShell);
  verifyShell(result.shell);
  verifyManifest(await readManifest(page));
  await page.screenshot({ path: join(output, `staff-shell-${result.w}.png`), fullPage: true });
  verifyDiagnostics(result.diagnostics);
}

async function inspectViewport(browser, origin, [w, h], output) {
  const result = { w, h, status: 'NOT RUN', diagnostics: { blockedRequests: 0, pageErrors: 0, consoleErrors: 0, failedRequests: [], httpErrors: [], icu: [] } };
  const context = await browser.newContext({ viewport: { width: w, height: h }, serviceWorkers: 'block' });
  try {
    await inspectContext(context, origin, result, output);
    result.status = 'PASS';
  } catch (error) { result.status = 'FAIL'; result.failure = error.message; }
  finally { await context.close(); }
  return result;
}

async function inspectContext(context, origin, result, output) {
  await guardRequests(context, origin, result.diagnostics);
  const page = await context.newPage();
  networkDiagnostics(page, result.diagnostics);
  await inspectPage(page, origin, result, output);
}

// Invocation deliberately requires an explicit synthetic-loopback confirmation. Source-to-publish proof is separate.
const origin = parseOrigin(process.argv[2]);
const output = fileURLToPath(new URL(`./evidence-${new Date().toISOString().replace(/[:.]/g, '-')}/`, import.meta.url));
await mkdir(output, { recursive: false });
const browser = await chromium.launch({ headless: true });
const results = [];
try {
  for (const size of sizes) results.push(await inspectViewport(browser, origin, size, output));
  await writeFile(join(output, 'results.json'), JSON.stringify({ intendedSource: source, sourceToPublishIndependentlyVerified: false,
    browser: browser.version(), syntheticLoopbackOnly: true, serviceWorkersBlocked: true, results,
    icuObservation: results.some(result => result.diagnostics.icu.length) ? 'OBSERVED; see recorded response results' : 'NOT RUN - no request observed',
    actualZoomForcedColorsScreenReaderInstalledDeviceOffline: 'NOT RUN' }, null, 2), { flag: 'wx' });
} finally { await browser.close(); }
if (results.some(result => result.status !== 'PASS')) process.exitCode = 1;
