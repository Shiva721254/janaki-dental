# P03 WP05 — ES256 receipt interoperability profile

Implementation detail of JDC-REV-011 / JDC-REV-012; not a new production authorization.

## Envelope

The signed receipt is an object containing `payload` and `signature`, both unpadded base64url strings. Decode `payload` to the exact canonical UTF-8 JSON bytes. Decode `signature` to exactly 64 bytes: ECDSA P-256 SHA-256 fixed-field R || S as specified by RFC 7518 §3.4 (https://www.rfc-editor.org/rfc/rfc7518#section-3.4). This is a detached protocol-specific signature over the payload bytes, not a compact JWS or JWT. No DER signature encoding.

The canonical object contains only these keys in ordinal order:

- `actor_account_id` — lowercase hyphenated UUID.
- `device_id` — exact authenticated device ID, case-sensitive.
- `key_id` — signing key identifier, 1–64 ASCII letters/digits, dot, underscore or hyphen.
- `occurred_utc` — UTC ISO-8601 with six fractional digits and Z; normalized to PostgreSQL microsecond precision.
- `operation_id` — lowercase hyphenated UUID.
- `outcome` — `accepted` or `conflict`.
- `server_row_version` — exact positive decimal **string**, or null for a conflict with no current version. Never convert to a JavaScript Number.
- `sync_receipt_id` — lowercase hyphenated UUID.

The server signs the exact bytes and persists the entire envelope for identical replay; it must not regenerate an ECDSA signature on retry. Do not include receipt private keys or patient fields.

## Client verification contract

Use authenticated keyset distribution (WP05 API pending): `key_id`, `public_jwk` containing EC/P-256 `kty, crv, x, y` (32-byte coordinates), `not_before_utc`, and `expires_utc`. Reject unknown, ambiguous, malformed, not-yet-valid or expired keys. Retain historical public keys during the supported verification window; no private key is distributable.

Decode the payload to bytes, parse the untrusted metadata only to select the key, then verify the exact bytes via WebCrypto ECDSA/SHA-256 (P-256) with the decoded 64-byte signature. Never recreate the UTF-8 JSON via client object serialization. After successful verification, validate all required fields and bind operation ID, original actor account ID and device ID to the local outbox and current authorized identity. Check the key validity window and accepted/conflict outcome before changing outbox state. Keep sealed entries unchanged on any integrity error.

## Server boundary and status

`ISyncReceiptSigner` depends on an opaque `ISyncReceiptKeyProvider` / `ISyncReceiptSigningKey`; the provider signs without exposing private material. The signer validates the public keyset, time window and returned signature against its advertised P-256 public key. Unit tests use ephemeral synthetic keys only.

No default key, production key material, authenticated keyset endpoint or persistent rotation provider is configured by this foundation. Integrate with authenticated session/device and atomic idempotent sync in later WP05 increments. Retain production key wrapping and restore drills.


## Canonical operation fingerprint

The server constructs a typed, module-normalized operation before hashing. Never accept normalized fields or a claimed hash as authoritative directly from a client. The SHA-256 input is a UTF-8 JSON object with ordinally sorted keys: actor_account_id (UUID), expected_row_version (exact decimal string, zero for create), operation_type (allowlisted by the future coordinator), payload (field names sorted ordinally; exact normalized strings or null), resource_id (UUID). String values are NFC normalized. Module adapters must supply the same phone/name/date/UTC and decimal-scale normalization used by the business mutation. Null and empty strings remain distinct; exact numeric strings must not pass through floating-point conversion. Operation ID and device ID are separately bound by the authorized replay record. The fingerprint alone is not authorization. Store the hash, not the canonical demographic payload, in the sync log; do not log the payload or hash.

## PostgreSQL operation log

Access owns `access.sync_operation_log` (migration `0003_sync_operation_log.sql`). Its unique operation and receipt IDs, actor/device binding and 32-byte fingerprint accompany the exact signed envelope. No patient payload is persisted here. IDs are historical audit bindings, independent of mutable account/device state. Authorization still must check live identity and current permissions before using this repository.

`ISyncOperationLogStore.ReadForReplayAsync` requires the existing clinic transaction, acquires a transaction-duration advisory lock keyed by operation UUID (one-bigint namespace, separate from the appointment two-int lock), and then checks exact actor/device and fixed-time hash equality. Hash collisions in advisory lock keys only serialize unrelated operations; the operation UUID primary key decides identity. A mismatch never returns the receipt. Append uses the same lock and transaction; no overwrite or update path exists. The runtime role may select/insert only; original envelope bytes are retained. The non-PostgreSQL fallback refuses all operations.

The repository is server-internal infrastructure, not an authenticated endpoint or signature validator. The database-level transaction and replay tests are not a substitute for end-to-end authenticated synchronization tests.

## Server-side transaction participants and coordinator

`ISyncOperationService` validates the live session cookie token through the Access authentication port and matches the original author and device to the authenticated session. It acquires the operation lock inside the shared clinic transaction, revalidates the live session after waiting, and resolves a module-owned typed participant and its current write authorization before reading the replay record. Unauthorized calls never receive a receipt. Denial and mismatch audits use UUIDs only. Only matching author and transmitter are supported in P03; the existing audit service writes both identities for authorized operations.

Patient create/update/deactivate and appointment create/reschedule/terminal-status operations reuse the existing authorized application service domain rules, persistence, version checks and audits through explicit transaction participants. Their typed normalization generates the fingerprint; the client cannot supply an authoritative hash. Patient notes now use NFC as well as existing trimming so persisted normalized data and the hash agree. No nested transaction is permitted. The coordinator signs accepted or conflict outcomes, persists the exact envelope and records the sync audit in the same transaction. Replay checks author/device and fingerprint before returning the original envelope. A signing failure aborts all business changes. No default private key is configured; the unavailable provider fails closed.

This increment provides the application service, not the HTTP transport contract. Strict typed HTTP deserialization, authenticated CSRF-protected endpoint, configured durable signing key provider, keyset and offline-copy endpoints, detailed browser receipt reconciliation, and end-to-end evidence remain pending. A conflict receipt currently contains only the approved generic conflict outcome and nullable version; the client must not act on unsignable additional details as authoritative.
