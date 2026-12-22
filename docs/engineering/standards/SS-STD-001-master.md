# SS-STD-001 — SannaSoft Software Engineering Standard
Version: 1.0 | Status: approved baseline | Date: 2026-12-22

## 1. Applicability and authority
This standard applies to current and future software projects operated by Shiva Lamichhane. MUST/MUST NOT indicate requirements; SHOULD indicates recommended practice requiring rationale when deviating. Applicable law, platform constraints, and explicitly approved project requirements take precedence; document conflicts and obtain owner approval. Do not silently weaken rules. No policy authorizes a deployment, destructive operation, production access, merge, or unrelated project change.

## 2. Engineering principles
Apply SOLID (single responsibility, open/closed, Liskov substitution, interface segregation, dependency inversion), DRY (single source of truth for knowledge), KISS, YAGNI, clean code, separation of concerns, encapsulation, abstraction, composition over inheritance, high cohesion, loose coupling, defensive programming, fail-fast at invalid boundaries, security/privacy by design and testability. Avoid speculative abstractions, premature optimization, and patterns without a problem to solve.

## 3. Architecture
MVC is mandatory for applicable web applications. Separate presentation (controllers, views, view models), application (services, use cases, DTOs), domain (entities, value objects, invariants), infrastructure (persistence, external systems) and tests. Prefer modular monoliths before microservices. Background workers, CLIs, libraries and infrastructure use appropriate architectures instead of artificial MVC. Controllers are thin; application services coordinate use cases and transaction boundaries; domain enforces invariants; repositories manage persistence; views present data only.
- Each application service and repository boundary MUST expose focused interfaces/contracts; inject those abstractions through constructors or equivalent explicit composition.
- Controllers depend on service contracts; services depend on repository contracts. Repository implementations live in infrastructure; contracts belong to application/domain as appropriate. Do not use redundant generic ORM wrappers; define focused application persistence ports.
- Domain MUST NOT depend on infrastructure, web framework or database implementation. Composition root is the exception for wiring concrete types. Use DTOs and avoid leaking entities or ORM objects across boundaries.
- See [architecture](architecture.md).

## 4. Code quality and hard method limit
Every handwritten method, function, constructor and local function MUST contain at most 10 physical implementation lines. Exclude signatures, blank lines, comment-only lines and standalone braces; count all other physical lines in the body including control structures, multiline expressions and lines with inline comments. Expression-bodied functions count their actual implementation lines. No statement packing, chained gymnastics or artificial helpers to evade the rule. Refactor into coherent single-responsibility operations. Generated and third-party code may be excluded only via documented path-based allowlists; handwritten tests are included. Language-specific rules must implement this definition consistently. See [coding](coding.md).
Use meaningful names, language conventions, explicit null handling and types where supported, guard clauses, minimal nesting, immutable values where suitable, asynchronous I/O when appropriate, no magic values, no dead code or unnecessary dependencies. Explain why in comments. Never hide warnings without justification.

## 5. Design patterns
Use repository, strategy, factory, adapter, observer, mediator, decorator, unit of work, specification and builder only where they solve a real problem. Prefer simple direct logic to speculative frameworks.

## 6. Security and privacy
Validate external input; use contextual output encoding, parameterized queries, secure authentication and authorization, least privilege and secure secrets management. Protect sensitive data in transit and at rest as appropriate, minimize data collection and retention, keep secrets and personal information out of logs. Address OWASP risks, scan dependencies and secrets, and comply with applicable privacy requirements. No real patient, customer or financial data in development without explicit authorization and safeguards. Never hardcode credentials. See [security](security.md).

## 7. Data and API
Use constraints, migrations, appropriate normalization, transactions, indexes, paging, efficient queries and recovery plans. Prevent N+1 queries. Never perform destructive production operations without authorization. Use REST where appropriate, DTOs, meaningful HTTP statuses, consistent safe errors, request validation, access controls, OpenAPI and versioning where necessary. See [database](database.md) and [api](api.md).

## 8. Testing
Write meaningful unit, integration, end-to-end, regression, security, architecture and performance tests as appropriate. Use Arrange-Act-Assert, realistic failures and edge cases, isolation at boundaries and regression tests for defects. Target at least 80% meaningful business/application logic line coverage, with test quality taking priority; measure and report exclusions. Never fabricate test evidence. See [testing](testing.md).

## 9. Frontend and accessibility
Responsive mobile-first UI, semantic HTML, reusable components, keyboard support, focus management, readable contrast and clear loading, success, empty and error states. Target WCAG 2.2 AA for applicable web interfaces; do not claim compliance without manual and automated evidence. See [frontend](frontend.md).

## 10. Version control and delivery
Respect existing branches and protected workflows; focused commits, conventional commit messages, pull requests for significant changes, code reviews. Never commit secrets, force-push, delete protected branches, merge or deploy without appropriate authorization. CI should enforce formatting, build, analysis, 10-line methods, architectural dependencies, tests, security, duplication and secrets scanning. No release-ready claim until applicable mandatory gates pass. See [devops](devops.md).

## 11. Documentation and AI
Maintain README, AGENTS.md, contribution guidance, architecture and ADRs, API/database documentation, setup, deployment and recovery instructions as applicable. Read current project instructions and code before implementation; plan focused changes, preserve functionality, test, verify changes and disclose limitations. Do not invent requirements or make unauthorized changes. Minimize redundant context and token use without sacrificing quality. See [AI guidance](ai-development.md).

## 12. Definition of done
Requirements met, architectural contracts respected, SOLID/DRY/KISS/YAGNI applied, all changed handwritten methods within limit, appropriate builds/tests/security checks actually passed, documentation updated, no known critical defects, and limitations disclosed. Existing violations require a recorded baseline/remediation plan, not silent acceptance. Distinguish documentation approval from verified automated enforcement.
