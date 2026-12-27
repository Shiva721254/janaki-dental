// Exact destinations from the reviewed public Razor layout; no navigation or writes.
export const navigationDestinations = `(() => {
  const paths = [...document.querySelectorAll('nav[aria-label="Main navigation"] a[href]')].map(a => new URL(a.href));
  const expected = ['/', '/Treatments', '/Team', '/Contact', '/Request'];
  const privacy = new URL(document.querySelector('footer a[href]').href);
  return paths.length === expected.length && paths.every((u, i) => u.origin === location.origin &&
    (u.pathname === expected[i] || (i === 0 && u.pathname === '/Index')) && !u.search && !u.hash) &&
    privacy.origin === location.origin && privacy.pathname === '/Privacy' && !privacy.search && !privacy.hash;
})()`;
