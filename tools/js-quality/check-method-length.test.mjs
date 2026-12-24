import test from "node:test";
import assert from "node:assert/strict";
import { analyzeSource } from "./check-method-length.mjs";

function counts(source, filename = "sample.mjs") {
  return analyzeSource(source, filename).map((result) => result.lines);
}

function statements(count) {
  return Array.from({ length: count }, (_, index) => `  f(${index});`).join("\n");
}

test("ten physical implementation lines pass the threshold; eleven exceed it", () => {
  assert.deepEqual(counts(`function example() {\n${statements(10)}\n}`), [10]);
  assert.deepEqual(counts(`function example() {\n${statements(11)}\n}`), [11]);
});

test("signatures, blank lines, comments and standalone braces are excluded", () => {
  const source = `function f(\n x,\n y\n) {\n // comment\n\n if(x)\n {\n y(); // inline\n }\n /* other */\n return x;\n}`;
  assert.deepEqual(counts(source), [3]);
});

test("multiline expressions, inline comments and nested callbacks count", () => {
  const source = `const f = () => {\n return [1,2].map(\n x => {\n return x +\n 1;\n });\n};`;
  assert.deepEqual(counts(source), [5, 2]);
});

test("constructors, methods, getters, setters and expression arrows are visited", () => {
  const source = `class C { constructor() { this.x = 1; } get x() { return this.y; } set x(v) { this.y = v; } m() { return () => 1; } }`;
  assert.deepEqual(counts(source), [1, 1, 1, 1, 1]);
});

test("regex, template string and string containing brace or comment text remain code", () => {
  const source = 'function f() {\n const a = /[{}]/;\n const b = `// text\n value`;\n return "}";\n}';
  assert.deepEqual(counts(source), [4]);
});

test("standalone comments do not count but a line with a closing brace and code does", () => {
  assert.deepEqual(counts("function f() {\n if (x) {\n y();\n } else {\n z();\n }\n}"), [4]);
});

test("invalid syntax fails closed; CommonJS remains parseable", () => {
  assert.throws(() => counts("function broken( {"));
  assert.deepEqual(counts("module.exports = function () { return 1; };", "sample.cjs"), [1]);
});

test("CRLF does not change physical line counts", () => {
  assert.deepEqual(counts(`function f() {\r\n${statements(10).replaceAll("\n", "\r\n")}\r\n}`), [10]);
});

test("parenthesized arrow body and inline-commented nested brace lines count", () => {
  assert.deepEqual(counts("const f = () => (\n 1\n);"), [3]);
  assert.deepEqual(counts("function f() {\n if(x)\n { // inline\n y();\n }\n}"), [3]);
});
