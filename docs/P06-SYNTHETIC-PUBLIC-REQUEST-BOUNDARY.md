# P06 standalone synthetic public request boundary

Owner approval: [conditional milestone and P06 authorization](https://github.com/Shiva721254/janaki-dental/blob/f68c4f90123189a444314d4320cf359827df7aeb/docs/P03-CM-P06-OWNER-AUTHORIZATION.md).
Plan: [JDC-P06-PLAN-001](https://github.com/Shiva721254/janaki-dental/blob/2410bcd19a0c6ea29afe1a1651244738e06d7650/docs/P06-PUBLIC-WEBSITE-IMPLEMENTATION-PLAN.md).
Accepted develop base: `46f559dcc6d3f6fbdf040cf426e10a3935ff70ef`. Public website Razor Pages preview only.

- Public request identifier is a stable UUID, not authorization or booking. The public-only fixture carries an illustrative treatment, preferred ISO calendar day, predefined fictional contact token, self/other selection, and a server-recorded receipt time. No name, clinical history, message, real telephone, clinical ID or health information. No public lookup/export endpoint.
- Repeating the same identifier and exact allowed fields returns the same received outcome without a duplicate row; a changed repeat conflicts. On unknown completion, retain submitted allowed answers for retry within the same active page. A new request intentionally has a new identifier. This does not claim delivery, booking, approval, durable client recovery after closing the page or clinic-side acknowledgment.
- Public database migration `src/Janaki.Public.Web/Migrations/001_public_request.sql` is separate and explicit, not applied at startup. Default preview has no database and submit is unavailable. The synthetic runtime configuration is admitted only in Development/Testing for local loopback database `janaki_public_dev` and role `janaki_public_app`; provision only disposable test database/role through separate migration authority. No production config exists. Ephemeral preview-only antiforgery protection is deliberate; real hosted key lifecycle requires separate release review.
- Future clinic-side import/acknowledgment is only a contract requirement: durable acknowledgement after separately authorized import of a stable external request ID, idempotent retry, manual staff appointment conversion and separate approved content publication. No clinic worker, endpoint, credential, shared table or live bridge appears in this slice. R9/WP08 remain open.

## Validation scope

HTTP form tests verify only in-process HTML and fixture behavior, including default unavailable, invalid fixture, missing antiforgery, replay/conflict and retry. Real PostgreSQL 18 tests are added but must run on disposable CI infrastructure; in-memory tests cannot prove durable database behavior. The original public-to-clinic database-denial and architecture tests remain in the full quality gate.

Public content is clearly synthetic. Live contact links, verified NMC identities, price ranges, real hours/landmark/callback details and publication are withheld until WEB-01 and owner approval. Preview metadata is noindex/nofollow and CSP restricts external navigation via form/resources. Structured factual data, live links and indexing remain held with real content. No production accessibility, legal or security conformance claim.
