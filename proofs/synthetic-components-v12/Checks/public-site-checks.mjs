import { chooseFictionalRequest, requestStillDisabled, privacyReached } from './public-request-walkthrough.mjs';
import { navigationDestinations } from './public-navigation-proof.mjs';
// Bounded public preview regression. Only the exact hosted loopback origin is accepted.
const routes = [
  { path: '/', title: 'Home', heading: 'Your smile deserves care.' },
  { path: '/Treatments', title: 'Treatments', heading: 'Treatments and pricing' },
  { path: '/Team', title: 'Team', heading: 'Our dental team' },
  { path: '/Contact', title: 'Contact', heading: 'Contact and opening hours' },
  { path: '/Request', title: 'Request a visit', heading: 'Request a visit' },
  { path: '/Privacy', title: 'Privacy', heading: 'Privacy in this preview' }
];
const brandTokens = {
  '--jdc-brand-eucalyptus': '#638b7c', '--jdc-brand-peach': '#d39a84',
  '--jdc-brand-wordmark': '#557d6e', '--jdc-brand-cream': '#fbf7f0',
  '--jdc-brand-sage': '#e2ebdf', '--jdc-ui-action': '#15574e', '--jdc-ui-ink': '#253e38'
};
const quote = value => JSON.stringify(value);
const label = (width, route) => `${width}px public ${route.title}`;

async function check(client, api, prefix, name, expression) {
  await api.expect(`${prefix}: ${name}`, () => api.evaluate(client, expression));
}

async function openRoute(client, api, width, route) {
  await client.send('Emulation.setDeviceMetricsOverride', { width, height: 900, deviceScaleFactor: 1, mobile: false });
  const url = api.origin + route.path;
  const response = await client.send('Page.navigate', { url });
  if (response.errorText) throw new Error(`Public navigation failed: ${response.errorText}`);
  await check(client, api, label(width, route), 'navigation complete', `location.href===${quote(url)} && document.readyState==='complete'`);
}

async function pageStructure(client, api, prefix, route) {
  await check(client, api, prefix, 'English language and exact title', `document.documentElement.lang==='en' && document.title===${quote(route.title + ' \u00b7 Janaki Dental Clinic')}`);
  await check(client, api, prefix, 'one visible matching main heading', `document.querySelectorAll('h1').length===1 && document.querySelector('main h1')?.textContent.trim()===${quote(route.heading)} && document.querySelector('main h1').getBoundingClientRect().width>0`);
  await check(client, api, prefix, 'main landmark and preview notice', "document.querySelectorAll('main').length===1 && !!document.querySelector('main#main[tabindex=\"-1\"]') && document.querySelector('.notice')?.textContent.includes('Synthetic preview only')");
  await check(client, api, prefix, 'labelled navigation, current page and noindex', `!!document.querySelector('nav[aria-label="Main navigation"]') && document.querySelectorAll('a[aria-current="page"]').length===1 && document.querySelector('a[aria-current="page"]').textContent.trim()===${quote(route.title)} && document.querySelector('meta[name=robots]')?.content==='noindex,nofollow'`);
}

async function checkBrand(client, api, prefix) {
  await check(client, api, prefix, 'named brand home link and loaded decorative logo', "!!document.querySelector('a.brand[aria-label=\"Janaki Dental Clinic home\"]') && ['/','/Index'].includes(new URL(document.querySelector('a.brand').href).pathname) && document.querySelector('.brand img')?.getAttribute('alt')==='' && document.querySelector('.brand img')?.getAttribute('src')==='/images/brand/website-header.svg' && document.querySelector('.brand img').naturalWidth===410");
  await check(client, api, prefix, 'approved brand and UI tokens', `Object.entries(${quote(brandTokens)}).every(([key,value])=>getComputedStyle(document.documentElement).getPropertyValue(key).trim().toLowerCase()===value)`);
  await check(client, api, prefix, 'all images have alt attributes and approved icon reference', "[...document.images].every(img=>img.hasAttribute('alt')) && !!document.querySelector('link[rel=icon][href=\"/images/brand/favicon.svg\"]')");
}

async function checkSkip(client, api, prefix) {
  await api.key(client, 'Tab', 'Tab', 9);
  await check(client, api, prefix, 'keyboard Tab reveals skip link and visible focus', "document.activeElement?.matches('a.skip[href=\"#main\"]') && document.activeElement.getBoundingClientRect().top>=0 && getComputedStyle(document.activeElement).outlineStyle!=='none'");
  await api.click(client, 'a.skip');
  await check(client, api, prefix, 'skip link activation focuses main', "location.hash==='#main' && document.activeElement===document.querySelector('main#main')");
}

const visibleFocus = "document.activeElement?.matches(':focus-visible') && parseFloat(getComputedStyle(document.activeElement).outlineWidth)>0 && getComputedStyle(document.activeElement).outlineStyle!=='none'";

async function checkSemantics(client, api, prefix) {
  await check(client, api, prefix, 'unique nonempty IDs and no positive tabindex', "(()=>{const ids=[...document.querySelectorAll('[id]')].map(e=>e.id);return ids.every(Boolean)&&new Set(ids).size===ids.length&&[...document.querySelectorAll('[tabindex]')].every(e=>e.tabIndex<=0)})()");
  await check(client, api, prefix, 'named navigation links and meaningful heading order', "[...document.querySelectorAll('nav a[href]')].every(e=>e.textContent.trim()||e.getAttribute('aria-label')) && (()=>{const levels=[...document.querySelectorAll('main h1,main h2,main h3,main h4,main h5,main h6')].map(e=>Number(e.tagName[1]));return levels[0]===1&&levels.every((n,i)=>i===0||n<=levels[i-1]+1)})()");
}

async function checkKeyboardHeader(client, api, prefix) {
  await api.key(client, 'Tab', 'Tab', 9);
  await check(client, api, prefix, 'fresh keyboard entry visibly focuses skip link', `document.activeElement?.matches('a.skip[href="#main"]') && ${visibleFocus}`);
  await api.key(client, 'Tab', 'Tab', 9);
  await check(client, api, prefix, 'second Tab visibly focuses named home brand link', `document.activeElement?.matches('a.brand[aria-label="Janaki Dental Clinic home"]') && ${visibleFocus}`);
  await api.key(client, 'Tab', 'Tab', 9, 8);
  await check(client, api, prefix, 'Shift+Tab returns to the visible skip link', `document.activeElement?.matches('a.skip[href="#main"]') && ${visibleFocus}`);
}

async function activateKeyboardSkip(client, api, prefix) {
  const key = { key: 'Enter', code: 'Enter', windowsVirtualKeyCode: 13 };
  await client.send('Input.dispatchKeyEvent', { type: 'keyDown', ...key, text: '\r', unmodifiedText: '\r' });
  await client.send('Input.dispatchKeyEvent', { type: 'keyUp', ...key });
  await check(client, api, prefix, 'actual Enter activates skip and moves focus to main', "location.hash==='#main' && document.activeElement===document.querySelector('main#main')");
}

async function checkPostSkipFocus(client, api, prefix) {
  const targets = "[...document.querySelectorAll('main a[href],main button,main input,main select,main textarea,footer a[href]')].filter(e=>e.tabIndex>=0&&!e.disabled&&e.getClientRects().length&&getComputedStyle(e).visibility==='visible')";
  await api.key(client, 'Tab', 'Tab', 9);
  await check(client, api, prefix, 'Tab after keyboard skip reaches first eligible main/footer control with visible focus', `document.activeElement===(${targets})[0] && ${visibleFocus} && (()=>{const r=document.activeElement.getBoundingClientRect();return r.bottom>0&&r.top<innerHeight&&r.right>0&&r.left<innerWidth})()`);
}

const inHorizontalViewport = "(()=>{const r=document.activeElement.getBoundingClientRect();return r.width>0&&r.left>=0&&r.right<=innerWidth+1&&r.bottom>0&&r.top<innerHeight})()";

async function tabToRequestField(client, api, selector) {
  for (let attempt = 0; attempt < 8; attempt++) {
    if (await api.evaluate(client, `document.activeElement?.matches(${quote(selector)})`)) return;
    await api.key(client, 'Tab', 'Tab', 9);
  }
}

async function checkRequestFocus(client, api, prefix, selector, name) {
  await tabToRequestField(client, api, selector);
  await check(client, api, prefix, `actual keyboard reaches ${name} with visible in-viewport focus`, `document.activeElement?.matches(${quote(selector)}) && ${visibleFocus} && ${inHorizontalViewport}`);
}

const requestValues = "JSON.stringify([...document.querySelectorAll('.request-form input:not([type=hidden]),.request-form select')].map(e=>e.value))";

async function checkRequestTraversal(client, api, prefix) {
  const before = await api.evaluate(client, requestValues);
  await checkRequestFocus(client, api, prefix, '#Treatment', 'treatment select');
  await checkRequestFocus(client, api, prefix, '#PreferredDate', 'date input');
  await checkRequestFocus(client, api, prefix, '#Contact', 'fictional contact select');
  await checkRequestFocus(client, api, prefix, '#OnBehalf', 'request type select');
  await checkRequestFocus(client, api, prefix, '.request-form .form-note a[href]', 'preview privacy link');
  await check(client, api, prefix, 'submission stays disabled and all example fields remain unchanged', `${requestValues}===${quote(before)} && document.querySelector('.request-form button[type=submit]').disabled`);
}

async function openRequestPrivacy(client, api, prefix) {
  const key = { key: 'Enter', code: 'Enter', windowsVirtualKeyCode: 13 };
  await client.send('Input.dispatchKeyEvent', { type: 'keyDown', ...key, text: '\r', unmodifiedText: '\r' });
  await client.send('Input.dispatchKeyEvent', { type: 'keyUp', ...key });
  await check(client, api, prefix, 'keyboard privacy link opens exact local privacy page', privacyReached);
}

async function requestWalkthroughV12(client, api, prefix, width, route) {
  const initial = await api.evaluate(client, requestValues);
  await checkRequestTraversal(client, api, prefix);
  await check(client, api, prefix, 'fictional example values can be selected locally', chooseFictionalRequest);
  await check(client, api, prefix, 'valid example remains unsubmitted', requestStillDisabled);
  await openRequestPrivacy(client, api, prefix);
  await openRoute(client, api, width, { ...route, path: `${route.path}?fresh-proof=1` });
  await check(client, api, prefix, 'fresh request restores initial example fields and stays disabled', `${requestValues}===${quote(initial)} && ${requestStillDisabled}`);
}

async function checkKeyboardRoute(client, api, width, route) {
  const prefix = label(width, route);
  await openRoute(client, api, width, { ...route, path: `${route.path}?keyboard-proof=1` });
  await checkKeyboardHeader(client, api, prefix);
  await activateKeyboardSkip(client, api, prefix);
  await checkPostSkipFocus(client, api, prefix);
  if (route.path === '/Request') await requestWalkthroughV12(client, api, prefix, width, route);
}

async function checkServiceCards(client, api, prefix) {
  await check(client, api, prefix, 'six service illustrations are decorative and paired with headings', "document.querySelectorAll('.service-card').length===6 && [...document.querySelectorAll('.service-card')].every(card=>card.querySelector('img')?.getAttribute('alt')==='' && !!card.querySelector('h3')?.textContent.trim())");
}

async function checkHero(client, api, prefix) {
  await check(client, api, prefix, 'exact 960x640 local hero renders with approved alternative text', "!!document.querySelector('.hero-media img[src=\"/images/janaki-consultation-concept.jpg\"]') && document.querySelector('.hero-media img').complete && document.querySelector('.hero-media img').naturalWidth===960 && document.querySelector('.hero-media img').naturalHeight===640 && document.querySelector('.hero-media img').alt==='Illustration of a smiling dentist and patient talking in a warm dental treatment room'");
  await check(client, api, prefix, 'fictional hero caption and high fetch priority', "document.querySelector('.hero-media figcaption')?.textContent.includes('AI-generated fictional consultation') && document.querySelector('.hero-media img').fetchPriority==='high'");
  await checkHeroTransfer(client, api, prefix);
}

async function checkHeroTransfer(client, api, prefix) {
  const expression = "performance.getEntriesByName(location.origin+'/images/janaki-consultation-concept.jpg').some(entry=>entry.encodedBodySize===70798 && entry.transferSize>=70798 && entry.transferSize<=80000)";
  await check(client, api, prefix, 'hero exact 70,798-byte encoded body and bounded transfer', expression);
  const bytes = await api.evaluate(client, "performance.getEntriesByName(location.origin+'/images/janaki-consultation-concept.jpg').map(entry=>({encodedBody:entry.encodedBodySize,transfer:entry.transferSize}))");
  console.log(`OBSERVED ${prefix} hero timing: ${JSON.stringify(bytes)}`);
  await checkInitialTransfer(client, api, prefix);
}

async function checkInitialTransfer(client, api, prefix) {
  const expression = "[...performance.getEntriesByType('navigation'),...performance.getEntriesByType('resource')].reduce((sum,entry)=>sum+entry.transferSize,0)";
  await check(client, api, prefix, 'initial viewport measured transfer within 200,000 bytes', `(${expression})>0 && (${expression})<=200000`);
  const measured = await api.evaluate(client, expression);
  console.log(`OBSERVED ${prefix} initial viewport transfer: ${measured} bytes (not a full lazy-scroll budget)`);
}

async function checkRequest(client, api, prefix) {
  await check(client, api, prefix, 'four fields and disabled submit remain within horizontal viewport', "(()=>{const controls=[...document.querySelectorAll('.request-form input:not([type=hidden]),.request-form select,.request-form button[type=submit]')];return controls.length===5&&controls.every(e=>{const r=e.getBoundingClientRect();return r.width>0&&r.left>=-1&&r.right<=innerWidth+1})})()");
  await check(client, api, prefix, 'request submission disabled and explicitly synthetic', "document.querySelector('.request-form button[type=submit]')?.disabled===true && document.querySelector('[role=status]')?.textContent.includes('Request submission is disabled') && document.querySelector('.form-note')?.textContent.includes('Example requests are not saved')");
  await check(client, api, prefix, 'four field labels and bounded date control', "[...document.querySelectorAll('.request-form input:not([type=hidden]), .request-form select')].length===4 && [...document.querySelectorAll('.request-form input:not([type=hidden]), .request-form select')].every(control=>control.required && [...control.labels].some(item=>item.textContent.trim())) && document.querySelector('.request-form input[type=date]')?.min==='2026-01-01' && document.querySelector('.request-form input[type=date]')?.max==='2099-12-31'");
  await check(client, api, prefix, 'only predefined synthetic select values', "JSON.stringify([...document.querySelector('#Treatment').options].map(option=>option.value))==='[\"\",\"exam-demo\",\"cleaning-demo\"]' && JSON.stringify([...document.querySelector('#Contact').options].map(option=>option.value))==='[\"\",\"0000000000\",\"0000000001\"]' && JSON.stringify([...document.querySelector('#OnBehalf').options].map(option=>option.value))==='[\"\",\"self\",\"other\"]'");
}

async function pageFeatures(client, api, prefix, route) {
  if (route.path === '/') await checkHero(client, api, prefix);
  if (route.path === '/' || route.path === '/Treatments') await checkServiceCards(client, api, prefix);
  if (route.path === '/Request') await checkRequest(client, api, prefix);
}

async function verifyRoute(client, api, width, route) {
  const prefix = label(width, route);
  await openRoute(client, api, width, route);
  await pageStructure(client, api, prefix, route);
  await checkBrand(client, api, prefix);
  await check(client, api, prefix, 'exact local navigation destinations', navigationDestinations);
  await api.geometry(client, width, `public ${route.title}`);
  await pageFeatures(client, api, prefix, route);
  await checkSkip(client, api, prefix);
  await checkSemantics(client, api, prefix);
  await checkKeyboardRoute(client, api, width, route);
}

export async function verifyPublicSite(client, api) {
  if (api.origin !== 'http://127.0.0.1:18744') throw new Error('Public proof only supports the isolated loopback origin');
  for (const width of [1280, 320]) {
    for (const route of routes) await verifyRoute(client, api, width, route);
  }
  await check(client, api, 'public preview', 'no browser local/session data or service-worker registrations', '(async()=>localStorage.length===0 && sessionStorage.length===0 && (await navigator.serviceWorker.getRegistrations()).length===0)()');
}


