import { parse } from "acorn";
import { execFileSync } from "node:child_process";
import { readFileSync } from "node:fs";
import { fileURLToPath, pathToFileURL } from "node:url";
import { resolve } from "node:path";

const MAX_IMPLEMENTATION_LINES = 10;
const FUNCTION_TYPES = new Set(["FunctionDeclaration", "FunctionExpression", "ArrowFunctionExpression"]);
const ROOT = fileURLToPath(new URL("../../", import.meta.url));

function findFunctions(node, results = []) {
  if (!node || typeof node !== "object") return results;
  if (FUNCTION_TYPES.has(node.type)) results.push(node);
  for (const value of Object.values(node)) {
    if (Array.isArray(value)) value.forEach((child) => findFunctions(child, results));
    else if (value?.type) findFunctions(value, results);
  }
  return results;
}

function bodyTokens(node, tokens) {
  const body = node.body;
  const isBlock = body.type === "BlockStatement";
  const start = isBlock ? body.start + 1 : body.start;
  const end = isBlock ? body.end - 1 : body.end;
  return tokens.filter((token) => token.start >= start && token.end <= end && token.end > token.start);
}

function addTokenLines(lines, token, source) {
  const segments = source.slice(token.start, token.end).split(/\r?\n/);
  for (const [index, segment] of segments.entries()) {
    if (!segment.trim()) continue;
    const line = token.loc.start.line + index;
    const braceOnly = token.type.label === "{" || token.type.label === "}";
    const entries = lines.get(line) ?? [];
    entries.push(braceOnly);
    lines.set(line, entries);
  }
}

function markInlineComments(lines, comments) {
  for (const comment of comments) {
    const tokensOnLine = lines.get(comment.loc.start.line);
    if (tokensOnLine) tokensOnLine.push(false);
  }
}

function implementationLineCount(node, tokens, comments, source) {
  const lines = new Map();
  for (const token of bodyTokens(node, tokens)) addTokenLines(lines, token, source);
  markInlineComments(lines, bodyTokens(node, comments));
  return [...lines.values()].filter((entries) => entries.length !== 1 || !entries[0]).length;
}

function parseSource(source, sourceType) {
  const tokens = [];
  const comments = [];
  const ast = parse(source, { ecmaVersion: "latest", sourceType, locations: true, preserveParens: true, onToken: tokens, onComment: comments });
  return { ast, tokens, comments };
}

export function analyzeSource(source, filename) {
  const sourceType = filename.endsWith(".cjs") ? "script" : "module";
  const { ast, tokens, comments } = parseSource(source, sourceType);
  return findFunctions(ast).map((node) => ({
    filename, line: node.loc.start.line, column: node.loc.start.column + 1,
    lines: implementationLineCount(node, tokens, comments, source)
  }));
}

function listTrackedSources(root) {
  const output = execFileSync("git", ["ls-files", "-z", "--", "*.js", "*.mjs", "*.cjs"], { cwd: root, encoding: "utf8" });
  const files = output.split("\0").filter(Boolean);
  if (!files.length) throw new Error("No tracked JavaScript files found.");
  return files;
}

export function analyzeFiles(root, files) {
  return files.flatMap((file) => analyzeSource(readFileSync(resolve(root, file), "utf8"), file));
}

function runGate(root) {
  const files = listTrackedSources(root);
  const results = analyzeFiles(root, files);
  const violations = results.filter((result) => result.lines > MAX_IMPLEMENTATION_LINES);
  console.log(`JS method length: ${files.length} files, ${results.length} functions, ${violations.length} violations.`);
  for (const item of violations) console.error(`${item.filename}:${item.line}:${item.column} ${item.lines} implementation lines (max ${MAX_IMPLEMENTATION_LINES})`);
  if (violations.length) process.exitCode = 1;
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  try { runGate(ROOT); }
  catch (error) {
    console.error(`JS method-length gate failed: ${error.message}`);
    process.exitCode = 1;
  }
}
