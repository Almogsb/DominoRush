# Threat model (LocalPrototype, Phase 5 review)

Status: reviewed on 2026-12-08 for Phase 5 (hardening) of the single-user `localhost` prototype. It must be reviewed again, with authentication, TLS and the database adapter in scope, before the `InternalShared` host mode (Phase 6). Findings of the HTTP review are in [security-review.md](security-review.md). Phase 6 review (2026-12-08): the `dev-users` and `jwt` authentication modes, the identity map and the `InternalShared` host mode are in section 5.9 (T-59 to T-70); the identity provider, the certificate, the DNS name and the database adapter remain approval-gated.

How to read it: section 2 is the data-flow diagram, section 3 the trust boundaries, section 4 the assets, section 5 the threats per element with the control and the spec that proves it (STRIDE: **S**poofing, **T**ampering, **R**epudiation, **I**nformation disclosure, **D**enial of service, **E**levation of privilege), section 6 the known gaps, and section 7 how to add rows for new features.

## 1. Scope and assumptions

- Host mode `LocalPrototype`: one player, one Windows user account, Kestrel bound to loopback, no domain, no TLS, no authentication, no network access at build, test or run time.
- The local user account and the machine are trusted: whoever can write `data\` or set the server's environment can also run any program as that user. Controls aim at mistakes, crashes, damaged files and hostile web pages, not at a hostile local administrator.
- Out of scope until Phase 6: other users, remote clients, organisational auth/DNS/certificates, a database.
- Phase 6 adds `dev-users` (loopback only) and `jwt` authentication, one player per identity and the `InternalShared` host mode (section 5.9, ADR-0013). An internal deployment still waits for the approved identity provider, certificate, DNS name, network host and database adapter.

## 2. Data-flow diagram

```text
 Player (keyboard, mouse, touch)
   |  F1 clicks, keys
   v
+-------------------- TB1: browser <-> local server (HTTP on loopback) -------------------------+
| Browser tab (approved Edge)                                                                   |
|   wwwroot: index.html, app.js (composition root), api.js (only API client),                   |
|   presentation/ render/ shared/ (pure, no I/O), ui/ (DOM only), visual theme JSON              |
|   Other origins in the same browser (any web page, another local app) are UNTRUSTED           |
+-----------------------------------------------------------------------------------------------+
   |  F2 GET static files, GET /api/v1/bootstrap, GET /api/v1/topples/{runId}
   |  F3 POST /api/v1/place | /topple  (JSON intent + Idempotency-Key, expectedRevision)
   v
+-- DominoRush.Server (Kestrel, loopback only) -------------------------------------------------+
|  security headers (outermost) -> host filtering -> exception handler -> dev-path guard ->     |
|  static files (dev directory hidden unless --dev) -> endpoints: StrictJson, id/key checks,     |
|  405/404 fallback, ApiResults (structured errors, correlation id)                             |
|  --dev-admin / --dev only: POST /admin/config/validate, GET /admin/audit/verify (read-only)   |
|  --dev only: /dev/ panel, /api/v1/dev/* (TB4)                                                 |
+-----------------------------------------------------------------------------------------------+
   |  F4 commands (PlaceCommand, ToppleCommand)
   v
+-- DominoRush.Application (use cases, idempotency, invariant guard) + Domain (pure rules) ------+
|  lock player -> load -> idempotency lookup -> revision check -> rules -> invariants -> commit  |
+-----------------------------------------------------------------------------------------------+
   |  F5 load / save / save run (IGameRepository)          F6 IClock, HMAC random streams
   v
+-- DominoRush.Infrastructure ------------------------------------------------------------------+
|  AuditingGameRepository -> LocalPlayerRecovery -> FileGameRepository (atomic writes, locks)    |
|  AuditLog (append-only, hash chained), AuditVerifier, FileConfigSnapshotStore,                |
|  FileGameConfigProvider (schema + semantic validation), ServerKeyStore, DataDirectoryLock     |
+-----------------------------------------------------------------------------------------------+
   |  F7 files                                    TB2: server process <-> file system
   v
 data\  (gitignored)                                       config\  (source controlled)
   D6 local-player.json                                       D7 game-config.vN.json, schema
   D1 players\{id}\state.json (+ .bak, .corrupt)              config\dev\game-config.dev.json (--dev)
   D2 players\{id}\runs\{runId}.json (immutable)
   D5 players\{id}\audit.jsonl (append-only)
   D3 config-snapshots\{version}.{fingerprint}.json (write-once)
   D4 secrets\rng.key (32 bytes)
   D8 identities\{provider}\{subjectHash}.json (dev-users and jwt only; create-only, subject hash only)
   .server.lock (held while a server runs)
   data\dev\ (dev sandbox, same layout)       data\reports\ (playtest reports)
   ^
   |  F8 scripts\backup-data.ps1 / restore-data.ps1 / playtest-report.ps1   TB3: operator scripts
   v
 backups\{timestamp}\ + backup-manifest.json (SHA-256)   data.before-restore-{timestamp}\

 Build and test machine: approved SDK, NuGet sources cleared (TB5); the spec runner starts the approved
 Edge headless with a black-hole proxy, and Windows PowerShell for the script specs.
```

## 3. Trust boundaries

| Id | Boundary | What crosses it | What is trusted on the inner side |
|---|---|---|---|
| TB1 | Browser to local server, HTTP on loopback | Intents, static files, committed results | Nothing the browser sends except the choice of intent; every value is checked by the server |
| TB2 | Server process to file system (`data\`, `config\`) | State, runs, snapshots, audit, key, configs | Files are re-validated on read (schema, invariants, hashes, fingerprints); damage is refused or recovered |
| TB3 | Operator scripts to `data\` and `backups\` | Copies of every data file | A backup is restored only if every file matches its SHA-256 manifest, never into a running server's directory |
| TB4 | Normal server to dev sandbox (`--dev`) | Nothing: separate process flag, config, data directory and port | Dev endpoints and files do not exist in a normal server |
| TB5 | Build and test machine to package sources and networks | Nothing: sources cleared, proxies black-holed | Only the APPROVED SDK, Edge and Windows PowerShell |
| TB6 | Network clients to a shared server (`InternalShared`, Phase 6) | Bearer tokens, intents, static files, committed results | Only the authenticated identity: the server resolves the player on every request; TLS (own certificate or a trusted gateway), a Host allowlist and rate limits (section 5.9). The identity provider, certificate, DNS name and host are `PENDING` |

## 4. Assets

| Id | Asset | Property that matters |
|---|---|---|
| A1 | Player state: wallet, turns, active sequence (`state.json`) | Integrity; no partial or double grant; availability after a crash |
| A2 | Committed runs (`runs\*.json`) | Integrity: a replay is the committed result, byte for byte |
| A3 | Idempotency records (inside `state.json`) | Integrity: a retried intent never applies twice |
| A4 | Audit ledger (`audit.jsonl`) | Integrity and completeness of the record of every economy mutation |
| A5 | Installed configs and config snapshots | Integrity: a started sequence keeps its values; released versions are immutable |
| A6 | Random key (`secrets\rng.key`) | Confidentiality (draws unpredictable to the client) and integrity |
| A7 | Hidden Mystery tokens | Confidentiality until TOPPLE |
| A8 | Source, configuration and scripts | Integrity; no unapproved dependency or external call |
| A9 | Backups (`backups\`) | Same as A1 to A6: they contain the key and every player file |
| A10 | Accessibility of the game | Keyboard, screen reader and touch users can play (docs/accessibility.md) |
| A11 | Identity bindings (`identities\`, Phase 6) | Integrity: one player per identity, never re-bound; confidentiality of the subject (only its hash is stored) |
| A12 | Bearer tokens, the HS256 secret, the TLS private key and the PFX password (Phase 6) | Confidentiality: never logged, never in the repository, the web root or a URL; secrets only in environment variables or the certificate store |

## 5. Threats and controls per element

Status `Mitigated` means a control exists and a spec proves it; `Accepted` and `Gap` rows are explained in section 6. Rows T-01 to T-19 are the controls recorded before Phase 5, kept with their wording (some list additional Phase 5 specs).

### 5.1 Browser page and player (E1, E2) across TB1

| Id | STRIDE | Threat | Control | Verified by | Status |
|---|---|---|---|---|---|
| T-01 | T, E | Client forges stone types, rewards or outcomes | Intents only; allowlisted JSON fields; server draws and resolves | API-03, MYS-06 | Mitigated |
| T-06 | S, T | Cross-site requests from a malicious page | JSON-only content type, custom header (preflight never granted), no CORS | API-02, API-03, SEC-02 | Mitigated |
| T-07 | S | DNS rebinding | Loopback binding and a Host allowlist | API-08, SEC-01 | Mitigated |
| T-08 | T, I | XSS or external content injection | CSP `default-src 'self'`, no inline script or style in the shipped game pages (the transitional auth pages are replaced by the BFF, X-07), DOM text only (`textContent`) | API-05, G-04, SEC-01, SEC-08 | Mitigated |
| T-10 | T | Animation or presentation code changing an outcome | Results are committed before the browser sees them; presentation code has no path to the API, network or storage; cue scripts refuse runs whose timeline disagrees with the ledger; the HUD only interpolates towards the committed wallet; replays grant nothing | VIS-02, VIS-03, VIS-04, TOP-05 | Mitigated |
| T-11 | T | Malicious or broken visual theme | Same-origin static file under CSP; every value is clamped, unknown names dropped, colors validated; text is drawn on canvas, never injected as HTML | JS-THEME-02, API-05 | Mitigated |
| T-19 | T | Combo or Wild results chosen by the client | Combos and Wild choices are computed by the server from stone types fixed at PLACE, granted as ledger entries, sealed in the outcome hash and re-checked by the run invariants; the browser banner may only show committed grants | CMB-01, CMB-02, JS-CUE-06 | Mitigated |
| T-44 | T | Reaction results or Fire strengths chosen by the client, or forged on the way to the screen | Fire strengths are drawn from the run's HMAC stream at TOPPLE; targets and amounts are computed by the server, sealed in the outcome hash (run schema 3) and re-checked by the reaction invariants; the cue builder shows only committed firings and refuses forged, duplicated or missing ones | RCT-01, RCT-08, JS-CUE-07 | Mitigated (Phase 3) |
| T-20 | T, I | Clickjacking or MIME sniffing of any response | `frame-ancestors 'none'`, `X-Frame-Options: DENY`, `nosniff`, CORP/COOP `same-origin` on every response the application produces, including 404, 405, 500 and host-filter rejections | SEC-01 | Mitigated |
| T-21 | S | A page on another local origin (another port) reads or writes the API | No CORS headers at all; OPTIONS preflights get 405 without `Access-Control-*`; CORP `same-origin` blocks cross-origin reads | SEC-02, SEC-01 | Mitigated |
| T-22 | D | Keyboard, screen-reader or touch users cannot play | Landmarks, names, live regions, visible focus with 3:1 contrast, 44 px primary targets, reduced motion | A11Y-01..04 | Mitigated |

### 5.2 Loopback HTTP API (E3)

| Id | STRIDE | Threat | Control | Verified by | Status |
|---|---|---|---|---|---|
| T-09 | I | Information leakage in errors | Generic 500 with correlation id; details logged server-side only | API-04, SEC-01 | Mitigated |
| T-05 | T, I | Path traversal through `runId` | Strict id charset and a containment check under `data/` | REPO-06, API-06 | Mitigated |
| T-15 | E, I | Dev tooling reachable during normal play | `/dev/*` and `/api/v1/dev/*` exist only on a server started with `--dev` (404 otherwise); the sandbox uses its own config file, data directory, random key and port | DEV-01, DEV-04, SEC-03 | Mitigated |
| T-23 | I, E | Dev panel files fetched from a normal server through another spelling of the path (`//dev/`, `/dev./`, `/dev\`) | Static files of a normal server come from a provider that hides the dev directory by its resolved physical path | SEC-03 | Mitigated (Phase 5 fix) |
| T-24 | D | Oversized or slow requests | Pinned Kestrel limits (request line 8 KiB, headers 32 KiB and 100, body 256 KiB); intents 1 KiB and depth 4; oversized or slow bodies are 400, never 500 | SEC-04, API-03 | Mitigated |
| T-25 | T | Unexpected methods reach handlers (HEAD, PUT, DELETE, OPTIONS) | Endpoints are method-bound; a mapped path with another method is 405 with `Allow`, anything else 404 | SEC-02 | Mitigated |
| T-26 | E | Admin endpoints used during normal play | `/admin/config/validate` and `/admin/audit/verify` are mapped only with `--dev-admin` or `--dev`, and both are read-only | API-07, AUD-06 | Mitigated |
| T-27 | T, E | Hosting behaviour changed through `ASPNETCORE_*`/`DOTNET_*` variables or files next to the binary | The local account is trusted (section 1); listen addresses, host filter and environment name are set in code | - | Accepted (G-09) |
| T-28 | I | Kestrel's own protocol errors (malformed request, 414, 431) lack the security headers | They are produced before any middleware, with empty bodies and no content type | SEC-04 (statuses) | Accepted (G-09) |
| T-58 | I | `GET /api/v1/health` tells any caller of the API the build version, the active config version and the start time | Exactly four fields, no player data, paths or host details, no player file read; GET only (other methods 405), `no-store` and the security headers; loopback only in `LocalPrototype`; in `InternalShared` under the API's TLS, Host allowlist and trusted-proxy rules, without an identity and without rate limiting (ADR-0013) | API-10 | Mitigated (the versions are disclosed by design: the release scripts compare them) |

### 5.3 Use cases and rules (E4)

| Id | STRIDE | Threat | Control | Verified by | Status |
|---|---|---|---|---|---|
| T-02 | T, R | Double grant through retry, double click or crash | Idempotency key stored in the same atomic write as the mutation; revision check; run file then state commit | PLACE-03/04, TOP-02/03/07, SCN-02, AUD-02 | Mitigated |
| T-13 | I | Predictable draws | HMAC-SHA256 streams keyed by a local 32-byte key from the OS CSPRNG | DET-02 | Mitigated |
| T-29 | R | An economy mutation cannot be traced afterwards | Every commit appends a hash-chained audit record: kind, revisions, clock time, idempotency key, wallet and turns before and after, sequence and newest run | AUD-01, AUD-06 | Mitigated (Phase 5) |
| T-30 | T | A mutation changes the wallet outside TOPPLE, or TOPPLE grants something other than its ledger or spends turns | The audit verifier checks that PLACE never changes the wallet and that every TOPPLE changes it by exactly its run's ledger, read through the repository, and spends no turns | AUD-01, AUD-03 | Mitigated (Phase 5) |
| T-43 | D | A reaction-heavy sequence (Chains replaying Chains) multiplies TOPPLE or preview work, or loops | Depth, execution and reward caps are checked before every firing, event and grant; reaching a cap ends the run with `safetyLimitReached` and keeps every grant; only a replay fires a stone again; the validator bounds radius, targets and strength, requires caps that cover every guaranteed grant, and allows at most 100,000 executions, which bounds all reaction work | RCT-04, RCT-05, PERF-06, CFG-10 | Mitigated (Phase 3) |

### 5.4 File repository and data stores (E5, D1 to D7) across TB2

| Id | STRIDE | Threat | Control | Verified by | Status |
|---|---|---|---|---|---|
| T-03 | T, D | Torn or partial writes | tmp + flush + atomic rename; single backup; tmp discarded on load | REPO-01..03 | Mitigated |
| T-04 | T | Altered or semantically corrupt files | Outcome hash recomputed before a saved run is served; state invariants checked on load, with fallback to the backup | REPO-07, REPO-08 | Mitigated |
| T-17 | T | A released config edited in place, silently changing sequences already shown | Sequences are stamped with the config fingerprint and play their write-once snapshot; an installed version that differs from its frozen snapshot stops the server at start | SNAP-01 | Mitigated |
| T-18 | T | Tampered or damaged config snapshot | Snapshot fingerprint re-checked and schema + semantic validation before use; a mismatch fails the request instead of playing other values | SNAP-01 | Mitigated |
| T-31 | T, R | Audit records edited, removed, reordered or re-sealed | SHA-256 seal per record over its own bytes, previous-hash chain, sequence numbers, newest record compared with the committed state, Topple records compared with their runs | AUD-03 | Mitigated, see G-07 |
| T-32 | R, D | A crash or I/O error loses an audit record, or a torn line blocks the server | Appends happen after the commit, never fail it, and start on a new line; the verifier reports torn lines and revision gaps; the server always starts | AUD-04, AUD-05, AUD-07 | Mitigated |
| T-33 | D | A lost or damaged `local-player.json` starts a new player and hides the progress | The only stored player is adopted and the pointer rewritten (damaged copy kept); with several players the start is refused | BAK-03 | Mitigated (Phase 5 fix) |
| T-34 | T, D | A missing run file or a damaged random key | Never replaced silently: replay and retry fail, the audit reports `RunMissing`, a damaged key stops the start; recovery is a restore | BAK-04 | Mitigated |
| T-35 | T, D | Two server processes write one data directory | `.server.lock` held exclusively while a server runs | BAK-02 | Mitigated |
| T-36 | I | `rng.key` read from disk | The key is stored only as a DPAPI `DRKEY2` envelope; a copy on another account or machine cannot be unsealed | KEY-01 | Mitigated (ADR-0024) |
| T-52 | T | Two server instances sharing one store commit on the same revision: a lost update or a double grant | Every player save is a compare-and-swap on the revision the use case loaded; a lost race changes nothing and the use case retries from a fresh load, where a retried intent finds its stored answer and a stale one gets 409; correctness no longer depends on the in-process player lock | REPO-09, DBR-01 | Mitigated (Phase 6, ADR-0011) |
| T-53 | T, R | A future database adapter weakens the contract (a non-atomic update, a missing revision check, overwritable runs, an audit record outside the commit) | ADR-0011 requires every operation to map to one statement or one transaction; the documented schema is the target. The current Postgres adapter still opens separate connections for the run insert and the state commit (G-31), so it is not yet conformant | REPO-09 | Designed; the adapter is approval-gated |
| T-54 | I, E | Database credentials or a provider's service key leak (repository, browser, logs), or public client roles of a managed database reach the tables | Only the game server connects, as its own least-privilege role; credentials in an approved secret store or an environment variable, never in the repository or the browser; the documented schema enables row level security with no policies on every table. The current adapter creates only three tables and does not enable RLS, so this is a target, not a shipped control (G-37); the browser keeps `connect-src 'self'` | - | Designed (ADR-0011); open until an approved database and secret store exist |

### 5.5 Operator scripts and backups (F8, A9) across TB3

| Id | STRIDE | Threat | Control | Verified by | Status |
|---|---|---|---|---|---|
| T-37 | T | A backup misses a run or snapshot that its state references (hot backup) | Copy order follows the commit protocol: pointer, audit, states, then runs, snapshots and secrets, each group listed when its turn comes | BAK-01 | Mitigated |
| T-38 | T | A damaged or edited backup is restored | SHA-256 manifest; missing, changed, extra or out-of-directory files refuse the restore; the copy is staged and verified before it replaces `data\` | BAK-02 | Mitigated |
| T-39 | T, D | Restore under a running server, or a half-finished restore | Refused while any `.server.lock` is held; staging directory plus two renames; the previous data is kept as `data.before-restore-{timestamp}` | BAK-02 | Mitigated |
| T-40 | I | Backups or reports leak the key or player data | Backups and restore leftovers are gitignored and excluded from scans; reports hold aggregates only; the key is only ever the DPAPI envelope; `data\` and backups must live on an OS-encrypted volume (operator requirement, ADR-0024) | BAK-01, KEY-01 | Mitigated by volume encryption |
| T-41 | I | The playtest report sends data somewhere | It reads local files only and writes `data\reports\` | PLAY-01, G-04 | Mitigated |
| T-56 | T, D | An upgrade or a rollback loses player data, or hands player files migrated by a newer build to an older one | A pre-upgrade backup with the server stopped before every install; a failed health check restores it only when the data no longer matches it; a manual rollback keeps the data unless the newer build migrated the player files or runs past what the previous version reads, which is refused until `-RestoreData`; installing a version older than the data is refused; every restore keeps the replaced data as `data.before-restore-<timestamp>` | DEP-03, DEP-05 | Mitigated (Phase 6) |
| T-57 | T, D | A release script stops a process that is not this deployment's server (a reused PID, an edited PID file, another deployment's or a developer's server) | A PID is stopped only if its start time equals the recorded one and its command line is `dotnet.exe` running the recorded `DominoRush.Server.dll` inside `<DeployRoot>\versions\`; anything else is refused and left running, and an unreadable command line counts as foreign; PID files of exited processes are removed; `.deploy.lock` serialises the scripts | DEP-04, DEP-02 | Mitigated (Phase 6) |

### 5.6 Dev sandbox (E6) across TB4

| Id | STRIDE | Threat | Control | Verified by | Status |
|---|---|---|---|---|---|
| T-16 | T | Dev config change mixing old and new values | Apply validates with the game's schema and rules, then writes, swaps and restarts the dev player in one locked, revision-checked unit; a changed file restarts the player at the next start | DEV-05, DEV-06 | Mitigated |

### 5.7 Build, test and supply chain (TB5)

| Id | STRIDE | Threat | Control | Verified by | Status |
|---|---|---|---|---|---|
| T-14 | T, E | Supply chain | Three pinned packages with reviewed licenses (`THIRD_PARTY_NOTICES.md`); cleared sources; SDK pinned exactly | G-01..G-03 | Mitigated |
| T-12 | I | Browser used by the spec runner reaching a network | Approved Edge version checked against the register; throwaway profile; black-hole proxy for every non-loopback request (an enterprise policy otherwise tries to download a remote list at start-up) | VIS-03 | Mitigated |
| T-42 | T | A new file type (`.cmd`, `.svg`, binary data) slips past the URL scan or the asset inventory | The scan reads every non-binary file whatever its extension; the inventory refuses binary content in any file | G-03, G-04 | Mitigated (Phase 5) |
| T-55 | T | A tampered or damaged release package is installed (changed, extra or missing files, paths that leave the version folder, files and manifest both replaced) | The SHA-256 manifest is verified before anything is written (zip entries hashed from the archive, a folder in place), unsafe paths are refused, each installed version is verified again before every start, and one version number names one build; the manifest SHA-256 printed by the packager is recorded with the release and pinned with `-ExpectedManifestSha256` | DEP-01, DEP-02 | Mitigated; a publisher signature needs an approved code-signing certificate (`PENDING`) |

### 5.8 Phase 4 progression (E3, E4, E6)

Reviewed on 2026-12-09 for the two progression intents (`POST /api/v1/upgrades/capacity`, `PUT /api/v1/legacy-loadout`), the progression granted by TOPPLE and the dev progression tools (ADR-0008 to ADR-0010).

| Id | STRIDE | Threat | Control | Verified by | Status |
|---|---|---|---|---|---|
| T-45 | T, E | The client names its own upgrade price or capacity, or its own items and ranks | Intents only: the upgrade body is `{expectedRevision}`, the loadout body `{expectedRevision, items}` with item ids only (strings, at most 16); the server prices the upgrade and checks that every item is defined, owned, unique and fits the slots | SEC-05, LEG-02, UPG-02 | Mitigated |
| T-46 | T, R | Charge spent twice, or capacity bought without paying, through a retry, double click or crash | Idempotency key looked up before the revision check, idempotency record in the same atomic write; refusals (`NotEnoughCharge`, `CapacityAtMaximum`) change nothing; the audit kind `Upgrade` is verified as exactly price-for-step with no new room filled | UPG-02, AUD-08 | Mitigated |
| T-47 | T | Charge, level, multiplier, Perfect claims, Legacy ranks and card copies or the Freeze bank change outside their rules | Changed only by the TOPPLE commit from the run's progress record (sealed by the `outcome-v4` hash and checked by the run invariants), by an upgrade, or by a dev tool; the audit verifier compares every progression balance of a TOPPLE with its run (`ChargeMismatch`, `ProgressMismatch`) and requires PLACE and loadout changes to change none | CHG-02, DET-04, AUD-08, AUD-09 | Mitigated |
| T-48 | T, E | The loadout is swapped in the middle of a sequence to change its draws or result | The first PLACE locks the loadout with its ranks into the sequence; a change is refused with `422` while the sequence has stones | LEG-02 | Mitigated |
| T-49 | I, T | Legacy drops, Lucky rolls or Perfect targets are predicted or chosen by the client | Legacy stones carry a hidden token that never reaches the client; drops and rolls use the run's own server streams; targets come from a server stream per player and generation and only from templates the player can meet | LEG-01, LEG-03, PFT-01 | Mitigated |
| T-50 | D | Progression effects grow without bound (multiplier, stacks, replays, bank) or a cap cuts a promised grant | Validated caps: multiplier at most x2 (v4 x1.5), ranks at most 10 with surplus Charge instead of stacking, Freeze bank cap, Chain replays at most 3, `maxAbilityExecutions` at most 100,000, and the progression stage's entries reserved below `maxRewardEvents` | CFG-11, MUL-01, FRZ-01, LEG-03 | Mitigated |
| T-51 | E | Dev progression shortcuts (grant Charge, set level, give an item, new target) used during normal play | Mapped only with `--dev` (404 otherwise), revision checked, audited as `Other`; the incentive endpoint is read-only and bounded to 5,000 cycles | DEV-07 | Mitigated |

### 5.9 Identity and the shared host (E3, D8) across TB1 and TB6

Reviewed on 2026-12-08 for the Phase 6 authentication modes (`dev-users`, `jwt`), the identity map (`IPlayerDirectory`, `data\identities\`), per-identity rate limiting and the `InternalShared` host mode (ADR-0013, [internal-shared.md](internal-shared.md)). Findings and residual risks: [security-review.md](security-review.md).

| Id | STRIDE | Threat | Control | Verified by | Status |
|---|---|---|---|---|---|
| T-59 | S, T | A forged or tampered bearer token is accepted | Signature checked only with the configured keys; algorithm allowlist; `alg` `none` refused; key-injection header members (`jku`, `x5u`, `jwk`, `x5c`, `crit`) and JWE members refused; `kid` required for RS256 and ES256 and bound to a key of that algorithm; at most 8 KB, three strict base64url parts, no duplicate JSON members | AUTH-01, AUTH-02 | Mitigated |
| T-60 | S | An expired or not-yet-valid token is replayed | `exp` required; `exp`, `nbf` and `iat` checked with 60 seconds of skew; exact `iss`; `aud` as a string or an array | AUTH-03, AUTH-06 | Mitigated (a stolen token stays usable until its `exp`; the lifetime is set by the identity provider) |
| T-61 | S, E | Algorithm confusion: an HS256 token signed with a public key as the HMAC secret | HMAC only ever with the secret from the configured environment variable; RS256 and ES256 only with public keys of that algorithm; the default allowlist holds only algorithms with configured key material | AUTH-02 | Mitigated |
| T-62 | S, T, I | A bad key file: private keys on the server, weak RSA keys, EC points off the curve (invalid-curve attack), an oversized file | Public keys only (private or symmetric key material refuses the start); RSA 2048-8192 bits; P-256 points checked on the curve; at most 64 KB and 32 keys; unusable keys skipped with a start-up note; the file is read locally, never fetched | AUTH-04 | Mitigated |
| T-63 | E, T, I | A player changes another player's state or reads its runs | The server resolves the player from the authenticated identity on every request; the client never sends a player id; runs are read only under the requesting player; idempotency keys are per player | SEC-06, AUTH-05, AUTH-06 | Mitigated |
| T-64 | S | `X-Dev-User` sent from the network to act as any player | `dev-users` only in `LocalPrototype`, which listens on loopback only; `InternalShared` requires `jwt`; other combinations stop the start with exit code 2 | AUTH-05, HOST-01 | Mitigated (on the machine itself `dev-users` proves nothing, by design) |
| T-65 | I | Subjects or tokens leak into files, logs or backups | Bindings store only the provider-scoped subject hash; tokens and subjects are never logged (failure reason and correlation id only); a token in the URL is never read; the browser keeps tokens in memory only; the display name never comes from a token claim | SEC-06, AUTH-07 | Mitigated |
| T-66 | T, D | Racing or tampered identity bindings create a second player or move an identity to another player | One immutable binding file per identity, written by an atomic create-only rename and never overwritten; the binding precedes the create-only player save; concurrent first requests in threads or processes converge on one player; a damaged or mismatched binding fails closed (500) instead of creating a player; a binding without a document is completed | AUTH-07 | Mitigated (a consistent edit by someone with write access to `data\` is not detected; the local account is trusted, section 1) |
| T-67 | D | Request floods by one identity or by clients without an identity | A token bucket per identity (default 10 per second, burst 30 in `InternalShared`); a smaller bucket per client address for API requests without an identity; 429 with `Retry-After`; static files and health never limited; Kestrel request limits (T-24); capacity measured with 50 concurrent players | HOST-04, LOAD-01 | Mitigated (limits per process; network floods belong to the gateway and the firewall) |
| T-68 | E, I | The shared host starts without TLS or authentication, or with dev or admin tools | Start-up validation fails closed before the data directory is touched (exit code 2): `InternalShared` requires `jwt`, `--listen`, `--allowed-hosts` and exactly one TLS option and refuses `--dev`, `--dev-admin` and `--dev-config`; `LocalPrototype` refuses the shared options; `ExternalProduction` is not representable | HOST-01, HOST-02 | Mitigated |
| T-69 | S, T | Proxy bypass or forged forwarded headers (a spoofed client address to escape rate limits, a fake HTTPS flag) | Connections only from `--trusted-proxy` addresses (403 otherwise); `X-Forwarded-For` and `X-Forwarded-Proto` only from them, last hop only, both together; `X-Forwarded-Host` ignored; plain HTTP at the proxy 403; the `ASPNETCORE_FORWARDEDHEADERS_ENABLED` shortcut disabled | HOST-02 | Mitigated |
| T-70 | T, I | Protocol downgrade, TLS stripping or DNS rebinding on the shared host | TLS 1.2 and 1.3 only; a certificate with a private key, valid now and allowed for server authentication (warning 30 days before expiry); HSTS `max-age=31536000` on every HTTPS response; exact Host allowlist without wildcards or ports, any other `Host` 400 | HOST-03, HOST-02 | Mitigated (the first visit before HSTS relies on the approved internal DNS and certificate, `PENDING`) |

## 6. Known gaps and accepted risks

| Id | Gap | Why it is acceptable now | What closes it |
|---|---|---|---|
| G-01 | `data/secrets/rng.key` protection at rest. | LocalPrototype, single user account | Closed 2026-12-14: the key is a DPAPI `DRKEY2` envelope with a one-time legacy encryption (KEY-01, ADR-0024); a vault stays optional. |
| G-02 | No authentication. Acceptable only for `LocalPrototype` on loopback; `InternalShared` requires approved internal auth, DNS and certificates. | Loopback only, one player | Phase 6: built (`dev-users` on loopback, `jwt` with the built-in validator, ADR-0013); a shared deployment waits for the approved identity provider (`PENDING`) |
| G-03 | Plain HTTP on loopback. TLS needs an organisational certificate (later phase). | Traffic never leaves the machine | Phase 6: built (`InternalShared` TLS 1.2/1.3 and HSTS, or a trusted gateway); waits for the internal-CA certificate and DNS name (`PENDING`) |
| G-04 | SAST/SCA baseline. | No third-party code is used | Closed 2026-12-14: SAST is the SDK's built-in Roslyn analyzers at `AnalysisLevel=latest` with `TreatWarningsAsErrors` (a clean `dotnet build` is the gate, 0 findings); SCA is `dotnet list package --vulnerable --include-transitive` in `scripts/security-scan.ps1` and CI (0 vulnerable packages in 5 projects). Re-run both on every change. |
| G-05 | No explicit `Origin`/`Sec-Fetch-Site` check for mutations. | The JSON content type and the custom key header force a preflight that is never granted (T-06, T-21) | Phase 6 chose bearer tokens kept in browser memory, never cookies (ADR-0013): a cross-site request carries no identity, and `Authorization` and `X-Dev-User` need the same preflight. Required only if cookie authentication is ever added |
| G-06 | `state.json` grows with the topple history, and every commit reads it twice (use case and audit). | About 1 MB after 120 TOPPLEs with the v2 previews in the idempotency log; PLACE p95 stays far below 200 ms (docs/performance-report.md) | History paging or a database adapter (Phase 6) |
| G-07 | The audit chain is unkeyed: it detects edits, removals and reordering, not a complete rewrite of `audit.jsonl` and `state.json` by someone with write access to `data\` (who also holds the key). | The local account is trusted (section 1) | Copy the verify report's `headHash` elsewhere; append to an approved write-once audit store (Phase 6) |
| G-08 | Backups carry the key and every player file. | Same protection as `data\`; gitignored | Closed 2026-12-14: the key travels only as the DPAPI envelope; `data\` and backups must sit on an OS-encrypted volume, and the manifest checks still verify every file (BAK-01, ADR-0024). |
| G-09 | Kestrel protocol errors without security headers (T-28) and hosting environment variables (T-27). | Empty bodies; trusted local account | Locked-down service account and environment for `InternalShared` |
| G-10 | Before Phase 5 there was no audit ledger beyond the topple history. | Resolved in Phase 5 by `audit.jsonl` (AUD-01..07). Saves from before Phase 5 show a `BeforeFirstRecord` gap at their first audited commit. | - |

## 7. How to extend this model

Add one row per new element, endpoint or rule, in the section of its element, with the next free `T-` id, and keep the "Verified by" column pointing at a spec. For each new **mutation endpoint** (Phase 4 examples: `PUT /api/v1/legacy-loadout`, the capacity upgrade endpoint), check and record:

1. Intent only: allowlisted JSON fields through `StrictJson`, no client-supplied amounts or results (T-01).
2. `Idempotency-Key` header, idempotency record stored in the same atomic write, `expectedRevision` checked after the key lookup (T-02).
3. The commit goes through `GameContext.Repository`, so it is audited automatically: its kind is `Other` with `request.operation` set, unless `AuditKinds.Infer` gains a kind. If it changes a balance, add the balance to `AuditBalances.Capture` and a rule to `AuditVerifier` (T-29, T-30).
4. Method-bound mapping (405 for other methods comes for free) and a structured error for every rule rejection (T-25, T-09).
5. A spec in the style of AUD-01 and AUD-02 that proves one audit record per commit and none per retry.

For new **rules**, add Tampering and Denial-of-service rows as was done for the Phase 3 reactions (T-43, T-44): caps enforced by the Domain, `safetyLimitReached` reported, ledger entries with their own `sourceType` (the audit verifier and the playtest report group ledger entries by reward type and source generically), and presentation that shows only committed results.

Template:

| Id | STRIDE | Threat | Control | Verified by | Status |
|---|---|---|---|---|---|
| T-xx | T | ... | ... | SPEC-xx | Mitigated |

## 8. Server-side sign-in delta (BFF, ADR-0035; reviewed 2026-12-15)

Scope: `--auth oidc` with an authorization-code + PKCE exchange on the server, an opaque HttpOnly
session cookie, CSRF double submit and a shared-store-ready session interface. The browser sign-in
pages and any token in JavaScript are deleted.

| Id | STRIDE | Threat | Control | Verified by | Status |
|---|---|---|---|---|---|
| T-71 | S | A token stolen from the page is replayed as the player | No access or id token ever reaches the browser; the cookie carries an opaque 256-bit id only | AUTH-11, AUTH-15 | Mitigated |
| T-72 | T | A forged or edited transaction cookie changes the provider answer | DataProtection-signed cookie plus state, nonce and PKCE verifier held server-side; a tampered value is refused | AUTH-10, AUTH-16 | Mitigated |
| T-73 | S | Login CSRF: an attacker signs the victim into the attacker's account | The state binds the callback to this browser's transaction; the transaction is single-use and cleared | AUTH-10 | Mitigated |
| T-74 | T | A cross-site page submits a mutation with the victim's cookie | Every unsafe cookie-authenticated request needs `X-CSRF-Token` equal to the session's token; a mismatch is 403 and changes nothing | AUTH-12 | Mitigated |
| T-75 | I | A secret, token or subject leaks to the client, disk or logs | Only the subject hash is bound; the client bundle, state and cookies contain neither token nor secret; the client secret comes from one environment variable and is never logged | AUTH-11, SEC-06 | Mitigated |
| T-76 | E | Session fixation or an id guessed by an attacker | 256-bit random ids and CSRF tokens, rotated daily and on renewal; the old id dies at rotation | AUTH-13, AUTH-15 | Mitigated |
| T-77 | D | Expired sessions accumulate and exhaust memory | The in-process store prunes expired entries on access; the production adapter must set the same TTL | AUTH-15 | Mitigated (single instance) |
| T-78 | S | An open redirect after sign-in sends the player to another origin | `returnUrl` accepts only a local path, never a scheme, host, protocol-relative form or `/auth` route | AUTH-16 | Mitigated |
| T-79 | R | An authorization code is replayed | PKCE binds the code to the verifier; the transaction is consumed on first use | AUTH-10, AUTH-16 | Mitigated |

Known gaps, external until W4: the shared session store (Redis) is an interface implementation, not
provisioned; revocation on provider-side password change relies on the seven-day session lifetime
(no refresh token is stored); the real tenant, consent screen, redirect URI and client secret are
release inputs. A compromised host can read the DataProtection key ring under the data directory,
which is why it never lives in the repository.
