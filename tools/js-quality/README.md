# JavaScript 10-line quality gate (SS-STD-001 v1.0)

From the repository root, install the locked parser and run the tool self-tests:

```sh
npm ci --prefix tools/js-quality --ignore-scripts
npm --prefix tools/js-quality test
npm --prefix tools/js-quality run check
```

The checker uses Acorn 8.15.0 (lockfile integrity pinned), enumerates every Git-tracked `.js`, `.mjs`, and `.cjs` file, parses nested functions, constructors, accessors and callbacks, and counts physical implementation lines using source tokens. Signatures, blank/comment-only lines and standalone braces are excluded. Multi-line expressions, control lines, and inline-commented lines count. The check fails for parse/IO errors, an empty source inventory or any function above ten lines. No legacy or handwritten test file is silently excluded. Inline scripts in non-JavaScript file types require separate review. Statement packing is prohibited by the engineering standard and remains a separate code-review check.

This increment adds the checker and CI self-tests, not the repository-wide enforcement step. Before WP08 acceptance, resolve recorded legacy proof and active WP06/WP07 violations (or obtain an explicitly approved legacy remediation plan), then activate the checker and real browser suite on the exact combined P03 SHA. Do not treat checker self-tests as a passing repository-wide gate.
