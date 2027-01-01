// Opens the staff app without internet by keeping the program files only.
// Patient data is never stored here: requests to /api and /health always go to the server.
self.importScripts('./service-worker-assets.js');

const CACHE_PREFIX = 'janaki-app-shell-';
const CACHE_NAME = `${CACHE_PREFIX}${self.assetsManifest.version}`;
const INCLUDED = [/\.dll$/, /\.pdb$/, /\.wasm$/, /\.html$/, /\.js$/, /\.json$/, /\.css$/, /\.woff2?$/, /\.png$/, /\.svg$/, /\.ico$/, /\.dat$/, /\.webmanifest$/];
const EXCLUDED = [/^service-worker\.js$/];
const SERVER_ONLY = [/^\/api(\/|$)/i, /^\/health(\/|$)/i];

self.addEventListener('install', event => event.waitUntil(storeAppShell()));
self.addEventListener('activate', event => event.waitUntil(removeOldShells()));
self.addEventListener('fetch', event => {
  const url = new URL(event.request.url);
  const isShellRequest = event.request.method === 'GET'
    && url.origin === self.location.origin
    && !SERVER_ONLY.some(pattern => pattern.test(url.pathname));
  if (isShellRequest) event.respondWith(answerFromShell(event.request));
});

async function storeAppShell() {
  const requests = self.assetsManifest.assets
    .filter(asset => INCLUDED.some(pattern => pattern.test(asset.url)))
    .filter(asset => !EXCLUDED.some(pattern => pattern.test(asset.url)))
    .map(asset => new Request(asset.url, { integrity: asset.hash, cache: 'no-cache' }));
  const cache = await caches.open(CACHE_NAME);
  await cache.addAll(requests);
}

async function removeOldShells() {
  const names = await caches.keys();
  const old = names.filter(name => name.startsWith(CACHE_PREFIX) && name !== CACHE_NAME);
  await Promise.all(old.map(name => caches.delete(name)));
}

async function answerFromShell(request) {
  const cache = await caches.open(CACHE_NAME);
  const key = request.mode === 'navigate' ? 'index.html' : request;
  return (await cache.match(key)) ?? fetch(request);
}
