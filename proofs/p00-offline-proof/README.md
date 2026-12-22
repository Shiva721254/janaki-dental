# P00 Disposable Synthetic Offline Proof Harness (`P00-R01`)

> **NON-PRODUCTION PROTOTYPE ONLY.** Created solely to execute work package P00 scenarios `OFF-01`–`OFF-10` and negative tests `NEG-01`–`NEG-06` using 100% synthetic data. Not part of production `src/` or `tests/`.
>
> **Non-production limitations explicitly noted:**
> - Prototype cookie authentication (`p00_session`) and hardcoded synthetic passwords are NOT ASP.NET Core Identity / MFA.
> - Server-side recovery key storage is an in-memory map without KMS/HSM wrapping.
> - `lockScreen()` clears JavaScript key references only; JS/WebCrypto does not guarantee immediate physical memory zeroization.
> - Chair-overlap exclusion uses an in-memory store, NOT PostgreSQL 18 `EXCLUDE USING gist` (`btree_gist`).
> - Browser process kill (`SIGKILL`) + relaunch does NOT prove a full OS reboot.
> - CDP network emulation (`180 ms` RTT, `1.6 Mbps`) does NOT prove real Kathmandu-to-EU connectivity.
> - Headless Chrome/Edge returned `navigator.storage.persist() === false` (persistence denied in headless non-installed mode).
