# Execution plan - close every implementable gap

Owner directive (2026-12-09): finish the project in phases, one after another, and do not leave a
reachable gap open. Work proceeds phase by phase. Each phase is: design/spec -> code -> specs ->
docs -> full verification -> commit/push -> CI green. `[EXT]` marks a step that needs a real
account, domain, certificate authority, host or purchase; for those we still build the code path,
a local simulation, the runbook and the tests, and we only stop at the external credential itself.

Baseline: v0.7.1, 215/215 specs, CI green, release published, live servers at 5080/5081/5082.

## Phase 0 - Baseline and tracking

- [x] Open-world policy, CI, release workflow, live DEV/PRODUCTION/PILOT.
- [x] v7 unbounded turns, replays removed, compact sequence panel.
- [x] v10 raises the per-run sequence safety bound to 10,000 stones (ADR-0032).
- [x] v11 side-game envelope + Merge Island event, API and screen (ADR-0038).
- [x] v14 one item per spark, Coin Master-style Merge Island motion and non-blocking toasts.
- [x] Quality recovery and 2.8 s TOPPLE cap; custom DEV amounts.
- [x] Snapshot this plan on the GitHub board and keep each phase's issue updated.

## Phase 1 - Storage foundation (#21)

- [x] Introduce a storage-layout abstraction (state path + data directory).
- [x] Decouple `AuditLog`, `AuditVerifier` and `LocalPlayerRecovery` (and keep `LocalGameHost.Repository` as the file composition root for now)
      from `FileGameRepository`.
- [x] No behavior change: 215/215 specs pass unchanged.

## Phase 2 - SQLite store (#22)

- [x] Pin `Microsoft.Data.Sqlite`, add the package source allowlist and `THIRD_PARTY_NOTICES`.
- [x] Implement `SqliteGameRepository`: create-only insert, revision CAS, insert-only runs, local
      pointer, ordered player list; store the audit beside the database through Phase 1.
- [x] Add `REPO-10` contract conformance and `DBR-02` two-instance race.
- [x] Add `--store sqlite --database ...`; keep the file store as the default; migrate-free start.
- [x] Add an ops/backup path: `backup-data.ps1` refuses a hot SQLite copy until the server is stopped.

## Phase 3 - PostgreSQL store and shared pilot (#23)

- [x] Pin `Npgsql`; implement the repository against `docs/db/postgresql-schema.sql`.
- [x] Run the contract and two-instance specs against a real local PostgreSQL (portable binaries).
- [x] Add `scripts/migrate-data-to-store.ps1` and `--migrate-from`; verify every replay and audit after migration.
- [x] Store-aware backup/restore (`backup-postgres.ps1`/`restore-postgres.ps1`) and migration runbook.
- [ ] `[EXT]` Real shared service/region/residency purchase.

## Phase 4 - Protection at rest (#6)

- [x] Encrypt `data/secrets/rng.key` with Windows DPAPI and document the encrypted-backup volume policy (or an approved
      equivalent), with an explicit no-op path for non-Windows/tests.
- [x] Startup unlock, one-time legacy migration, rotation/restore policy and wrong-user failure; audit exact.
- [x] Specs for a tampered envelope, legacy migration and the backup/restore round trip.

## Phase 5 - Identity provider (#9)

- [x] Add a standards-based OIDC configuration (issuer, audience, JWKS/keys, client id, scopes).
- [x] Browser sign-in with authorization-code + PKCE; token kept in sessionStorage only.
- [x] Provider-agnostic validation; keep `dev-users` for local and `jwt` for pre-issued tokens.
- [x] Add local issuer/token simulations (`TestIssuer`, AUTH-06/AUTH-08, JS-OIDC-01); no production secret in the repository.
- [ ] `[EXT]` Real tenant, users, consent and client secret.

## Phase 6 - TLS, host and unattended operation (#10, #11, #12)

- [x] Local CA/certificate script for `localhost` (`new-dev-cert.ps1`); certificate-store and PFX start options.
- [x] `--allowed-hosts`, HSTS, SNI and proxy trust covered by HOST specs.
- [x] Hardened host runbook: locked service account, firewall rule, least privilege.
- [x] Unattended start: per-user Startup shortcut install/uninstall (`install-autostart.ps1`); a service or schtasks entry remains an admin choice.
- [ ] `[EXT]` Real DNS name, internal CA certificate, host and firewall opening.

## Phase 7 - Signed packages (#13)

- [x] Sign the DLLs in the package with an Authenticode certificate; verify publisher.
- [x] Self-signed test certificate for CI/local; pin the manifest SHA-256 in install.
- [ ] `[EXT]` Real code-signing certificate and timestamp service.

## Phase 8 - Security scanning (#7)

- [x] Add `security-scan.ps1` (inventory, URL scan, NuGet vulnerabilities) to verification and CI.
- [x] Run a baseline scan (no vulnerable packages in 5 projects) and record it; keep CI green.

## Phase 9 - Balance decision and audit (#14, #15)

- [x] Decide B-13: live (no lock) is the accepted prototype default; a later lock remains a new config version.
- [x] Audit B-01..B-12 defaults (all are config keys), run the incentive report and record the decisions.
- [x] No value change means no new config version; decisions and defaults are recorded.

## Phase 10 - Live events (#18)

- [x] Event window schema (id, title, half-open UTC window, theme), validation and v8 versioning.
- [ ] Economic event modifiers: deliberately deferred; the MVP is presentation-only so runs/audit/replay stay exact.
- [x] UI banner and event theme; EVT-01 covers start/end boundaries and an active event.

## Phase 11 - Splitter and branching (#17)

- [x] Design decision: Splitter/branching is deferred after v1 by ADR-0029; a spec must prove determinism and caps.
- [x] Splitter MVP: forward reward split, disabled in v9, deterministic and capped (ADR-0031); branching remains future.
- [x] SPL-01 covers forward targets, caps, empty-target refusal and the outcome-hash seal; full branching specs remain future.

## Phase 12 - Groups and social (#16)

- [ ] Groups/social: deferred product track by ADR-0029; needs consent, moderation and a cross-player store.
- [ ] Public profile summary and presence; no chat and no personal data.
- [ ] Moderation/report primitives and rate limits; threat-model update.
- [ ] Specs for consent, block, privacy and cross-player isolation.

## Phase 13 - Public production readiness (#19)

- [x] Production configuration, Dockerfile/compose and `docs/public-production.md`.
- [x] `Dockerfile`, `docker-compose.yml`, privacy/terms templates; no purchase required.
- [x] Legal/privacy templates, data-retention and deletion runbook.
- [ ] `[EXT]` Domain, hosting, store accounts, legal review.

## Phase 14 - Engine evaluation (#20)

- [x] ADR-0028 compares Canvas 2D with an engine; no engine is adopted without a license review.
- [ ] Keep the renderer contract and a migration checklist; no dead engine code.

## Phase 15 - Release and closure

- [x] Full verification (228/228), load/performance evidence, live smoke on all three modes.
- [x] Tag v1.0.0, publish the release, update `STATUS.md`/`ROADMAP.md` and close completed issues.
- [x] Leave only `[EXT]` steps and the explicit post-v1 product tracks.

## Rules

- A phase ends only with full `scripts/offline-check.ps1`, CI green, docs and a commit.
- Never edit a released config version; a value change ships as a new `game-config.vN.json`.
- Server stays authoritative; presentation never changes outcomes; replay and audit stay exact.
- No secrets, player data or backups in the repository.
