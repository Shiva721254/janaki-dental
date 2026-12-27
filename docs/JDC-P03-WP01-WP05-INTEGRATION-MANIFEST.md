# JDC-P03-WP01-WP05 — exact integration manifest (review-only)

Date 2026-12-27. No code change, integration approval, candidate CI execution, merge, or deployment is claimed.

## Exact provenance
- Common base: `46f559dcc6d3f6fbdf040cf426e10a3935ff70ef`.
- Accepted-scope source: `64ce38c01c61b9ccb8ef80929a8267e0c6393610`, historical CI 51649754430.
- Current integration target: `b33827ac76cd966f55fcf8851356e63b7e48acd3`, CI 52042564158.
- Full conditional source `a9b4d4eb39fa95f3c83b2c27d2ef64377011417f` is explicitly excluded from the first packet.
- Three complete, non-truncated remote Git trees independently compared. Accepted source contains 95 changed paths (77 additions, 18 modifications). 92 have unchanged target relative to the common base (77 absent/new, 15 unchanged existing); 3 diverge. None are already identical to the accepted changed blob. Blob equality is evidence of no same-path baseline divergence, not proof of semantic compatibility, security, or approval.

## Reconciliation disposition

1. `.github/workflows/ci.yml`: retain current four jobs, pinned action policy, standalone website coverage, isolated fixtures, release artifact/no-deployment checks and triggers. Extend existing application coverage label and integrate already accepted scope checks without weakening any current gate. Existing 80% module coverage script is part of the accepted snapshot; independently validate all four clinic module thresholds and existing public threshold on combined CI.
2. `src/Janaki.Clinic.Api/Program.cs`: reconcile accepted module composition and service registration against current branded PWA startup behavior. Preserve current framework-asset content-type handling, application routing, no-store API headers, access controls and development-only signing boundary. Independently validate startup, static assets and existing application behavior. No production signing/provider activation.
3. `PROJECT_STATE.md`: retain current release/operational records and all open gates; only append confirmed integration facts after exact evidence exists. Historical source state is not a replacement.
4. Other paths: review candidate-only additions and common-base-equal modifications individually as one bounded, synthetic-only integration packet; no blanket merge. The offline acceptance matrix documentation is a reference only and does not authorize implementation of WP06. All source, tests and database migrations must be checked together against current architecture (SS-STD-001). No new clinical/billing logic, PWA offline UI or bridge.

## Exact path manifest

`—` indicates absent file. Full blob SHAs from GitHub trees; use them to verify provenance and detect drift before any authorized candidate creation. "Review" is not automatic permission to apply.

| Path | Common-base blob | Accepted-source blob | Current-target blob | Disposition |
|---|---|---|---|---|
| `.github/workflows/ci.yml` | `a6a76fa1f54cc36336d92a6e55db5098c0c0ad79` | `cfe30a11c69328438f57103bd5c37ef11349e904` | `283755d1c8cc6644133e55b849a029ff20682d8c` | Manual reconciliation |
| `PROJECT_STATE.md` | `7501b24d6309b3c8a9db9bc0a9a62289bcd42b64` | `03ac1acf56355c2c085931cbf0c875d447ca4600` | `93fe29304836b0bbb61d3d95b8b722e861f3be78` | Manual reconciliation |
| `deploy/check-coverage-gate.py` | `9bfc8751ccb0a79d220ecc3768eba6e270140137` | `603e86d0abf089e12800547dd1e65fd2d985b4db` | `9bfc8751ccb0a79d220ecc3768eba6e270140137` | Review, target unchanged |
| `deploy/docker-compose.yml` | `294f78412770c3bf09b4c846b39f13cb4fca0f8f` | `47d5a79e7e667c2b20091b595a1684d5e4d5234c` | `294f78412770c3bf09b4c846b39f13cb4fca0f8f` | Review, target unchanged |
| `deploy/verify-compose-db.sh` | `9c5fe191e7a382d88dfa58473f4b63e5db0cf6a6` | `747e30bd5c1ada0638875b2e744eb5c8c29ad195` | `9c5fe191e7a382d88dfa58473f4b63e5db0cf6a6` | Review, target unchanged |
| `docs/P03-WP05-RECEIPT-WIRE.md` | — | `6937733c32ce6a052bdac7ac1169e8df68c6016e` | — | Review, target unchanged |
| `docs/P03-WP06-OFFLINE-ACCEPTANCE-MATRIX.md` | — | `9715c6cb0a3a44b789b1344eb58d61880cbd637d` | — | Review, target unchanged |
| `src/Janaki.Clinic.Api/Application/SyncHttpRequestParser.cs` | — | `f35b416bb1f45742d25e723b9a690c0714c6471a` | — | Review, target unchanged |
| `src/Janaki.Clinic.Api/Controllers/AppointmentsController.cs` | — | `1f929df6d4b4d69e656ec019a7394f85e5aaec9d` | — | Review, target unchanged |
| `src/Janaki.Clinic.Api/Controllers/CatalogueController.cs` | — | `7228cb61aa2cac3be3733fd3e5c7ddd06f4e62d6` | — | Review, target unchanged |
| `src/Janaki.Clinic.Api/Controllers/OfflineCopyController.cs` | — | `d32823243e2a7a0b00853f5ad50b1e321f8ae31c` | — | Review, target unchanged |
| `src/Janaki.Clinic.Api/Controllers/PatientsController.cs` | — | `15369446ac4924856ef91bfe05d1d0af6d9b4b27` | — | Review, target unchanged |
| `src/Janaki.Clinic.Api/Controllers/SyncController.cs` | — | `e15178530bd961ae6fc5bb4b8c0324e06842b0f9` | — | Review, target unchanged |
| `src/Janaki.Clinic.Api/Program.cs` | `83e15c85a4236bd6fc46fe3042761c2176014eb9` | `a3d4da0c3c95ad43dc08d862914a674839244744` | `de3245ded12ec9fc5496c5d76fe8d27b7d70f95b` | Manual reconciliation |
| `src/Janaki.Clinic.Api/Security/AccessSecurityExtensions.cs` | `0dda7868d93c7c1f8e113502ed83a6b0e15c11d7` | `6e82439812ae5b69e9e7817b5ee7499a32f48b22` | `0dda7868d93c7c1f8e113502ed83a6b0e15c11d7` | Review, target unchanged |
| `src/Janaki.Clinic.Api/Security/JanakiSessionAuthenticationHandler.cs` | `00bbe34e4cca9aaf92f27040abd558bba26cb878` | `f70ae3f761750c5d5e6a7f1e5d5807a488a5bd98` | `00bbe34e4cca9aaf92f27040abd558bba26cb878` | Review, target unchanged |
| `src/Janaki.Contracts/AccessContracts.cs` | `547a71ab89d9b219e769fc7a43ed41814c07c174` | `4a745616c9cb1dc678defbdc6c7a81f4f80be5b2` | `547a71ab89d9b219e769fc7a43ed41814c07c174` | Review, target unchanged |
| `src/Janaki.Contracts/AppointmentContracts.cs` | — | `ac58d7e1eb24e3d2b55ca9535cbfb9785d246bab` | — | Review, target unchanged |
| `src/Janaki.Contracts/CatalogueContracts.cs` | — | `e2900c4e0ddb7e0d5ba8b36b67fba795cb10de35` | — | Review, target unchanged |
| `src/Janaki.Contracts/ClinicTransactionContracts.cs` | — | `de61c33a1697a1447b4c6fc939250d79d34cdccf` | — | Review, target unchanged |
| `src/Janaki.Contracts/OfflineCopyContracts.cs` | — | `0630e365d1b72a54383d2f810318327e24d61f7f` | — | Review, target unchanged |
| `src/Janaki.Contracts/P03ModuleContracts.cs` | — | `c8f0ed7da94cbc9b91511fe9595895f5cf69ab13` | — | Review, target unchanged |
| `src/Janaki.Contracts/PatientManagementContracts.cs` | — | `3af8b3bb341ac8fc7dd234fa0160a3b94541cf42` | — | Review, target unchanged |
| `src/Janaki.Contracts/SyncFingerprintContracts.cs` | — | `d1df4414fa2eae2cc50b74e43325a27edfacf93f` | — | Review, target unchanged |
| `src/Janaki.Contracts/SyncMutationContracts.cs` | — | `9592f8978816f034aaa4c4ddf3b819ae21bd8148` | — | Review, target unchanged |
| `src/Janaki.Contracts/SyncOperationLogContracts.cs` | — | `95d8c21df8ae98edb64cb1adb79d8c8367bfd0c6` | — | Review, target unchanged |
| `src/Janaki.Contracts/SyncReceiptContracts.cs` | — | `7e10828e3c96d59ca422058b00752e5e0b3f6ce0` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/InfrastructureExtensions.cs` | `c6aa500ba7293ffdb6d290940fca48adf27323c5` | `cf391c4025ba23b8e96c07fa6b49e2fc29c3d086` | `c6aa500ba7293ffdb6d290940fca48adf27323c5` | Review, target unchanged |
| `src/Janaki.Infrastructure/Persistence/PostgresAppointmentRepository.cs` | — | `00cc0782b04e83c6b37d465caea3967bb0d213a4` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/Persistence/PostgresClinicTransactionScope.cs` | — | `709427ca5c49ab282068a10da13df7c0ed37096e` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/Persistence/PostgresDeviceAndAuditStores.cs` | `0e9e06d2d9784a29eac8c10dca473caa0fdee281` | `e4919ffb6ca9182f81a82e193fa760e75a868a07` | `0e9e06d2d9784a29eac8c10dca473caa0fdee281` | Review, target unchanged |
| `src/Janaki.Infrastructure/Persistence/PostgresPatientRepository.cs` | — | `f3321549ef2f4c6b33134c99273f2188ce47e425` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/Persistence/PostgresSyncOperationLogStore.cs` | — | `df1da0ad0ab718083c96a7a89cc3e2bc703b19a2` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/Persistence/PostgresTreatmentCatalogueStore.cs` | — | `e55ff48dc29a8330b5adc6898ebc955b6d3ef852` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/Persistence/UnavailableP03Persistence.cs` | — | `c78bc02da9206e96fe053897ac842cc43a2e649d` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/Persistence/UnavailableTreatmentCatalogueStore.cs` | — | `11bf03e4066e664e0c54c11b7db763894d99b263` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/Security/CanonicalSyncFingerprint.cs` | — | `823f56e4fa881ffb6333e014d601be2d5ecf66d9` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/Security/DevelopmentReceiptKeyProvider.cs` | — | `c0e1d9a8562202f98ee4d7e2dada84bf36b225c0` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/Security/DevelopmentReceiptSigningExtensions.cs` | — | `d8ae4cc6f5b60902d6c4f7a14784b94ca2b9da6c` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/Security/SyncReceiptCanonicalJson.cs` | — | `e3c67c8b214bf59a2243df8768acdf1a780485a5` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/Security/SyncReceiptSigner.cs` | — | `0610b6c9192384f0c00fd3a5117e6f2215ab7f18` | — | Review, target unchanged |
| `src/Janaki.Infrastructure/Security/UnavailableSyncReceiptKeyProvider.cs` | — | `68fdf0b028c8d914d3a2ef3a90bce3547df0d1cf` | — | Review, target unchanged |
| `src/Janaki.Modules.Access/AccessModule.cs` | `e88449d64d14f6f4f159b32d6c7ba830a25057d0` | `664232283f1a926a7eedeb8670170be858058563` | `e88449d64d14f6f4f159b32d6c7ba830a25057d0` | Review, target unchanged |
| `src/Janaki.Modules.Access/Migrations/0003_sync_operation_log.sql` | — | `403f534ce9f6c8f7fc3caa8ea411484bfe02f231` | — | Review, target unchanged |
| `src/Janaki.Modules.Access/OfflineCopyService.cs` | — | `27489baee797ad9d8faf82a3ba94be5fd25d8f2e` | — | Review, target unchanged |
| `src/Janaki.Modules.Access/ProvisionalPermissionMatrix.cs` | `bbd51de637b3e5d81bc8c94270bf4e5b2016dad2` | `3f3a828265fc8a951a5b44f9d506a14347f49639` | `bbd51de637b3e5d81bc8c94270bf4e5b2016dad2` | Review, target unchanged |
| `src/Janaki.Modules.Access/SyncOperationService.cs` | — | `009c06988c598de110e883951f1cac38b3474611` | — | Review, target unchanged |
| `src/Janaki.Modules.Appointments/AppointmentManagementService.cs` | — | `6e72f41f2bf583b910eec62c0ba38f5ddcb81420` | — | Review, target unchanged |
| `src/Janaki.Modules.Appointments/AppointmentOfflineRead.cs` | — | `e5851e1e4cc906460366aac81a8f711aea4abe43` | — | Review, target unchanged |
| `src/Janaki.Modules.Appointments/AppointmentSyncParticipant.cs` | — | `e91ec440ff0a73b4d3c01bbc9d00e532ca93b62f` | — | Review, target unchanged |
| `src/Janaki.Modules.Appointments/AppointmentsModule.cs` | `12926370740506e6bfce8388ab4a71680081fecd` | `259a17e2d7f8cde3744067f7e221ade4d9d4ee9a` | `12926370740506e6bfce8388ab4a71680081fecd` | Review, target unchanged |
| `src/Janaki.Modules.Appointments/Domain/AppointmentAggregate.cs` | — | `046b7246eb37d0202e77f2f603c613f53dc1034c` | — | Review, target unchanged |
| `src/Janaki.Modules.Appointments/Domain/AppointmentPolicy.cs` | — | `7822e9c039125b96e49187e96990431c50ccef04` | — | Review, target unchanged |
| `src/Janaki.Modules.Appointments/Migrations/0003_appointments.sql` | — | `b6a430d0594311d7b79cd1670b2a69147085c802` | — | Review, target unchanged |
| `src/Janaki.Modules.Appointments/PatientAssignmentService.cs` | — | `5253aeb576f93bfee7dd78ca739c88234e3e7b3a` | — | Review, target unchanged |
| `src/Janaki.Modules.Catalogue/CatalogueApplicationService.cs` | — | `8fc794c3b1c0f7acbf63ca8d88e34cb94206940f` | — | Review, target unchanged |
| `src/Janaki.Modules.Catalogue/CatalogueModule.cs` | `d9119f519fd38b380a38266ae4cf0faed2bb2420` | `d9ba1d0b7d9973ff4cfde331d172927dd70b0c1a` | `d9119f519fd38b380a38266ae4cf0faed2bb2420` | Review, target unchanged |
| `src/Janaki.Modules.Catalogue/Domain/CatalogueDomainInterfaces.cs` | — | `224af9b2e670e78d1f0a274ffbd9101a8f4b5651` | — | Review, target unchanged |
| `src/Janaki.Modules.Catalogue/Domain/CatalogueDomainResult.cs` | — | `9fa49a1c0e51b219e42efc9822e1c6ce3a4011dd` | — | Review, target unchanged |
| `src/Janaki.Modules.Catalogue/Domain/Treatment.cs` | — | `03f8b9c674616621b816cc60c229610c396a41e7` | — | Review, target unchanged |
| `src/Janaki.Modules.Catalogue/Domain/TreatmentCatalogueDomainService.cs` | — | `0a70fc801636b001974eb7232d12bd8eb77f12d2` | — | Review, target unchanged |
| `src/Janaki.Modules.Catalogue/Domain/TreatmentValueObjects.cs` | — | `94bc3940c7a31c8aaa317b945d8d2a029ad2d67c` | — | Review, target unchanged |
| `src/Janaki.Modules.Catalogue/Migrations/0003_catalogue.sql` | — | `4efa9eb1524840bb03e4476db7398a45a86d28d6` | — | Review, target unchanged |
| `src/Janaki.Modules.Patients/Domain/PatientAggregate.cs` | — | `a29d1e86001dcc27221093ab7e92129af227b7b2` | — | Review, target unchanged |
| `src/Janaki.Modules.Patients/Domain/PatientRules.cs` | — | `768f07e08aacbfb406143b19815230b2153ddb23` | — | Review, target unchanged |
| `src/Janaki.Modules.Patients/Migrations/0003_patients.sql` | — | `c82684810ccd4835e6655e044085cd6354d12b29` | — | Review, target unchanged |
| `src/Janaki.Modules.Patients/PatientManagementService.cs` | — | `ee7fcba46df8fb4488b4ada0cbc36eda404cd991` | — | Review, target unchanged |
| `src/Janaki.Modules.Patients/PatientOfflineRead.cs` | — | `a53428b5ff35e89707285395777badc54a0a9baf` | — | Review, target unchanged |
| `src/Janaki.Modules.Patients/PatientSyncParticipant.cs` | — | `b58a0368c97673939cd85817ddb4e768b364106f` | — | Review, target unchanged |
| `src/Janaki.Modules.Patients/PatientsModule.cs` | `030313f634323eb9058e09dfc2128dbbd9e5c17f` | `ee82d4bc93e88b0629358e7a8a93b677a217e50f` | `030313f634323eb9058e09dfc2128dbbd9e5c17f` | Review, target unchanged |
| `tests/Janaki.Fixtures/SyntheticReceiptKeyFiles.cs` | — | `397faa467add13bb6881543797bf230a3fe99e4c` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/ClinicApiAccessSecurityTests.cs` | `fac4a6759260d5bb6024aadb8f8a7db6e134032d` | `fe7512f6a1d2644313238a14f3edade03f07f16b` | `fac4a6759260d5bb6024aadb8f8a7db6e134032d` | Review, target unchanged |
| `tests/Janaki.Integration.Tests/P03MigrationFixture.cs` | — | `a0f6207f4ac2fa66160b4a7539de3a0ead423cda` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/P03PersistenceFallbackTests.cs` | — | `8972e82d7a5880da85c533789326855b16cef604` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18AccessSchemaTests.cs` | `2f326e5084ed0629353896f323acaa1e540a49b0` | `124225a80c5408b0817e10db5b39d5ae3055c842` | `2f326e5084ed0629353896f323acaa1e540a49b0` | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18AppointmentManagementTests.cs` | — | `8d2612d778e267a326be0fbfa4ff36e7794e34db` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18AppointmentRepositoryTests.cs` | — | `27171c7e8268d172c10e58774bd59cbc34f6ddad` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18CatalogueIntegrationTests.cs` | — | `3b9b0a4cfa91cf2f14ddbb45ca83bd2d12f3bd40` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18DevelopmentReceiptSigningTests.cs` | — | `ec8202ce0a4dac24e25b9afc11598ad1fac09384` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18OfflineCopyBoundaryTests.cs` | — | `7206622fbebac99f88b0710c57313469208a0778` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18OfflineCopyTests.cs` | — | `7c028ed6b180b09a725e261585351d70666a901e` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18P03SchemaTests.cs` | — | `f12c9c2f97bb699aee781dcc1f196dc80378da98` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18PatientManagementTests.cs` | — | `8db5ccbe76688df5d97ff42b5fe6c43a5866681a` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18SyncHttpTests.cs` | — | `03b950a0e57f36c28684c1341cc617b4adcdf959` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18SyncMutationParticipantTests.cs` | — | `6016ff1446f5f15893e6b80d687dc130ab9136d1` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18SyncOperationLogTests.cs` | — | `d841b4382e21dce97fe96afeff126b08c12ccb2d` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/PostgreSql18SyncOperationServiceTests.cs` | — | `b20214519f2cf7e7c0fabaa1df8e204b4bfa3466` | — | Review, target unchanged |
| `tests/Janaki.Integration.Tests/SyncHttpRequestParserTests.cs` | — | `767c33018e8ad11bc7b0491b5732a2e32b621e1f` | — | Review, target unchanged |
| `tests/Janaki.Unit.Tests/AppointmentDomainTests.cs` | — | `c978737c395fd13e31cae3842f4ea5c5eba0a8a3` | — | Review, target unchanged |
| `tests/Janaki.Unit.Tests/AppointmentPolicyTests.cs` | — | `023e9702c968210221e5a8270ef5d5ee35612d06` | — | Review, target unchanged |
| `tests/Janaki.Unit.Tests/CanonicalSyncFingerprintTests.cs` | — | `c375b27f545019b7cb34b53026e54cca8c523e40` | — | Review, target unchanged |
| `tests/Janaki.Unit.Tests/CatalogueDomainTests.cs` | — | `be09ecae4190443e151ce039ef1b76ca6d01bf5b` | — | Review, target unchanged |
| `tests/Janaki.Unit.Tests/DevelopmentReceiptSigningTests.cs` | — | `d5f0dd5f05c4b1bec6e80ac707e40abbc58e3ec8` | — | Review, target unchanged |
| `tests/Janaki.Unit.Tests/PatientDomainTests.cs` | — | `c6ba20df1eb127b83083ab22358796f4feb5caff` | — | Review, target unchanged |
| `tests/Janaki.Unit.Tests/SyncReceiptSignerTests.cs` | — | `8540326388effe328a31a4dbce5eaf5637efea7b` | — | Review, target unchanged |

## Required combined checks (not executed here)

- Reverify target HEAD and current open PRs; no local desktop reset/clean, no wholesale merge, no force push.
- Document explicit authorization for the candidate and create isolated branch/worktree from verified target only. Confirm all paths match this manifest or stop on drift.
- Check every proposed delta for WP01–WP05 scope, preserve current gates and app branding.
- Run formatting, zero-warning build, 10-line analysis, module-boundary/architecture checks, targeted patient/catalogue/appointment/transaction and PG18 integration tests, meaningful coverage, current full CI (all four jobs), dependency/secrets checks, Docker runtime and Compose verification. Record actual exact-head evidence, failures and limitations; independent review mandatory. No merge or deployment without separate authorization.
- Staging is a separate pinned PR #41 lane: artifact 17948734793 still unexpired at inspection (30 Dec 2026 02:15:49 UTC). Local Docker API still denies access. No fresh live VPS baseline or rollback identity, candidate-specific controlled runtime rehearsal remains NOT RUN; do not activate staging until applicable prerequisites are met.
- P03 remains 5/8; E06, WP06–WP08, full WP06-AT-12, WP06-AT-04, V16/V18 and all outstanding original gates remain. P04/P05 implementation held; P06 conditional; no real data, actual clinic bridge, payments, production release, unrelated service changes or unattended deployment.

AI work is coordinated within ChatGPT/Codex only. No external AI assignment.
