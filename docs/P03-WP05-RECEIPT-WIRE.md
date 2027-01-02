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

Use authenticated `GET /api/v1/sync/receipt-keys`: array of `key_id`, `public_jwk` containing EC/P-256 `kty, crv, x, y` (32-byte coordinates), `not_before_utc`, and `expires_utc`. Reject unknown, ambiguous, malformed, not-yet-valid or expired keys. Retain historical public keys during the supported verification window; no private key is distributable.

Decode the payload to bytes, parse the untrusted metadata only to select the key, then verify the exact bytes via WebCrypto ECDSA/SHA-256 (P-256) with the decoded 64-byte signature. Never recreate the UTF-8 JSON via client object serialization. After successful verification, validate all required fields and bind operation ID, original actor account ID and device ID to the local outbox and current authorized identity. Check the key validity window and accepted/conflict outcome before changing outbox state. Keep sealed entries unchanged on any integrity error.

## Server boundary and status

`ISyncReceiptSigner` depends on an opaque `ISyncReceiptKeyProvider` / `ISyncReceiptSigningKey`; the provider signs without exposing private material. The signer validates the public keyset, time window and returned signature against its advertised P-256 public key. Unit tests use ephemeral synthetic keys only.

No default key, production key material or persistent rotation provider is configured by this foundation. The authenticated endpoint returns 503 when no signing provider is configured. Retain production key wrapping and restore drills.


## Canonical operation fingerprint

The server constructs a typed, module-normalized operation before hashing. Never accept normalized fields or a claimed hash as authoritative directly from a client. The SHA-256 input is a UTF-8 JSON object with ordinally sorted keys: actor_account_id (UUID), expected_row_version (exact decimal string, zero for create), operation_type (allowlisted by the future coordinator), payload (field names sorted ordinally; exact normalized strings or null), resource_id (UUID). String values are NFC normalized. Module adapters must supply the same phone/name/date/UTC and decimal-scale normalization used by the business mutation. Null and empty strings remain distinct; exact numeric strings must not pass through floating-point conversion. Operation ID and device ID are separately bound by the authorized replay record. The fingerprint alone is not authorization. Store the hash, not the canonical demographic payload, in the sync log; do not log the payload or hash.

## PostgreSQL operation log

Access owns `access.sync_operation_log` (migration `0003_sync_operation_log.sql`). Its unique operation and receipt IDs, actor/device binding and 32-byte fingerprint accompany the exact signed envelope. No patient payload is persisted here. IDs are historical audit bindings, independent of mutable account/device state. Authorization still must check live identity and current permissions before using this repository.

`ISyncOperationLogStore.ReadForReplayAsync` requires the existing clinic transaction, acquires a transaction-duration advisory lock keyed by operation UUID (one-bigint namespace, separate from the appointment two-int lock), and then checks exact actor/device and fixed-time hash equality. Hash collisions in advisory lock keys only serialize unrelated operations; the operation UUID primary key decides identity. A mismatch never returns the receipt. Append uses the same lock and transaction; no overwrite or update path exists. The runtime role may select/insert only; original envelope bytes are retained. The non-PostgreSQL fallback refuses all operations.

The repository is server-internal infrastructure, not an authenticated endpoint or signature validator. The database-level transaction and replay tests are not a substitute for end-to-end authenticated synchronization tests.

## Server-side transaction participants and coordinator

`ISyncOperationService` validates the live session cookie token through the Access authentication port and matches the original author and device to the authenticated session. It acquires the operation lock inside the shared clinic transaction, revalidates the live session after waiting, and resolves a module-owned typed participant and its current write authorization before reading the replay record. Unauthorized calls never receive a receipt. Denial and mismatch audits use UUIDs only. Only matching author and transmitter are supported in P03; the existing audit service writes both identities for authorized operations.

Patient create/update/deactivate and appointment create/reschedule/terminal-status operations reuse the existing authorized application service domain rules, persistence, version checks and audits through explicit transaction participants. Their typed normalization generates the fingerprint; the client cannot supply an authoritative hash. Patient notes now use NFC as well as existing trimming so persisted normalized data and the hash agree. No nested transaction is permitted. The coordinator signs accepted or conflict outcomes, persists the exact envelope and records the sync audit in the same transaction. Replay checks author/device and fingerprint before returning the original envelope. A signing failure aborts all business changes. No default private key is configured; the unavailable provider fails closed.

## HTTP transport profile

`POST /api/v1/sync/operations` requires the existing authenticated `janaki_session` cookie and `X-CSRF-TOKEN` plus the antiforgery cookie, with JSON content and a 16 KiB request body limit. Exactly seven case-sensitive envelope fields are required: `operation_id` (UUID), `author_account_id` (UUID), `device_id` (exact registered ID), `operation_type`, `resource_id` (UUID), `expected_row_version` (canonical nonnegative decimal **string**, zero only for create), `payload` (object). No client-supplied hash, extra, duplicate or omitted fields. A request represents one operation; queue entries retain their original author and device. UUID values use hyphenated D format; instants require an explicit Z or numeric offset and at most six fractional digits; row versions preserve the full PostgreSQL bigint range.

| Operation type | Required payload fields (all names exact) |
| --- | --- |
| `patient.create` | `clinic_number`, `full_name`, `phone` (string/null), `date_of_birth` (YYYY-MM-DD string/null), `notes_non_clinical` (string/null), `confirm_duplicate` (boolean) |
| `patient.update` | `full_name`, `phone`, `date_of_birth`, `notes_non_clinical`, `confirm_duplicate` |
| `patient.deactivate` | Empty object |
| `appointment.create` | `patient_id`, `dentist_account_id`, `treatment_id` (UUID/null), `chair_number` (integer), `start_utc`, `end_utc` |
| `appointment.reschedule` | `dentist_account_id`, `treatment_id`, `chair_number`, `start_utc`, `end_utc` |
| `appointment.status` | `status` (`cancelled`, `completed`, `no_show`) |

HTTP 200 returns the exact signed envelope for a committed accepted or conflict result, including replay. Inspect the signed outcome only after cryptographic verification. This avoids treating unsigned HTTP status or extra text as the definitive mutation result. Online appointment endpoints retain their approved HTTP 409 chair-conflict response. HTTP 409 without a receipt means `payload_hash_mismatch` or `operation_identity_mismatch`; the local outbox remains unchanged and surfaces an integrity error. HTTP 400 is an invalid request or missing/invalid CSRF, 401 missing session, 403 forbidden/invalid existing session (including blocked or revoked device, without revealing session details), 503 signing provider unavailable. No API responses are cacheable. Other server/network failures are retryable only with the original immutable operation ID; do not convert failures into accepted/conflict state.

Configured durable signing provider, offline-copy endpoint, browser receipt reconciliation and integrated end-to-end evidence remain pending. A conflict receipt contains only the approved generic conflict outcome and nullable version; the client must not act on unsigned additional details as authoritative.

## Offline-copy bootstrap (WP05 increment 5)

Authenticated GET /api/v1/offline-copy returns snake_case JSON; no client-supplied actor,
device, role or time parameters. Missing session returns 401; invalid existing session,
blocked device, stale authentication or changed identity returns 403. Unconfigured
signing provider returns 503; an oversized schedule/catalogue returns 409
(offline_copy_limit_exceeded), without a partial payload.

Top-level fields: account_id, device_id, roles (ClinicRole names), last_online_auth_utc,
unlock_expires_utc, cached_utc, schedule_start, schedule_end_exclusive, patients,
appointments, treatments, receipt_keys (same public JWK format as receipt-keys).
The last_online_auth_utc is the live session MFA verification instant, NOT the copy
request time; unlock_expires_utc is exactly 24h later. Repeated hydration cannot
extend the window. This default remains fixed pending V18.

Schedule spans today in Asia/Kathmandu through the following six calendar days
(half-open overlap); Dentist-only users see their own appointments. Receptionist
and Administrator receive patient demographics/contact fields for the included
noncancelled/non-no-show schedule patients, Dentist only those with a booked or past visit (not cancelled or missed),
and DentalAssistant/Owner no patient demographics absent another authorized role.
No unrestricted patient registry export or clinical data. Treatment definitions
include inactive historical references. Row versions and exact NPR fees are
decimal strings. Patient entries omit creation/update timestamps. Patient fields:
patient_id, clinic_number, full_name, phone, date_of_birth, notes_non_clinical,
is_active, row_version. Appointment fields: appointment_id, patient_id,
dentist_account_id, treatment_id, chair_number, start_utc, end_utc, status,
row_version. Treatment fields: treatment_id, code, name, default_duration_minutes,
default_fee_npr, is_active, row_version.

The 1000-record schedule and patient ceiling is enforced without silently truncating;
the catalogue payload is rejected above 1000 definitions. Patient reads use one
parameterized batch query and individually recorded patient.read UUID audits.
Schedule and patient reads and offline_copy.read audit share the clinic transaction;
the session is revalidated before the response is constructed. This does not turn
the online session into a revocation guarantee while disconnected. Client encryption,
role-partition binding, cache retention, receipt verification, recovery and browser
integration still require WP06/WP07 acceptance. No production key provider is added.


## Development signing provider (synthetic use only; no production authorization)

The default remains unavailable (503) unless explicitly enabled. The adapter is
registered only for the exact Development or Testing environment. Supplying
the development signing configuration in Production or Staging refuses startup.
No new key is generated by the API on startup or on error.

Configure through the external environment/configuration provider, never in the
repository or deployment settings:

- Janaki__DevelopmentReceiptSigning__Enabled=true
- Janaki__DevelopmentReceiptSigning__ManifestPath: absolute path to a public manifest.
- Janaki__DevelopmentReceiptSigning__EncryptedKeyPath: absolute path to an
  operator-provisioned password-encrypted PKCS#8 PEM.
- Janaki__DevelopmentReceiptSigning__PasswordFilePath: absolute path to the
  synthetic key password file (no password in a JSON configuration value).

The manifest is JSON with active_key_id and keys (the existing public keyset
shape). Only synthetic test keys are authorized in these files. Keep private
material and password outside source control, separately access-controlled to
the development service identity, with read-only mounts where possible. Do not
copy them into images, logs, project artifacts, or CI outputs. File paths and
secret contents are not returned from the API.

The scope-local immutable snapshot validates the manifest (including duplicate
JSON members, unknown/private JWK fields, key ID uniqueness and validity), requires
an active nonexpired key, and verifies that the encrypted private key imports as
P-256 and matches both advertised public coordinates. The handle signs with
SHA-256 and raw P1363; the existing signer independently verifies the signature.
Retained historical public keys remain in the public manifest. Files that are
missing, invalid, inaccessible, or mismatched cause a generic unavailable error
rather than a fallback key. Use an operator-controlled stop/replace/restart
procedure to rotate synthetic keys; no automatic rotation or provisioning is
implemented. Existing stored receipts are replayed byte-for-byte, not re-signed.

This mechanism is intentionally not a production key manager. Production remains
a separately reviewed KMS/HSM-backed opaque signing provider, with key wrapping,
retention, documented rotation and restore rehearsal retained as pre-production
obligations. No real credentials or deployments are authorized.
