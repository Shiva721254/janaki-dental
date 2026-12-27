// Isolated browser smoke; run with Node and an installed Playwright module.
const { chromium } = require(process.env.PLAYWRIGHT_MODULE || 'playwright');
const { pathToFileURL } = require('node:url');
const { join } = require('node:path');
const { writeFileSync } = require('node:fs');
const pages = ['clinic-desktop.html', 'clinic-mobile.html', 'appointment-lab.html'];
const widths = [320, 360, 375, 768, 1280];
const results = [];
const report = (name, check, passed, details = '') => results.push({ name, check, passed, details });
function installGuards(context, page, external, errors) {
  page.on('pageerror', error => errors.push(error.message));
  page.on('request', request => { if (/^https?:/i.test(request.url())) external.push(request.url()); });
  return context.route(/^https?:\/\//i, route => route.abort());
}
async function openPage(context, name, width) {
  const page = await context.newPage({ viewport: { width, height: 900 } });
  const external = [], errors = [];
  await installGuards(context, page, external, errors);
  await page.goto(pathToFileURL(join(__dirname, name)).href);
  return { page, external, errors };
}
async function inspectLayout(page, name, width) {
  const sizes = await page.evaluate(() => ({ scroll: document.documentElement.scrollWidth, viewport: innerWidth }));
  report(name, `viewport ${width}px`, sizes.scroll <= sizes.viewport, sizes);
  report(name, `title ${width}px`, Boolean(await page.title()));
  await page.keyboard.press('Tab');
  const focus = await page.evaluate(() => document.activeElement?.textContent?.trim().slice(0, 100));
  report(name, `keyboard entry ${width}px`, Boolean(focus), focus);
}
async function inspectViewport(browser, name, width) {
  const context = await browser.newContext({ viewport: { width, height: 900 } });
  try {
    const { page, external, errors } = await openPage(context, name, width);
    await inspectLayout(page, name, width);
    report(name, `no external request ${width}px`, external.length === 0, external);
    report(name, `no page error ${width}px`, errors.length === 0, errors);
  } finally { await context.close(); }
}
async function desktopSearch(page) {
  await page.locator('[data-view="patients"]').click();
  await page.locator('#query').fill('JD-1001');
  await page.locator('#searchForm button[type="submit"]').click();
  report('desktop', 'patient search', await page.locator('#results').innerText().then(s => s.includes('Demo Patient A')));
  await page.locator('#clearSearch').click();
  report('desktop', 'clear patient search', !(await page.locator('#results').innerText()).includes('Demo Patient A'));
}
async function mobileSearch(page) {
  await page.locator('[data-view="patients"]').click();
  await page.locator('#patient-query').fill('JD-1001');
  await page.locator('#patient-form button[type="submit"]').click();
  report('mobile', 'patient search', (await page.locator('#patient-list').innerText()).includes('Demo Patient A'));
  await page.locator('#clear-patients').click();
  report('mobile', 'clear field', (await page.locator('#patient-query').inputValue()) === '');
}
async function appointmentConflict(page) {
  const initial = await page.locator('#agenda li').count();
  await page.locator('#conflict').click();
  await page.locator('#submit').click();
  report('appointments', 'overlap rejected', (await page.locator('#editorMessage').innerText()).includes('Conflict'));
  report('appointments', 'overlap leaves agenda unchanged', await page.locator('#agenda li').count() === initial);
  await page.locator('#boundary').click();
  await page.locator('#submit').click();
  report('appointments', 'invalid boundary rejected', (await page.locator('#agenda li').count()) === initial && Boolean(await page.locator('#editorMessage').innerText()));
  await page.locator('#reset').click();
  report('appointments', 'reset seed agenda', await page.locator('#agenda li').count() === initial);
}
async function runInteraction(browser, name, test) {
  const context = await browser.newContext({ viewport: { width: 768, height: 900 } });
  try {
    const { page, external, errors } = await openPage(context, name, 768);
    await test(page);
    report(name, 'interaction no external requests', external.length === 0, external);
    report(name, 'interaction no page errors', errors.length === 0, errors);
  } catch (error) { report(name, 'interaction', false, error.message); }
  finally { await context.close(); }
}
async function run(browser) {
  for (const name of pages) {
    for (const width of widths) await inspectViewport(browser, name, width);
  }
  await runInteraction(browser, pages[0], desktopSearch);
  await runInteraction(browser, pages[1], mobileSearch);
  await runInteraction(browser, pages[2], appointmentConflict);
}
async function main() {
  const browser = await chromium.launch({ headless: true, timeout: 15000 });
  try { await run(browser); }
  finally { await browser.close(); }
  const failed = results.filter(result => !result.passed);
  writeFileSync(join(__dirname, 'browser-smoke-results.json'), JSON.stringify({ results, failed: failed.length }, null, 2));
  console.log(JSON.stringify({ passed: results.length - failed.length, failed, total: results.length }, null, 2));
  if (failed.length) process.exitCode = 1;
}
main().catch(error => { console.error(error); process.exitCode = 1; });
