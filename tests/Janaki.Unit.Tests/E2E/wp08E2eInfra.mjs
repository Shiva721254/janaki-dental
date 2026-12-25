// Live PG18 + Clinic API + Blazor WASM + Chromium E2E harness infrastructure (SS-STD-001 v1.0, <= 10 lines/fn).
import { execFileSync, spawn } from "node:child_process";
import crypto from "node:crypto";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";

const CHROME_PATHS = [
  "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe",
  "C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe",
  "/usr/bin/google-chrome",
  "/usr/bin/chromium"
];

export const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
export const findChromeExe = () => CHROME_PATHS.find((p) => fs.existsSync(p)) ?? null;

function decodeBase32(secret) {
  const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  const clean = secret.toUpperCase().replace(/[^A-Z2-7]/g, "");
  let bits = 0;
  let value = 0;
  const out = [];
  for (const ch of clean) {
    value = (value << 5) | alphabet.indexOf(ch);
    bits += 5;
    if (bits >= 8) { out.push((value >>> (bits - 8)) & 0xff); bits -= 8; }
  }
  return Buffer.from(out);
}

export function generateTotp(secretBase32, nowMs = Date.now()) {
  const step = Math.floor(nowMs / 30000);
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(step));
  const hmac = crypto.createHmac("sha256", decodeBase32(secretBase32)).update(counter).digest();
  const offset = hmac[hmac.length - 1] & 0x0f;
  const code = ((hmac.readUInt32BE(offset) & 0x7fffffff) % 1000000).toString();
  return code.padStart(6, "0");
}

export function createEphemeralReceiptKeyFiles(tempDir) {
  const passphrase = `synth-key-${crypto.randomBytes(8).toString("hex")}`;
  const { privateKey, publicKey } = crypto.generateKeyPairSync("ec", {
    namedCurve: "prime256v1",
    privateKeyEncoding: { type: "pkcs8", format: "pem", cipher: "aes-256-cbc", passphrase },
    publicKeyEncoding: { format: "jwk" }
  });
  return writeReceiptKeyArtifacts(tempDir, privateKey, publicKey, passphrase);
}

function writeReceiptKeyArtifacts(tempDir, privateKey, publicKey, passphrase) {
  const now = Date.now();
  const key = { key_id: "wp08-e2e-k1", public_jwk: { kty: "EC", crv: "P-256", x: publicKey.x, y: publicKey.y }, not_before_utc: new Date(now - 60000).toISOString(), expires_utc: new Date(now + 86400000).toISOString() };
  const manifestPath = path.join(tempDir, "manifest.json");
  const keyPath = path.join(tempDir, "key.pem");
  const passPath = path.join(tempDir, "key.pass");
  fs.writeFileSync(manifestPath, JSON.stringify({ active_key_id: "wp08-e2e-k1", keys: [key] }), "utf8");
  fs.writeFileSync(keyPath, privateKey, "utf8");
  fs.writeFileSync(passPath, passphrase, "utf8");
  return { manifestPath, keyPath, passPath };
}

const PG_MIGRATIONS = [
  ["deploy/postgres/init-clinic-db.sql", "01-init.sql"],
  ["src/Janaki.Modules.Patients/Migrations/0003_patients.sql", "02-patients.sql"],
  ["src/Janaki.Modules.Catalogue/Migrations/0003_catalogue.sql", "03-catalogue.sql"],
  ["src/Janaki.Modules.Appointments/Migrations/0003_appointments.sql", "04-appointments.sql"],
  ["src/Janaki.Modules.Access/Migrations/0003_sync_operation_log.sql", "05-sync.sql"],
  ["src/Janaki.Modules.Access/Migrations/0004_offline_recovery_challenge.sql", "06-recovery-challenge.sql"],
  ["src/Janaki.Modules.Access/Migrations/0005_offline_recovery_enrollment_intent.sql", "07-recovery-intent.sql"],
  ["src/Janaki.Modules.Access/Migrations/0006_offline_recovery_step_up.sql", "08-recovery-step-up.sql"],
  ["src/Janaki.Modules.Access/Migrations/0007_offline_recovery_candidate_reservation.sql", "09-recovery-reservation.sql"]
];

function buildPgDockerArgs(repoRoot, name, port) {
  const mounts = PG_MIGRATIONS.flatMap(([rel, dst]) => ["-v", `${path.resolve(repoRoot, rel)}:/docker-entrypoint-initdb.d/${dst}:ro`]);
  return [
    "run", "-d", "--rm", "--name", name, "-p", `127.0.0.1:${port}:5432`,
    "-e", "POSTGRES_DB=janaki_clinic_dev", "-e", "POSTGRES_USER=janaki_migrator", "-e", "POSTGRES_PASSWORD=synthetic-dev-only-migrator",
    ...mounts, "postgres:18-alpine"
  ];
}

export async function startPostgres18(repoRoot, port = 55432) {
  const name = `janaki-wp08-pg-${crypto.randomBytes(4).toString("hex")}`;
  execFileSync("docker", buildPgDockerArgs(repoRoot, name, port), { stdio: "pipe" });
  for (let i = 0; i < 40; i++) {
    try {
      execFileSync("docker", ["exec", name, "psql", "-U", "janaki_clinic_app", "-d", "janaki_clinic_dev", "-c", "SELECT 1 FROM patients.patient LIMIT 0; SELECT 1 FROM access.offline_recovery_candidate_reservation LIMIT 0;"], { stdio: "pipe" });
      return { name, connStr: `Host=127.0.0.1;Port=${port};Database=janaki_clinic_dev;Username=janaki_clinic_app;Password=synthetic-dev-clinic-app` };
    } catch { await sleep(500); }
  }
  throw new Error("Timed out waiting for PostgreSQL 18 container.");
}

export function stopPostgres18(name) {
  try { execFileSync("docker", ["rm", "-f", name], { stdio: "pipe" }); } catch {}
}

export async function waitForHealth(url, timeoutMs = 25000) {
  const end = Date.now() + timeoutMs;
  while (Date.now() < end) {
    try { if ((await fetch(url)).ok) return; } catch {}
    await sleep(300);
  }
  throw new Error(`API health timeout: ${url}`);
}

function exportDevHttpsCert(tempDir) {
  const pfxPath = path.join(tempDir, "dev-cert.pfx");
  const pfxPass = `dev-cert-${crypto.randomBytes(6).toString("hex")}`;
  execFileSync("dotnet", ["dev-certs", "https", "-ep", pfxPath, "-p", pfxPass], { stdio: "pipe" });
  return { pfxPath, pfxPass };
}

function buildClinicApiEnv({ port, connStr, dpDir, keys, cert, bootstrapToken }) {
  return {
    ...process.env, ASPNETCORE_ENVIRONMENT: "Development", ASPNETCORE_URLS: `https://127.0.0.1:${port}`,
    ASPNETCORE_Kestrel__Certificates__Default__Path: cert.pfxPath, ASPNETCORE_Kestrel__Certificates__Default__Password: cert.pfxPass,
    ConnectionStrings__ClinicDb: connStr, JANAKI_DATA_PROTECTION_KEYS_DIR: dpDir, JANAKI_BOOTSTRAP_TOKEN: bootstrapToken,
    Janaki__DevelopmentReceiptSigning__Enabled: "true", Janaki__DevelopmentReceiptSigning__ManifestPath: keys.manifestPath,
    Janaki__DevelopmentReceiptSigning__EncryptedKeyPath: keys.keyPath, Janaki__DevelopmentReceiptSigning__PasswordFilePath: keys.passPath
  };
}

export async function startClinicApi(opts) {
  process.env.NODE_TLS_REJECT_UNAUTHORIZED = "0";
  const cert = exportDevHttpsCert(opts.tempDir);
  const proc = spawn("dotnet", [opts.apiDll, "--webroot", opts.webRoot], { env: buildClinicApiEnv({ ...opts, cert }), stdio: ["ignore", "pipe", "pipe"] });
  let logs = "";
  proc.stdout.on("data", (d) => { logs += d.toString(); });
  proc.stderr.on("data", (d) => { logs += d.toString(); });
  await waitForHealth(`https://127.0.0.1:${opts.port}/health`);
  return { proc, baseUrl: `https://127.0.0.1:${opts.port}`, getLogs: () => logs };
}

export class CookieHttpClient {
  constructor(baseUrl) {
    this.baseUrl = baseUrl;
    this.cookies = new Map();
  }

  captureCookies(res) {
    for (const raw of res.headers.getSetCookie?.() ?? []) {
      const [pair] = raw.split(";");
      const idx = pair.indexOf("=");
      if (idx > 0) this.cookies.set(pair.slice(0, idx).trim(), pair.slice(idx + 1).trim());
    }
  }

  cookieHeader() {
    return [...this.cookies.entries()].map(([k, v]) => `${k}=${v}`).join("; ");
  }

  async fetchJson(method, relPath, body = null, csrf = null) {
    const headers = { Cookie: this.cookieHeader() };
    if (csrf) headers["X-CSRF-TOKEN"] = csrf;
    if (body !== null) headers["Content-Type"] = "application/json";
    const res = await fetch(`${this.baseUrl}${relPath}`, { method, headers, body: body !== null ? JSON.stringify(body) : undefined });
    this.captureCookies(res);
    const json = await res.json().catch(() => null);
    return { status: res.status, ok: res.ok, json };
  }

  async postWithCsrf(relPath, body) {
    const csrfRes = await this.fetchJson("GET", "/api/v1/auth/csrf");
    return await this.fetchJson("POST", relPath, body, csrfRes.json.token);
  }
}

export async function seedSyntheticClinicData(baseUrl, bootstrapToken) {
  const client = new CookieHttpClient(baseUrl);
  const boot = await client.postWithCsrf("/api/v1/auth/bootstrap-owner", { bootstrapToken, username: "owner.synth", displayName: "Synthetic Owner", initialPassword: "OwnerSynthPassword#2026!", initialDeviceId: "WP08-DESK-01", initialDeviceLabel: "WP08 Desk", initialDeviceIsShared: true });
  if (!boot.ok) throw new Error(`Bootstrap failed (${boot.status}): ${JSON.stringify(boot.json)}`);
  const { owner, initialDevice } = boot.json;
  const login = await client.postWithCsrf("/api/v1/auth/login", { username: "owner.synth", password: "OwnerSynthPassword#2026!", mfaCode: owner.recoveryCodes[0], isRecoveryCode: true, deviceId: initialDevice.deviceId, deviceCredential: initialDevice.deviceCredential });
  if (!login.ok) throw new Error(`Owner login failed (${login.status}): ${JSON.stringify(login.json)}`);
  return await createStaffAndCatalogue(client, owner, initialDevice);
}

async function createStaffAndCatalogue(client, owner, device) {
  const mfa = (delta) => generateTotp(owner.totpSecretBase32, Date.now() + delta);
  const admin = (await client.postWithCsrf("/api/v1/access/accounts", { username: "admin.synth", displayName: "Synth Admin", initialPassword: "AdminSynthPassword#2026!", roles: [4], stepUpMfaCode: mfa(-30000) })).json;
  const rec = (await client.postWithCsrf("/api/v1/access/accounts", { username: "rec.synth", displayName: "Synth Receptionist", initialPassword: "RecSynthPassword#2026!", roles: [1], stepUpMfaCode: mfa(0) })).json;
  const { den, asst } = await createDentistAndAssistantViaAdmin(client.baseUrl, admin, device);
  return { device, owner, admin, rec, den, asst };
}

async function createDentistAndAssistantViaAdmin(baseUrl, admin, device) {
  const adminClient = new CookieHttpClient(baseUrl);
  await adminClient.postWithCsrf("/api/v1/auth/login", { username: "admin.synth", password: "AdminSynthPassword#2026!", mfaCode: admin.recoveryCodes[0], isRecoveryCode: true, deviceId: device.deviceId, deviceCredential: device.deviceCredential });
  const mfa = (delta) => generateTotp(admin.totpSecretBase32, Date.now() + delta);
  const den = (await adminClient.postWithCsrf("/api/v1/access/accounts", { username: "den.synth", displayName: "Synth Dentist", initialPassword: "DenSynthPassword#2026!", roles: [2], stepUpMfaCode: mfa(-30000) })).json;
  const asst = (await adminClient.postWithCsrf("/api/v1/access/accounts", { username: "asst.synth", displayName: "Synth Assistant", initialPassword: "AsstSynthPassword#2026!", roles: [3], stepUpMfaCode: mfa(0) })).json;
  return { den, asst };
}

function dispatchCdp(pending, consoleLogs, listeners, raw) {
  const msg = JSON.parse(raw);
  if (msg.method === "Runtime.consoleAPICalled") consoleLogs.push(msg.params.args.map((a) => a.value ?? a.description).join(" "));
  if (msg.method === "Runtime.exceptionThrown") consoleLogs.push(msg.params.exceptionDetails?.exception?.description ?? msg.params.exceptionDetails?.text);
  if (msg.method && listeners.has(msg.method)) listeners.get(msg.method)(msg.params, msg.sessionId);
  if (!msg.id || !pending.has(msg.id)) return;
  const { resolve, reject } = pending.get(msg.id);
  pending.delete(msg.id);
  if (msg.error) reject(new Error(msg.error.message));
  else resolve(msg.result);
}

export class LiveCdpClient {
  constructor(ws, proc, userDataDir) {
    this.ws = ws;
    this.proc = proc;
    this.userDataDir = userDataDir;
    this.nextId = 1;
    this.pending = new Map();
    this.listeners = new Map();
    this.consoleLogs = [];
    ws.addEventListener("message", (ev) => dispatchCdp(this.pending, this.consoleLogs, this.listeners, ev.data));
  }

  onEvent(method, handler) {
    if (handler) this.listeners.set(method, handler);
    else this.listeners.delete(method);
  }

  static async launch(exe) {
    const userDataDir = fs.mkdtempSync(path.join(os.tmpdir(), "janaki-wp08-e2e-"));
    const args = ["--headless=new", "--disable-gpu", "--no-sandbox", "--ignore-certificate-errors", "--remote-debugging-port=0", `--user-data-dir=${userDataDir}`, "about:blank"];
    const proc = spawn(exe, args, { stdio: ["ignore", "pipe", "pipe"] });
    const wsUrl = await waitForDevToolsUrl(proc);
    const ws = new WebSocket(wsUrl);
    await new Promise((res, rej) => { ws.addEventListener("open", res, { once: true }); ws.addEventListener("error", rej, { once: true }); });
    return new LiveCdpClient(ws, proc, userDataDir);
  }

  send(method, params = {}, sessionId = undefined) {
    const id = this.nextId++;
    const payload = sessionId ? { id, method, params, sessionId } : { id, method, params };
    return new Promise((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      this.ws.send(JSON.stringify(payload));
    });
  }

  async evalAsync(sessionId, expression) {
    const res = await this.send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true }, sessionId);
    if (res.exceptionDetails) throw new Error(res.exceptionDetails.text + ": " + JSON.stringify(res.exceptionDetails.exception));
    return res.result?.value;
  }

  async close() {
    try { await this.send("Browser.close"); } catch {}
    this.ws.close();
    this.proc.kill();
    try { fs.rmSync(this.userDataDir, { recursive: true, force: true, maxRetries: 5, retryDelay: 150 }); } catch {}
  }
}

function waitForDevToolsUrl(proc) {
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error("DevTools timeout")), 15000);
    proc.stderr.on("data", (d) => {
      const m = d.toString().match(/DevTools listening on (ws:\/\/[^\s]+)/);
      if (m) { clearTimeout(timer); resolve(m[1]); }
    });
  });
}
