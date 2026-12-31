# Architecture (Phases 0-5 + visual and animation system)

## Layers

```text
Browser (wwwroot: HTML, CSS, ES modules, Canvas 2D, Web Audio)
   app.js            composition root: intents, HUD, buttons, summary
   presentation/     animation event system + director, scene, camera, effects (pure; no DOM or I/O)
   render/           rendering adapters: Canvas 2D, Web Audio (swappable behind contract.js)
   |  intents only: PLACE {expectedRevision}, TOPPLE {expectedRevision, sequenceId, animationMode}
   v  + Idempotency-Key header, same-origin JSON
DominoRush.Server          Kestrel on loopback, host filtering, CSP/security headers,
   |                       strict allowlisted JSON bodies, error mapping (no stack traces)
   v
DominoRush.Application     use cases: EnsureLocalPlayer, GetBootstrapState, PlaceStone,
   |                       ToppleSequence, GetToppleReplay, ValidateConfig; idempotency log; DTOs;
   |                       ConfigFingerprints + SequenceConfigs (which config a sequence plays)
   v
DominoRush.Domain          pure rules: TurnMath, WeightedDraw, PlaceRules, SequencePreviewRules,
   ^                       ComboRules (combos + Wild optimizer), ToppleEngine (own activations,
   |                       combos, FIFO reaction queue, caps), ToppleResolver, TimelineBuilder,
   |                       ToppleCommit, OutcomeHasher, StateInvariants, GameConfigValidator.
   |                       No I/O, clock or random globals.
DominoRush.Infrastructure  SystemClock, CryptoIdGenerator, HmacRandomStreamFactory, ServerKeyStore,
                           AtomicFileWriter, FileGameRepository, JsonSchemaSubsetValidator,
                           FileGameConfigProvider, FileConfigSnapshotStore, LocalGameHost (composition root)
```

The Domain receives `now`, a random stream factory and ids as arguments. Only Application reads `IClock`, and only Infrastructure touches files, the real clock, or the OS random generator. `DOM-01` enforces this with a source scan.

## PLACE

1. Validate the key and body. The body allowlist is `expectedRevision` only; a stone type or reward field gets `400`.
2. Lock the player and load `state.json`.
3. Look up the idempotency key **before** checking the revision. A retry carries the old revision by design. Same fingerprint returns the stored response; a different fingerprint gets `409`.
4. Check the revision (`409` on mismatch).
5. Choose the config (`SequenceConfigs`, ADR-0006): the active version for an empty sequence, otherwise the config the sequence was stamped with. The first PLACE of a sequence stamps its config fingerprint and writes the write-once snapshot before the state that references it.
6. `PlaceRules.Place`: regenerate turns lazily, reject without turns (`422`, nothing written), draw a stone from the `place|{player}|{sequence}|{position}` stream, and fix the stone's attributes at placement. Mystery stones also get a hidden token from the same stream.
7. Check invariants, then save state + idempotency record in one atomic write, as a compare-and-swap on the revision loaded in step 2 (ADR-0011): if another server instance sharing the store committed first, nothing is written and the use case runs again from step 2. The response carries the preview, computed by the same engine as TOPPLE:
   - Guaranteed: base rewards, achieved combos and fixed reaction grants.
   - Possible: Mystery ranges, Fire burst ranges, replayed Mystery outcomes and the next combo tiers.
   - The Wild choices, and a warning when the sequence reaches a cap.

## TOPPLE

1. Validate, lock, run the idempotency lookup, then check the revision, the sequence id (`409`) and that the sequence is non-empty (`422`).
2. Resolve with the sequence's config: its stamped snapshot, or for a Phase 1 sequence the installed file of its version (`422 ConfigVersionUnavailable` if neither exists).
3. `ToppleResolver.Resolve(snapshot, config, runId, random)` runs in the section 4.3 order. Steps 2 to 4 are `ToppleEngine`, which the preview runs too (ADR-0007):
   1. Resolve Mystery outcomes. Each stone has its own stream: `topple|{runId}|{stone}|{hiddenToken}`.
   2. Activate each stone left to right, one ability execution per stone, with its base rewards and its Mystery outcome. A Fire, Lightning or Chain stone also plans its firing: one queued effect per target.
   3. Evaluate combos with `ComboRules` (Collection, Streak, Interaction; Wild stones by exact value maximization, ADR-0005) and add one guaranteed `Combo` entry per grant on the anchor stone.
   4. Run the FIFO queue of reaction effects. Each effect grants `Reaction` entries on its target. A Chain replay that re-activates a reaction stone appends that stone's firing one level deeper. Fire strengths come from the `topple-reaction` stream of the run.
   5. Caps (`maxActivationDepth`, `maxAbilityExecutions`, `maxRewardEvents`) are checked before every firing, event and grant. Hitting a cap sets `safetyLimitReached` and never fails the run or removes a grant; the validator makes the caps large enough for every guaranteed base and combo grant.
   6. Build the ledger and totals.
   7. Build the timeline from the ledger only (version 2 adds `ComboBonus` events, version 3 adds `ChainReaction` events).
   8. Compute a SHA-256 outcome hash (run schema 2 also covers the config fingerprint, the Wild choices and the combos; schema 3 adds event depths, abilities, targets and the reaction firings).
4. `ToppleCommit.Apply` credits the totals, consumes the sequence, opens a new empty sequence, appends history, and leaves turns untouched.
5. Persist per ADR-0002: write the immutable run file, then do the atomic state replace. The state replace is the commit point.
6. The response is a pure mapping of the saved run. `GET /topples/{runId}` returns the same bytes, without randomness.

The animation mode is stored as presentation metadata. It is not an input to resolution and is excluded from the outcome hash. `TOP-05` and `DET-03` prove identical outcomes and identical random draws for Normal, Fast and Skip.

## Presentation (browser)

The browser presents committed results; it never decides them. See [VISUAL_ARCHITECTURE.md](VISUAL_ARCHITECTURE.md) and ADR-0004.

- `presentation/cues.js` turns a committed run into a frozen cue script. Each ledger entry is presented exactly once, a `ComboBonus` banner may show only the committed grants of its combo, and a run whose timeline disagrees with its ledger is refused, so the UI falls back to the saved summary.
- `presentation/director.js` plays cues on the scene, camera, effects and wallet display with an injected clock. The HUD only interpolates towards the committed wallet from the TOPPLE response.
- `render/canvas2d-renderer.js` is one adapter behind `render/contract.js`. `app.js` composes it; no presentation module imports it.
- Visuals per `visualToken` come from `wwwroot/visual/theme.default.json`. `/lab.html` previews every preset without calling the API.
- VIS-01..04 and the 27 browser specs run by VIS-03 in the approved Edge prove these rules.

## Persistence layout (`data/`, gitignored)

```text
data/
  .server.lock                 exclusive while a server process runs (delete-on-close)
  local-player.json            id of the single LocalPrototype player
  secrets/rng.key              32-byte local server key for the HMAC random streams
  players/{playerId}/state.json      schemaVersion, PlayerState, idempotency records (newest 500)
  players/{playerId}/state.json.bak  previous committed state (one backup)
  players/{playerId}/runs/{runId}.json  immutable topple runs (replays)
  config-snapshots/{version}.{fingerprint}.json  write-once configs of started sequences (ADR-0006)
  identities/{provider}/{subjectHash}.json  dev-users and jwt only: create-only identity bindings (ADR-0013)
```

`AtomicFileWriter` writes `*.tmp` with write-through and a flush to disk, copies the old file to `.bak`, then renames over the target. Copy and rename are retried briefly, because Windows endpoint scanners can hold a fresh file open for a moment. On load:

- A leftover `.tmp` is discarded.
- An unreadable main file falls back to `.bak`, and so does one that parses but breaks a section 9.2 invariant. The damaged copy is kept as `.corrupt`.
- A future `schemaVersion` is refused without overwriting the file. Schema 1 (Phase 1) documents are migrated to schema 2 when read; schema 1 runs keep their Phase 1 hash form (SNAP-02, SNAP-03).
- If both copies are unusable, the server refuses to start instead of silently creating a new player.
- Saved runs are served only after their outcome hash is recomputed from the stored contents and matches (REPO-07).

Idempotency records are kept for the newest 500 mutations. Rejected intents are not recorded. See ADR-0003.

## Configuration

- `config/game-config.<version>.json` is validated in two steps:
  - Structure: checked against `config/game-config.schema.json` by the built-in `JsonSchemaSubsetValidator`. Unsupported keywords and non-local `$ref`s are errors.
  - Semantics: checked by `GameConfigValidator`, covering Mystery positivity, cross references, caps, unlock levels and the hard turn rules.
- The file name must match `configVersion`, so a balance change needs a new file and version.
- All installed versions stay loaded. New sequences use the newest version; existing sequences resolve with the config they were stamped with (`TOP-06`, `SNAP-01`).
- A released version is immutable: at start, an installed file whose fingerprint differs from a snapshot already frozen for its version stops the server with an explanation (ADR-0006).

## Host mode and security controls (LocalPrototype)

- Kestrel listens on loopback only. Host filtering accepts only `localhost`, `127.0.0.1` and `[::1]`.
- Every response carries a CSP with `default-src 'self'; connect-src 'self'; font-src 'none'; frame-ancestors 'none'`, plus `nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer` and COOP/CORP. API responses also carry `Cache-Control: no-store`.
- Mutations require `Content-Type: application/json` and a custom `Idempotency-Key` header, so cross-site form posts are rejected and cross-origin scripts need a CORS preflight, which is never granted.
- `500` responses contain only a generic message and a correlation id. The exception is logged server-side.

## Dev sandbox (`--dev`, development only)

`run-dev-server.cmd` (`scripts\run-server.ps1 -Dev`) starts the server with `--dev` on port 5081 and the data directory `data/dev/`. Without `--dev` none of the following exists: `/dev/*` answers 404 (`DevEndpoints.HideDevPanelAsync`), `/api/v1/dev/*` is not mapped, and bootstrap reports `featureFlags.devTools: false`, which hides the DEV strip on the game page.

```text
wwwroot/dev/ (panel)  ->  /api/v1/dev/*  (Server: DevEndpoints)
                             |
Infrastructure: DevSandbox   loads/creates config/dev/game-config.dev.json, validates it with the installed
                             schema + GameConfigValidator (+ configVersion must be "dev"), DevConfigProvider
                             (the play config), fingerprint marker data/dev/dev-config.applied, DevRandom
Application:    DevOddsAnalyzer  exact odds from PlaceRules.EligibleStones, expectations, TimelineBuilder pacing
                DevSimulator     PlaceRules.Place + ToppleResolver.Resolve in memory, seeded streams, nothing saved
                DevPlayerTools   refill, place-many (real PLACE rule), restart, install-config-and-restart
```

- The sandbox plays only the version `dev` and never loads or writes `config/game-config.v*.json` or `data/` outside `data/dev/`.
- Applying a config (`PUT /api/v1/dev/config`) validates the draft, then, under the player lock and with the expected revision, writes the file atomically, swaps `DevConfigProvider` and restarts the player (`PlayerFactory` state, same player id, revision + 1, empty idempotency log). No PLACE or TOPPLE can interleave, so a sequence is never resolved with values it was not built with. Old runs become orphans and are never served.
- At start the fingerprint of the parsed dev config is compared with the marker; a changed file restarts the existing dev player, an unchanged one keeps it (`DEV-06`).
- Dev shortcuts are revision checked (a repeat gets `409`) and are not recorded in the idempotency log: they are tools, not game intents. `place-many` runs the real PLACE rule, so it draws exactly the stones the same clicks would (`DEV-06`).
- The panel uses the presentation's own `buildToppleScript` and the visual theme to show on-screen TOPPLE lengths; it never imports the game API client.

## Phase 5 hardening: audit ledger, recovery, backups and the HTTP surface

```text
Use cases --(GameContext.Repository)--> AuditingGameRepository --> LocalPlayerRecovery --> FileGameRepository
                                         | 1. read the state being replaced (inner LoadAsync, under the player lock)
                                         | 2. commit through the inner repository (the atomic state replace)
                                         | 3. AuditLog.Append: one sealed line in players/{id}/audit.jsonl
LocalGameHost.Repository (FileGameRepository) stays the direct handle for reads, paths and the player locks.
AuditVerifier (GET /api/v1/admin/audit/verify, dev admin only) reads audit.jsonl, runs and state.
```

- **Audit record** (`AuditLog.cs`): `{format, seq, playerId, at, kind, request, before, after, prevHash, hash}`. `before`/`after` are snapshots `{revision, balances, sequence, lastRun}`; `balances` is a map of maps (`wallet` by reward type, `turns` with `current` and `capacity`), so later phases add balances in `AuditBalances.Capture` without a new format. `kind` is inferred from the two states (`Create`, `Place`, `Topple`, `Other`); `request` is the intent's operation and idempotency key, null for creation and dev tools. `hash` is the SHA-256 of the line's own bytes without the `hash` member and is always last; `prevHash` chains to the previous complete record (64 zeros for the first).
- **Writes**: after the commit, one whole line with write-through and a flush; the next append starts on a new line if a crash left a torn fragment, and chains to the last complete record. I/O failures are retried and then logged, never thrown: the commit already happened, and the verifier reports the missing revision as a gap. The fault hook reports `BeforeTempWrite`, `TempPartiallyWritten` and `Replaced` for appends, so specs can crash there.
- **Verifier** (`AuditVerifier.cs`): per record the seal, chain, sequence and player; revision continuity (gaps listed, rewinds warned); PLACE never changes the wallet; TOPPLE changes it by exactly its run's ledger (run read through the repository, outcome hash recomputed) and leaves turns unchanged; the newest record must describe the committed state. `isIntact` = no errors; `isComplete` = intact without gaps or warnings.
- **Player pointer recovery** (`LocalPlayerRecovery.cs`): a missing or unreadable `local-player.json` adopts the only stored player (the damaged file is kept as `.corrupt`); with several stored players the start is refused instead of creating another one.
- **HTTP surface** (`ServerApp.cs`, `Http/SecurityHeaders.cs`, `Http/StrictJson.cs`, `Http/ApiJson.cs`, `Http/ApiResults.cs`, `Http/ApiMethods.cs`, `Http/HiddenDirectoryFileProvider.cs`): `SecurityHeadersStartupFilter` runs the security headers before ASP.NET Core's host filtering; `HiddenDirectoryFileProvider` serves the static files of a normal server without `wwwroot/dev`, by physical path; the API fallback answers 405 with `Allow` for mapped paths (`ApiMethods`); Kestrel limits are pinned; `StrictJson` turns Kestrel's body limits into 400.
- **Backups** (`scripts/backup-data.ps1`, `scripts/restore-data.ps1`): copy order pointer, audit logs, states, then runs, config snapshots, secrets (each group listed when its turn comes, ADR-0002/0006), SHA-256 manifest; restore refuses while `.server.lock` is held or the manifest fails, stages and verifies the copy, and keeps the previous directory as `data.before-restore-{timestamp}`.

Recovery of every persisted file (Phase 5 review):

| File | Damage | Behaviour | Spec |
|---|---|---|---|
| `players/{id}/state.json` | Torn write, leftover `.tmp` | The atomic rename never exposes a partial file; `.tmp` is removed on load | REPO-01, REPO-02 |
| `players/{id}/state.json` | Unreadable or breaks an invariant | Falls back to `state.json.bak` (the previous commit), keeps the damaged copy as `.corrupt` | REPO-03, REPO-08 |
| `state.json` and `.bak` | Both unusable | The server refuses to start; restore a backup | REPO-03 |
| `state.json` | Future schema | Refused, never overwritten | REPO-04 |
| `players/{id}/runs/{runId}.json` | Edited | Never served (outcome hash); the audit reports `RunTampered` | REPO-07, AUD-03 |
| `players/{id}/runs/{runId}.json` | Missing | Replay and retry fail with a generic 500; the audit reports `RunMissing`; restore a backup | BAK-04 |
| Orphan run (crash before the commit) | - | Never served, grants nothing | REPO-05 |
| `config-snapshots/*.json` | Edited or damaged | Refused before use; a released config edited in place stops the start | SNAP-01 |
| `local-player.json` | Missing or unreadable | The only stored player is adopted and the pointer rewritten; with several players the start is refused | BAK-03 |
| `secrets/rng.key` | Wrong length | The start is refused; restore it from the backup | BAK-04 |
| `secrets/rng.key` | Missing | A new key is created: committed results are unaffected (replays need no key), only future draws differ; restore the old key to keep them | - |
| `players/{id}/audit.jsonl` | Torn line, lost append, edits | The server always starts; the verifier reports torn lines, gaps and tampering | AUD-03..05, AUD-07 |

```text
data/
  players/{playerId}/audit.jsonl   append-only, hash-chained audit ledger (Phase 5)
  reports/playtest-{timestamp}.md  local playtest reports (scripts/playtest-report.ps1)
backups/{yyyyMMdd-HHmmss}/         copies of data/ with backup-manifest.json (gitignored)
```

## Identity and the shared host (Phase 6, ADR-0013)

```text
request -> security headers -> host filtering (InternalShared: exact --allowed-hosts; behind a gateway: trusted proxy,
           last-hop X-Forwarded-For/-Proto, HTTPS at the proxy) -> HSTS on HTTPS
        -> authenticate (--auth): local = the local player | dev-users = X-Dev-User (loopback) | jwt = Authorization: Bearer
           (built-in validator; 401 Unauthenticated + WWW-Authenticate on failure)
        -> rate limit: token bucket per identity, smaller bucket per address without one (429 RateLimited + Retry-After;
           static files and /api/v1/health exempt)
        -> resolve the player: IPlayerDirectory (provider, subjectHash) -> playerId; bootstrap binds and creates it
           (EnsurePlayer), other endpoints 404 until then
        -> use case (PLACE, TOPPLE, replay, upgrades, loadout) on that player only, unchanged
```

- `--host-mode` and `--auth` are validated before the data directory is touched; an invalid combination exits with code 2. `LocalPrototype` keeps the loopback binding and host filter of the section above; `InternalShared` requires `jwt`, `--listen`, `--allowed-hosts` and exactly one TLS option, and maps no dev or admin endpoint.
- `IPlayerDirectory` (`src/DominoRush.Application/Identity.cs`) is a port of its own, beside `IGameRepository`. `FilePlayerDirectory` writes `identities/{provider}/{subjectHash}.json` with an atomic create-only rename; a database adapter implements it with a unique key (`player_identities`, ADR-0011). The binding precedes the create-only player save, so concurrent first requests converge on one player and an interrupted creation is completed by the next request.
- The client never names a player: `api.js` sends only the dev user name or the bearer token (`setDevUser`, `setTokenProvider`, tokens in memory) and retries an expired token or a 429 with the same idempotency key. In the shared modes the bootstrap adds `session: {authMode, displayName}`.

## Extension points for later phases

- Combos (Phase 2, done): `ComboRules` between base rewards and caps, `combo:{id}:{tier}` rule ids in the ledger, `ComboBonus` timeline events presented by the existing director cue (ADR-0005).
- Chain, Fire and Lightning (Phase 3, done): `ToppleEngine` runs the FIFO reaction queue after the combos, with `reaction:{event}` rule ids in the ledger, `ReactionBurst` records in the run and `ChainReaction` timeline events. The cue builder checks each event against the committed firings before it is presented (ADR-0007). A new reaction ability is a `KnownAbilities` id, its validator rule and its engine effect.
- Charge, Perfect Topple and Legacy (Phase 4, done): `ProgressionStage` after the reaction engine, `ToppleRun.Progress` (run schema 4), player schema 3 with a migration on read, audited as `Upgrade` and `Loadout` (see "Phase 4: progression" below).
- Database adapter (Phase 6, architecture done, adapter approval-gated): another `IGameRepository` that keeps the compare-and-swap contract of ADR-0011. The documented target maps the "run first, state commit is the commit point" protocol onto one transaction (`docs/db/postgresql-schema.sql`); the current adapter still uses separate connections for the run insert and the state commit (G-31) and must pass the REPO-09 conformance checks and the G-31 work before it can claim that. DBR-01 proves two instances on one store.
- Identity provider (Phase 6, validation done, provider approval-gated): an approved provider such as Microsoft Entra ID or Supabase Auth plugs in through start options (`--jwt-issuer`, `--jwt-audience`, `--jwt-keys` or `--jwt-hs256-secret-env`) and a browser sign-in client that hands tokens to `setTokenProvider` in `api.js`; the server side needs no change. A database adapter also implements `IPlayerDirectory` (ADR-0013).

## Phase 4: progression (ADR-0008, ADR-0009, ADR-0010)

```text
Browser   app.js: HUD Charge pill, progression panel (level, capacity upgrade, Perfect target, Freeze bank, Legacy
          loadout and inventory), preview and summary lines; api.js: upgradeIntent (POST), loadoutIntent (PUT)
          presentation/cues.js: LegacyReveal, BonusStage, ChargeAward validated against run.progress and the ledger
   |  intents only: POST /api/v1/upgrades/capacity {expectedRevision}; PUT /api/v1/legacy-loadout {expectedRevision, items}
   v
Server        GameEndpoints: the two routes (Idempotency-Key, strict JSON, 405 + Allow via ApiMethods), 422 codes
Application   UpgradeCapacity, SetLegacyLoadout (ProgressionMutation: same idempotency and revision order as PLACE),
              bootstrap/TOPPLE views (ProgressionView, ToppleResponse.progress), IncentiveSimulator, dev tools
Domain        ProgressionMath (ChargeMath, CapacityUpgrades, PerfectTargets, LegacyItems), ProgressionStage,
              ToppleEngine MagnetPull (reaction:pull), PlaceRules (level filter, loadout lock, Legacy token),
              TimelineBuilder v4, OutcomeHasher outcome-v4, StateInvariants (Charge, progress records)
Infrastructure  player document schema 3 (migrated when read), AuditBalances (charge, progression, legacy, frozen),
              AuditKinds Upgrade and Loadout, AuditVerifier rules for both and for TOPPLE progression
```

- **TOPPLE**: after the engine (with the loadout's reaction boosts and the stage's reserve below `maxRewardEvents`), `ProgressionStage.Run` adds the Freeze payout, Legacy bonuses, the Perfect reward and the multiplier as ledger entries (sources `Frozen`, `Legacy`, `Perfect`, `Multiplier`), reveals Legacy drops (stream `topple-legacy`), refills the Freeze bank and computes the Charge award, level, multiplier step and loadout after. `ToppleResolver` draws the next Perfect target from the active config and stores everything in `ToppleRun.Progress` (run schema 4, hash `outcome-v4`); `ToppleCommit` applies it in the same state as the wallet. A config without Phase 4 sections keeps the Phase 3 behaviour (no stage, no progress record).
- **PLACE**: draws only stones unlocked at the player's level, with the loadout's draw-weight bonuses; the first PLACE locks the loadout into the sequence (`LockedLegacyLoadout`); Legacy stones get a hidden token like Mystery.
- **Preview**: `SequencePreviewRules.Build(sequence, config, ProgressSnapshot)` runs the same stage with unknown variations, so the guaranteed progression grants and the Charge breakdown are exact (PRV-03).
- **Perfect targets**: drawn from the stream `perfect-target` with context `perfect|{player}|{generation}` from the templates feasible at the level; `EnsureLocalPlayer`, bootstrap, PLACE and the progression intents give a player without a target its first one.
- **Persistence**: new `PlayerState` members (`Inventory`, `LegacyLoadout`, `PerfectTarget`) and `Progression` members are `init` with defaults, so Phase 1-3 saves load; the idempotency log stores the progression responses (`capacity-upgrade`, `legacy-loadout`).
- **Dev sandbox**: odds per level (`analysis.levels`), simulation at a chosen level with progression statistics, `POST /api/v1/dev/incentive` (at most 5,000 cycles) and the shortcuts `grant-charge`, `set-level`, `give-legacy`, `new-perfect-target` (revision checked, audited as `Other`), all only with `--dev`.
- **Incentive simulation**: `IncentiveSimulator` plays seeded independent cycles of 100 stones per strategy in parallel with the real rules; `scripts/incentive-simulation.ps1` writes [economy-report.md](economy-report.md).

## Program architecture (2026-12-14)

The sections above describe the Phase 0-5 engine. This section maps the production program.

### Modules

- **Domain** stays pure (DOM-01). **Application** orchestrates use cases through the repository
  contract and appends the audit ledger inside the commit protocol. **Infrastructure** implements
  the stores, ledger, backups and key protection. **Server** owns HTTP, identity, static assets and
  the PWA shell and never computes an outcome itself.

### Identity and sessions (ADR-0035)

- Modes: `dev-users` (loopback header, prototype/tests), `jwt` (Bearer, tooling) and `oidc`
  (server-side authorization code + PKCE). `--auth oidc` is the product path.
- In `oidc` the browser holds only an opaque HttpOnly session cookie; no token or refresh token
  reaches JavaScript. Mutating cookie-authenticated requests need a double-submit CSRF header.
- `ISessionStore` is the contract: in-process locally, Redis in production (rotation, revocation,
  7-day rolling expiry). Dev-users and jwt requests are not cookie-based and need no CSRF.

### Static delivery and the offline shell

- `index.html` is served from a versioned map (D-07): every local `css`, `js`, `visual` and `icons`
  reference gets `?v=<content hash>`; only the exact hash is `immutable`, everything else is
  `no-cache`. HTML, `manifest.webmanifest`, `sw.js` and `offline.html` always revalidate.
- Response compression is Brotli with a gzip fallback for text assets; images are never recompressed.
- `sw.js` precaches the shell (versioned cache name), navigations are network-first with an
  `offline.html` fallback, and `js/pwa.js` owns registration, update and install prompts. None of it
  touches game state.

### Invariants for a new package

- Every package adds specs, a doc/ADR and a rollback note in the same change.
- No CDN, runtime download or third-party script; no token, secret, subject or balance in the
  repository, logs or the data directory (subject hashes only).
- The server is authoritative; a client sends intents only. A failed optional component never fails
  a committed mutation.
