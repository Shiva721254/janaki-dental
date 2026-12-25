# P06 warm preview visual evidence rehearsal

Review-only branch, based on exact green PR #13 candidate `8b16103e19baa903b78c254727627e06dc9e35f4` (CI 51862347257). The sole purpose is to collect disposable browser screenshot evidence using a runner-local, DB-free Staging public image. No external domain, provider, clinic services or credentials; no deployment. Existing quality gates unchanged.

The browser job captures each of the six routes at three representative viewport dimensions and checks image geometry, the new headline, disabled intake and local concept-media availability. The exact app source tree is recorded in the artifact. It does NOT prove no overflow, WCAG compliance, actual keyboard/focus behavior, auditory screen reader, real-device or TLS/network performance. A reviewer must inspect the screenshots, and manual/operational gates remain open. Real clinic media is still unapproved. No merge or staging activation authorized by this branch.
