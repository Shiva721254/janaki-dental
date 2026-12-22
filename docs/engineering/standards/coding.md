# Code quality
See [master standard](SS-STD-001-master.md#4-code-quality-and-hard-method-limit).

## Ten-line rule
Count physical source lines inside the implementation. Exclude only signature portions, standalone braces, blank and comment-only lines. A line with executable code and a comment counts. Multiline expressions count each implementation line; local functions and lambdas with bodies are individually checked, and enclosing implementation lines still count. Do not split lines artificially or compress multiple statements on one line. Handwritten tests and constructors are included. Exclude generated and vendor paths only with recorded justification.

Examples: a function body with 10 non-excluded physical lines passes; 11 fails. A 15-line function with 4 blank/comment-only/standalone-brace lines has 11 counted lines and fails. Splitting a meaningful validation, calculation or mapping operation into a named method is acceptable; moving 11 lines into an unhelpfully named helper is not.

Prefer guard clauses, explicit types, meaningful names, scoped dependencies, consistent formatting, immutable data when suitable, clear errors and language-native idioms. Use standard formatter and linter; record any warning suppression with reason. Keep duplicated business rules in one place. Do not abstract coincidental visual similarities prematurely.
