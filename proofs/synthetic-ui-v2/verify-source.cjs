// Bounded source verification. Requires TypeScript (set TYPESCRIPT_MODULE when not on Node's path).
const ts = require(process.env.TYPESCRIPT_MODULE || 'typescript');
const { readFileSync, writeFileSync, existsSync } = require('node:fs');
const { join } = require('node:path');
const { Script } = require('node:vm');
const files = ['clinic-desktop.html', 'clinic-mobile.html', 'appointment-lab.html', 'verify-browser.cjs', 'verify-source.cjs'];
const implementation = line => line.trim() && !/^\s*(?:\/\/|\/\*|\*|\*\/)/.test(line) && !/^\s*[{}]\s*$/.test(line);
function functionName(node, source) {
  const name = node.name || node.parent?.name;
  return name ? name.getText(source) : '<anonymous>';
}
function countBody(node, source) {
  const text = node.body.getText(source);
  const content = ts.isBlock(node.body) ? text.slice(1, -1) : text;
  return content.split(/\r?\n/).filter(implementation).length;
}
function inspectFunction(node, source, methods) {
  if (!ts.isFunctionLike(node) || !node.body) return;
  const line = source.getLineAndCharacterOfPosition(node.getStart(source)).line + 1;
  methods.push({ name: functionName(node, source), line, lines: countBody(node, source) });
}
function inspectMethods(file, code) {
  const source = ts.createSourceFile(file, code, ts.ScriptTarget.Latest, true, ts.ScriptKind.JS);
  const methods = [];
  function walk(node) {
    inspectFunction(node, source, methods);
    ts.forEachChild(node, walk);
  }
  walk(source);
  return { functions: methods.length, overLimit: methods.filter(method => method.lines > 10) };
}
function staticMarkup(html) {
  const markup = html.split(/<script\b/i)[0];
  const ids = [...markup.matchAll(/\sid=["']([^"']+)["']/g)].map(match => match[1]);
  return { uniqueStaticIds: ids.length === new Set(ids).size,
    connectDenied: /connect-src\s+'none'/.test(html), formDenied: /form-action\s+'none'/.test(html) };
}
function inspectHtml(file, html) {
  const code = [...html.matchAll(/<script\b[^>]*>([\s\S]*?)<\/script>/gi)].map(match => match[1]).join('\n');
  new Script(code);
  return { file, syntax: true, ...staticMarkup(html), ...inspectMethods(file, code),
    commonNetworkStorageCalls: /\b(fetch|XMLHttpRequest|WebSocket|localStorage|sessionStorage|indexedDB)\s*(?:\(|\.)/.test(code) };
}
function inspectFile(file) {
  const text = readFileSync(join(__dirname, file), 'utf8');
  if (file.endsWith('.html')) return inspectHtml(file, text);
  new Script(text);
  return { file, syntax: true, ...inspectMethods(file, text) };
}
function main() {
  const optional = ['appointment-lab-tests.cjs'].filter(file => existsSync(join(__dirname, file)));
  const results = [...files, ...optional].map(inspectFile);
  writeFileSync(join(__dirname, 'source-smoke-results.json'), JSON.stringify(results, null, 2));
  console.log(JSON.stringify(results, null, 2));
  if (results.some(item => item.overLimit.length || item.uniqueStaticIds === false || item.commonNetworkStorageCalls || item.connectDenied === false || item.formDenied === false)) process.exitCode = 1;
}
main();
