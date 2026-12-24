import test from "node:test";
import assert from "node:assert/strict";
import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import os from "node:os";
import { spawn } from "node:child_process";

const CSS_PATH = path.resolve("src/Janaki.Clinic.UI/wwwroot/css/clinic-ui.css");
const CHROME_CANDIDATES = [
  "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe",
  "C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe",
  "/usr/bin/google-chrome",
  "/usr/bin/chromium"
];

const BROWSER_EXE = CHROME_CANDIDATES.find((p) => fs.existsSync(p)) ?? null;

function startHarnessServer() {
  const css = fs.readFileSync(CSS_PATH, "utf8");
  const html = `<!doctype html><html lang="en"><head><meta charset="utf-8"/><meta name="viewport" content="width=device-width,initial-scale=1"/><title>WP07 A11y Harness</title><style>${css}</style></head><body>
    <a class="skip-link" href="#main-content">Skip to main content</a>
    <div class="clinic-shell">
      <header role="banner"><h1>Janaki Dental Clinic</h1></header>
      <section class="status-bar" role="status" aria-live="polite"><span class="badge badge-warn">Offline</span><button type="button" class="btn btn-secondary">Lock Screen</button></section>
      <nav class="nav-tabs" aria-label="Clinic workspace sections"><button type="button" class="btn" aria-current="page">Patients</button><button type="button" class="btn btn-secondary">Schedule</button></nav>
      <main id="main-content" tabindex="-1"><section class="grid-two"><div class="panel"><h2>Patient Search</h2><div class="field"><label for="q">Search</label><input id="q" type="search"/></div></div><div class="panel"><div class="alert alert-danger" role="alert">Visible Chair Conflict</div></div></section></main>
    </div></body></html>`;
  return new Promise((resolve) => {
    const server = http.createServer((_, res) => { res.writeHead(200, { "Content-Type": "text/html; charset=utf-8" }); res.end(html); });
    server.listen(0, "127.0.0.1", () => resolve({ server, url: `http://127.0.0.1:${server.address().port}` }));
  });
}

async function launchChrome(exe) {
  const userDataDir = fs.mkdtempSync(path.join(os.tmpdir(), "janaki-wp07-a11y-"));
  const proc = spawn(exe, ["--headless=new", "--disable-gpu", "--no-sandbox", "--remote-debugging-port=0", `--user-data-dir=${userDataDir}`, "about:blank"], { stdio: ["ignore", "pipe", "pipe"] });
  const wsUrl = await new Promise((resolve, reject) => {
    const t = setTimeout(() => reject(new Error("DevTools timeout")), 15000);
    proc.stderr.on("data", (d) => { const m = d.toString().match(/DevTools listening on (ws:\/\/[^\s]+)/); if (m) { clearTimeout(t); resolve(m[1]); } });
  });
  return { proc, wsUrl, userDataDir };
}

async function cdpSend(ws, id, method, params = {}, sessionId = undefined) {
  return await new Promise((resolve, reject) => {
    const onMsg = (ev) => {
      const m = JSON.parse(ev.data);
      if (m.id === id) { ws.removeEventListener("message", onMsg); m.error ? reject(new Error(m.error.message)) : resolve(m.result); }
    };
    ws.addEventListener("message", onMsg);
    ws.send(JSON.stringify(sessionId ? { id, method, params, sessionId } : { id, method, params }));
  });
}

test("Real headless Chromium verifies WP07 mobile (375px) & desktop (1280px) responsive layout, 44px touch targets & WCAG landmarks", { skip: !BROWSER_EXE }, async () => {
  const { server, url } = await startHarnessServer();
  const browser = await launchChrome(BROWSER_EXE);
  const ws = new WebSocket(browser.wsUrl);
  await new Promise((r) => ws.addEventListener("open", r, { once: true }));
  try {
    const targetId = (await cdpSend(ws, 1, "Target.createTarget", { url })).targetId;
    const sessionId = (await cdpSend(ws, 2, "Target.attachToTarget", { targetId, flatten: true })).sessionId;
    await new Promise((r) => setTimeout(r, 300));

    await cdpSend(ws, 3, "Emulation.setDeviceMetricsOverride", { width: 375, height: 812, deviceScaleFactor: 1, mobile: true }, sessionId);
    const mobile = (await cdpSend(ws, 4, "Runtime.evaluate", {
      expression: `({ overflow: document.documentElement.scrollWidth > 375, minBtnH: Math.min(...[...document.querySelectorAll('button')].map(b => b.getBoundingClientRect().height)), cols: getComputedStyle(document.querySelector('.grid-two')).gridTemplateColumns.split(' ').length, hasSkip: !!document.querySelector('.skip-link'), hasMain: !!document.querySelector('main#main-content'), hasAlert: !!document.querySelector('[role=\"alert\"]') })`,
      returnByValue: true
    }, sessionId)).result.value;
    assert.equal(mobile.overflow, false);
    assert.equal(mobile.minBtnH >= 44, true);
    assert.equal(mobile.cols, 1);
    assert.equal(mobile.hasSkip && mobile.hasMain && mobile.hasAlert, true);

    await cdpSend(ws, 5, "Emulation.setDeviceMetricsOverride", { width: 1280, height: 800, deviceScaleFactor: 1, mobile: false }, sessionId);
    const desktop = (await cdpSend(ws, 6, "Runtime.evaluate", {
      expression: `({ overflow: document.documentElement.scrollWidth > 1280, cols: getComputedStyle(document.querySelector('.grid-two')).gridTemplateColumns.split(' ').length })`,
      returnByValue: true
    }, sessionId)).result.value;
    assert.equal(desktop.overflow, false);
    assert.equal(desktop.cols, 2);
  } finally {
    try { await cdpSend(ws, 99, "Browser.close"); } catch { /* ignore */ }
    ws.close();
    browser.proc.kill();
    server.close();
    try { fs.rmSync(browser.userDataDir, { recursive: true, force: true, maxRetries: 5, retryDelay: 150 }); } catch { /* ignore */ }
  }
});
