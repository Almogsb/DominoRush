# Domino Rush — implementation plan (Phases 0-6)

Status: implemented on 2026-12-07 for Phase 0, the Phase 1 vertical slice and Phase 2 (combos, Wild, preview, config snapshots), after the approval attestation recorded in `LICENSE_AND_APPROVALS.md`. The tables below list the files as built.

## 1. Local environment discovery (read-only, offline, 2026-12-07)

| Item | Found | Use |
|---|---|---|
| .NET SDK | `10.0.403` and `9.0.310` in `C:\Program Files\dotnet\sdk` | `10.0.403` only, pinned by `global.json` (`rollForward: disable`) |
| .NET targeting packs | `Microsoft.NETCore.App.Ref` / `Microsoft.AspNetCore.App.Ref` `10.0.14` in `C:\Program Files\dotnet\packs` | SDK 10.0.403 maps `net10.0` to exactly these packs, so no download is needed |
| Shared runtimes | `Microsoft.NETCore.App` and `Microsoft.AspNetCore.App` `10.0.14` (also 8.x, 9.x) | Runtime for server and spec runner |
| Browser | Microsoft Edge `158.0.4370.61` | Local UI runtime (HTML/CSS/JS modules/Canvas 2D) |
| Shell | Windows PowerShell `5.1.26100.9711` (OS component) | `scripts/*.ps1` |
| Node.js `24.18.0`, Python `3.14.6` | Installed | **Not used** |
| User-level NuGet config | Inherits internal feeds and a local folder source | Repo `NuGet.config` clears every source; no package manager use |
| npm config | Internal registry | npm not used; no `package.json` |

## 2. Stack (approval attested 2026-12-07; formal evidence reference pending)

- .NET SDK 10.0.403 (`net10.0`) plus the `Microsoft.AspNetCore.App` shared framework that ships with it. **Zero NuGet packages.**
- Persistence: JSON files (`System.Text.Json`) with atomic replace. No database.
- Randomness: HMAC-SHA256 counter stream (`System.Security.Cryptography`) keyed by a local server key in `data/secrets`.
- Web: static HTML + CSS + native ES modules + Canvas 2D, system font stack, no images, fonts, or audio.
- Tests: dependency-free `tests/DominoRush.SpecRunner` console app. The optional test-framework row stays unused.
- Scripts: Windows PowerShell 5.1, compatible syntax only.

## 3. Acceptance test catalogue

The spec runner prints these IDs, so its report maps one-to-one to this table.

### Phase 0 guardrails

| ID | Spec | Behavior | Verified by |
|---|---|---|---|
| G-01 | 8.1, register | Approved SDK recorded, pinned exactly in `global.json` | `scripts/approval-inventory.ps1` |
| G-02 | 11.1 | Repo `NuGet.config` clears package sources, fallback folders and audit sources | `approval-inventory.ps1` |
| G-03 | 11.2 | No `PackageReference`/`PackageVersion`/`packages.config`/`package.json`/`node_modules`; every `project.assets.json` resolves zero libraries | build guard in `Directory.Build.props` + `approval-inventory.ps1` |
| G-04 | 13.7 | No `http(s)://`, `ws(s)://`, protocol-relative URL, CDN host, `@import` or `@font-face` in runtime files | `scripts/scan-urls.ps1` |
| G-05 | 13.7 | Build + tests run with telemetry/first-run/workload checks disabled and HTTP(S) proxies black-holed | `scripts/offline-check.ps1` |
| DOM-01 | 8.3 | Domain has no project/package references and no I/O, wall-clock, `Random`, `Guid.NewGuid` or CSPRNG globals | SpecRunner source scan |
| CFG-01 | 12 | Shipped `game-config.v1.json` passes schema + semantic validation | SpecRunner |
| CFG-02 | 12 | Schema rejects missing required and unknown properties | SpecRunner |
| CFG-03 | 12 | Stone weights must be positive; reward amounts must be positive | SpecRunner |
| CFG-04 | 12 | Ability references must exist; enabled stones must use abilities implemented by this build | SpecRunner |
| CFG-05 | 12 | Unlock levels ≥ 1 and at least one enabled stone is unlocked at level 1 | SpecRunner |
| CFG-06 | 12 | Duplicate IDs rejected (stones, reward types, pools, outcomes) | SpecRunner |
| CFG-07 | 3.4, 12 | Caps > 0 and the reward-event cap can never cut guaranteed rewards | SpecRunner |
| CFG-08 | 2.3 | `placeCost` must equal 1 and `toppleCost` must equal 0 | SpecRunner |

### Phase 1 behavior

| ID | Spec | Behavior | Verified by |
|---|---|---|---|
| TURN-01 | 13.1 | Exactly 179 s → no new turn | SpecRunner |
| TURN-02 | 13.1, 2.3 | 180 s → exactly one turn; `lastRegenerationAt` advances by whole intervals (no drift) | SpecRunner |
| TURN-03 | 13.1 | Long elapsed time never exceeds capacity | SpecRunner |
| TURN-04 | 13.1 | Clock moving backwards → no negative credit, no corruption | SpecRunner |
| TURN-05 | 13.1 | Restart → identical regeneration view from persisted state | SpecRunner |
| PLACE-01 | 13.2 | Consumes exactly one turn and persists exactly one stone at the next contiguous position | SpecRunner |
| PLACE-02 | 13.2, 2.1 | No turns → `422`, persisted state byte-identical | SpecRunner |
| PLACE-03 | 13.2, 5.3 | Same key + same payload → identical response, one stone | SpecRunner |
| PLACE-04 | 13.2, 5.3 | Same key + different payload → `409` | SpecRunner |
| PLACE-05 | 13.2 | Draw respects unlocks (locked never drawn) and weights (100k draws within tolerance) | SpecRunner |
| PLACE-06 | 5.3, 10 | Stale `expectedRevision` → `409`, no change | SpecRunner |
| PLACE-07 | 2.4 | Technical max length (500) → `422` | SpecRunner |
| PLACE-08 | 5.3 | A retry outside the idempotency window is refused by the revision check and never applied twice (ADR-0003) | SpecRunner |
| TOP-01 | 13.3 | Empty sequence rejected (`422`) | SpecRunner |
| TOP-02 | 13.3, 5.3 | Rewards granted once: retries/double submit return the stored run; wallet delta == ledger sum | SpecRunner |
| TOP-03 | 13.3, 2.1 | Sequence reset is committed only together with the ledger (fault injected at every write phase) | SpecRunner |
| TOP-04 | 13.3 | `GET /topples/{runId}` equals the original result; no RNG | SpecRunner |
| TOP-05 | 13.3 | Normal/Fast/Skip → identical `outcomeHash` | SpecRunner |
| TOP-06 | 13.3, 12 | Run stores its `configVersion`; preserved after restart | SpecRunner |
| TOP-07 | 13.3 | Failure mid-write never leaves a partial balance | SpecRunner |
| TOP-08 | 2.1 | TOPPLE is free: turn wallet unchanged | SpecRunner |
| TOP-09 | 9.2 | A consumed sequence cannot be toppled again | SpecRunner |
| TOP-10 | 3.4 | Safety caps stop new events gracefully and keep every computed reward | SpecRunner |
| MYS-01 | 13.4 | 100,000 resolutions → every amount > 0 | SpecRunner |
| MYS-02 | 13.4 | No debit/delete/decrease kinds in ledger or timeline (kind allowlist) | SpecRunner |
| MYS-03 | 13.4 | Every result comes from the configured allowlist and range | SpecRunner |
| MYS-04 | 13.4 | Resolved totals ≥ preview guaranteed totals | SpecRunner |
| MYS-05 | 3.2, 12 | Validator rejects `minimumValue ≤ 0`, `max < min`, empty pool, unknown reward type, weight ≤ 0 | SpecRunner |
| MYS-06 | 9.1 | `hiddenResolutionToken` never appears in any API response | SpecRunner |
| DET-01 | 5.1 | Same snapshot + config version + random context → same replay and hash | SpecRunner |
| DET-02 | 5.1 | Random stream: same key/context → same values; different context or key → different | SpecRunner |
| DET-03 | 5.1 | Skip performs no extra RNG draws (identical draw count for every mode) | SpecRunner |
| REPO-01 | 8.4 | Crash at each atomic-write phase → reload sees old or new state, never partial | SpecRunner |
| REPO-02 | 8.4 | Leftover `.tmp` ignored and removed | SpecRunner |
| REPO-03 | 8.4 | Corrupt main file → restored from the single `.bak` | SpecRunner |
| REPO-04 | 8.4 | Future `schemaVersion` refused without overwriting | SpecRunner |
| REPO-05 | 8.4 | Orphan run file from a failed commit is never served and has no balance effect | SpecRunner |
| REPO-06 | 11.3 | Invalid `runId` (path traversal) rejected before file access | SpecRunner |
| REPO-07 | 5.1, 8.4 | A saved run whose contents were altered fails the recomputed outcome hash and is never served | SpecRunner |
| REPO-08 | 8.4, 9.2 | A state file that parses but violates invariants is treated as corrupt and restored from the backup | SpecRunner |
| API-01 | 10 | Bootstrap returns server time, regenerated turns, sequence, preview, progression, feature flags | SpecRunner (HTTP) |
| API-02 | 5.3 | Missing/invalid `Idempotency-Key` → `400` | SpecRunner (HTTP) |
| API-03 | 5.1 | Client-sent stone type/reward fields → `400`; non-JSON → `415` | SpecRunner (HTTP) |
| API-04 | 10 | Structured errors with correlation id; `500` has no stack trace | SpecRunner (HTTP) |
| API-05 | 11.1 | CSP `default-src 'self'`, `connect-src 'self'`, nosniff, frame-ancestors, no-store | SpecRunner (HTTP) |
| API-06 | 10 | Unknown `runId` → `404` | SpecRunner (HTTP) |
| API-07 | 10 | `/admin/config/validate` only when local dev admin is enabled; reports Mystery positivity | SpecRunner (HTTP) |
| API-08 | 11.3 | Non-loopback `Host` header rejected | SpecRunner (HTTP) |
| SCN-01 | Phase 1 exit | Build → restart → continue → topple → grant once → reset → replay | `tests/scenarios/phase1-vertical-slice.json` |
| SCN-02 | 7.2, 5.3 | Double click and lost-response retry produce one effect | `tests/scenarios/phase1-retry-double-click.json` |
| PERF-01 | 13.8 | Bootstrap < 500 ms locally | SpecRunner (measured, reported) |
| PERF-02 | 13.8 | PLACE p95 < 200 ms locally | SpecRunner (measured, reported) |
| PERF-03 | 13.8 | TOPPLE of 500 stones resolves < 1 s p95 (no render) | SpecRunner (measured, reported) |
| UI-01..05 | 7.1, 7.2 | Button disable rules, single request per click, same-key retry, Normal/Fast/Skip, reduced motion → Skip | Manual local browser check |

### Visual and animation system (`docs/VISUAL_ANIMATION_REQUIREMENTS.md`, `docs/VISUAL_ARCHITECTURE.md`)

| ID | Spec | Behavior | Verified by |
|---|---|---|---|
| VIS-01 | VA 6, 10 | Every `visualToken` of installed configs and all nine required stone visuals have a theme preset; quality budgets and timings bounded | SpecRunner |
| VIS-02 | VA 3, 11.9 | Presentation, render, shared and UI component modules cannot reach the API client, network, storage, clocks or unseeded randomness (only UI components may use timers and the DOM); presentation never imports a renderer | SpecRunner (source scan) |
| VIS-03 | VA 5, 8, 9, 11.9 | 27 browser specs run in the APPROVED Edge, headless and offline, against runs produced by the real use cases | SpecRunner + `tests/web/presentation-specs.js` |
| VIS-04 | VA 5, 8 | Watching, skipping and replaying never change persisted state; a re-sent intent returns the stored run | SpecRunner (HTTP) |
| JS-CUE-01..07 | VA 5, 8 | Pure, frozen cue scripts; every ledger entry presented exactly once in every mode; Fast ≤ 40%; inconsistent runs refused; unknown kinds ignored; combos announced once at their anchor with exactly their committed grants; every committed reaction firing shown once with its grants at its targets, forged firings refused | VIS-03 |
| JS-DIR-01..08 | VA 4, 5, 8, 9 | Displayed wallet ends exactly on the committed wallet (also after a skip at any frame); replays grant nothing; runs never mutated; 500-stone budgets per tier; renderer independence; reduced motion; PLACE timing; chain reactions played with at most one banner and no camera roll under reduced motion | VIS-03 |
| JS-CAM-01..03 | VA 4, 7 | First-person PLACE: one stone straight ahead hides the row, bounded drawing, new stone from the side while the camera steps back one slot; TOPPLE orbit to the side view and back | VIS-03 |
| JS-SEQ-01/02 | VA 4, 9 | Placed-stones panel: layout, hit testing, virtualization; real markup with 500 stones, type chips, keyboard inspection, TOPPLE follow; tiles for every stone type | VIS-03 |
| JS-SCENE-01, JS-REND-01, JS-THEME-01/02, JS-QUAL-01 | VA 1, 5, 6, 9, 10 | Fall geometry and final pose; Canvas 2D adapter covers the visual vocabulary on every tier; theme validity and fallback; auto quality | VIS-03 |

### Dev sandbox (development tooling, `--dev` only)

| ID | Spec | Behavior | Verified by |
|---|---|---|---|
| DEV-01 | 10, 12 | `config/dev/game-config.dev.json` passes schema + semantic validation with `configVersion "dev"` and is never installed by the normal server; `--dev` uses `data/dev` and port 5081 | SpecRunner |
| DEV-02 | 2.3, 3, 4.3 | Odds analysis equals the real draw (eligibility, weights, Mystery shares), hand-computed expectations for v1, and the pacing of a real TOPPLE per length | SpecRunner |
| DEV-03 | 5.1, 13.6 | Simulation runs the real PLACE draw and TOPPLE resolver in memory, converges to the analysis, is reproduced by its seed, and refuses unbounded work | SpecRunner |
| DEV-04 | 10, 11.1 | `/dev/*`, `/api/v1/dev/*` and `featureFlags.devTools` exist only with `--dev`; analyze and simulate change neither the file nor the player | SpecRunner (HTTP) |
| DEV-05 | 5.3, 12 | Apply refuses invalid configs, foreign versions and stale revisions without any change; a valid config takes effect at once with a restarted player | SpecRunner (HTTP) |
| DEV-06 | 2.1, 5.3 | Shortcuts are revision checked and draw exactly like PLACE clicks; a changed dev file restarts the player at the next start, an unchanged one keeps it | SpecRunner (HTTP) |

### Phase 2 — combinations, Wild, preview and config snapshots (ADR-0005, ADR-0006)

| ID | Spec | Behavior | Verified by |
|---|---|---|---|
| CMB-01 | 4, 4.3 | Hand-computed matrix: Collection/Streak/Interaction tiers, anchors and order, overlapping windows, ordered and any-order patterns, Wild choices, tie-breaks and value weights; TOPPLE grants exactly the evaluated combos | SpecRunner + `tests/scenarios/phase2-combo-matrix.json` |
| CMB-02 | 4.3, 5.1 | TOPPLE grants each combo once as guaranteed `Combo` entries on its anchor, shows it as `ComboBonus` + rewards, seals combos, Wild choices and config fingerprint in the outcome hash, replays byte-identically after a restart | SpecRunner |
| WILD-01 | 3.3 | Exhaustive enumeration of every Wild assignment on 750 random sequences against an independent reference: optimal value, earliest-Wild tie-break, Collections ignore Wilds | SpecRunner |
| PRV-01 | 7.1, 7.2 | After every PLACE the preview's Guaranteed equals what TOPPLE grants besides Mystery (base + combos); Possible lists every Mystery stone with positive ranges | SpecRunner |
| SNAP-01 | 5, 12 | First PLACE stamps the fingerprint and writes a write-once snapshot; reformatting is harmless; editing a released version refuses to start; a removed version still resolves from its snapshot; a damaged snapshot is refused | SpecRunner |
| SNAP-02 | 9.2 | A schema 1 document loads, keeps its version and is stamped by its next PLACE | SpecRunner |
| SNAP-03 | 9.2 | A save written by the Phase 1 build (`tests/fixtures/phase1-save`) loads next to v2: every value its replays served is unchanged, its sequence finishes on v1, then play moves to v2 | SpecRunner |
| CFG-09 | 3.2, 12 | Combo validation: known non-Wild targets, family shapes, rising tiers worth at least the tier below, positive grants, duplicate ids, value weights, combo delay, caps that cover combos; schema shape | SpecRunner |
| PERF-04 | 13.8 | 500 stones with combos and 71 Wilds: TOPPLE p95 < 1 s, preview p95 < 50 ms | SpecRunner (measured, reported) |

### Phase 3 — chain reactions (ADR-0007)

| ID | Spec | Behavior | Verified by |
|---|---|---|---|
| RCT-01 | 3.1, 5.2 | Fire burns its eligible neighbours for a strength drawn at TOPPLE from the run's own stream, the same for every target of one firing; the same run id draws the same strength | SpecRunner |
| RCT-02 | 3.1 | Lightning strikes the nearest eligible stones, left first at equal distance, for a fixed and guaranteed bonus; no eligible stone means no firing | SpecRunner |
| RCT-03 | 3.4, 4.3 | Chain replays the previous stones nearest first (base rewards and revealed Mystery outcomes); a replayed reaction stone fires again one level deeper, in FIFO order after the combos | SpecRunner |
| RCT-04 | 3.4 | Depth, execution and reward caps stop reactions without failing, keep every grant already made and mark `safetyLimitReached` only when they cut something | SpecRunner |
| RCT-05 | 3.4, 14 (Phase 3 exit) | 500-stone sequences of reaction stones end quickly with no loop, no freeze and every grant once | SpecRunner |
| RCT-06 | 7.3, 9.1 | Each firing is a `ChainReaction` timeline event with its targets and depth, `reactionStepMs` after what set it off, with its grants at its targets | SpecRunner |
| RCT-07 | 4.3 step 10 | Reaction amounts round down, never below 1, and stay exact for the largest allowed amounts | SpecRunner |
| RCT-08 | 5.1, 14 (Phase 3 exit) | Through the real use cases reactions are identical in Normal, Fast and Skip, sealed by the outcome hash (schema 3) and replayed byte-identically | SpecRunner |
| PRV-02 | 5.2, 7.2 | After every PLACE the preview's Guaranteed includes exactly the fixed reaction grants, and the Fire range brackets what TOPPLE draws | SpecRunner |
| CFG-10 | 12 | Reaction rules are validated: required and forbidden parameters per ability, bounds, eligible stones with base rewards, amount limits, reaction pacing, at most 100,000 ability executions | SpecRunner |
| PERF-06 | 13.8 | A reaction-heavy 500-stone TOPPLE that reaches the caps: TOPPLE p95 < 1 s, preview p95 < 100 ms | SpecRunner (measured, reported) |
| JS-CUE-07, JS-DIR-08 | VA 5, 8 | Browser: reaction firings matched to the committed run, grants at their targets, a stone's power only with its own reward and never before it falls, one banner at a time, reduced motion respected | VIS-03 |

### Phase 5 — hardening (threat model, security review, audit ledger, backups, accessibility, playtest, memory)

| ID | Spec | Behavior | Verified by |
|---|---|---|---|
| SEC-01 | 11.1, 11.3 | Every response kind (API 200/400/404/405/409/415/422/500, static 200/204/404, HEAD, POST to a static file, dev path on a normal server, host-filter 400) carries CSP, `nosniff`, `X-Frame-Options`, referrer, COOP/CORP, permissions and correlation headers, never `Server` or `Access-Control-*`; the API is `no-store` | SpecRunner (HTTP + raw sockets) |
| SEC-02 | 10, 11.3 | A mapped API path with another method is `405` with `Allow`; CORS preflights get no grant; unknown paths stay `404`; nothing changes the state | SpecRunner (HTTP) |
| SEC-03 | 11.3 | A normal server never serves the dev panel under any path spelling (`//dev/`, `/dev./`, `/dev\`, `%5C`, `%64ev`, dot segments); the dev sandbox still does | SpecRunner (raw sockets) |
| SEC-04 | 11.3 | Oversized headers `431`, oversized URLs `414`, absolute-form authority mismatch `400`, intent bodies over 1 KiB and chunked bodies over 256 KiB `400` (never `500`), deep JSON, fractions, comments, trailing commas `400`, other charsets `415` | SpecRunner (HTTP + raw sockets) |
| AUD-01 | 11.3 | One hash-chained audit record per commit (Create, Place, Topple) with clock time, idempotency key, revisions, balances, sequence and run; Topple wallet delta equals the ledger; the chain verifies intact and complete | SpecRunner |
| AUD-02 | 5.3, 11.3 | Idempotent retries, double submits and rejected intents append nothing | SpecRunner |
| AUD-03 | 11.3 | Edited, re-sealed, removed and reordered records, an edited newest record and an edited run are detected | SpecRunner |
| AUD-04 | 8.4, 11.3 | A torn last line is reported, never stops a start (also over HTTP), and the next record chains to the last complete one | SpecRunner (fault injection) |
| AUD-05 | 8.4, 11.3 | A crash between the state commit and the audit append is a reported revision gap; the idempotent retry does not append | SpecRunner (fault injection) |
| AUD-06 | 10 | `GET /api/v1/admin/audit/verify` exists only with dev admin, is `no-store` and reports intact, complete, counts and revisions without absolute paths | SpecRunner (HTTP) |
| AUD-07 | 8.4 | An audit file that cannot be written never fails a committed mutation; the gap is logged and reported | SpecRunner |
| BAK-01 | 8.4 | Hot backup (data lock held) in commit-protocol order with a complete SHA-256 manifest; restore into a fresh directory; every run replays byte-identically, bootstrap equal, audit intact, same next draw from the restored key | SpecRunner + `scripts/backup-data.ps1`, `scripts/restore-data.ps1` |
| BAK-02 | 8.4 | Restore refuses, changing nothing, while a server holds the lock and for changed, extra or out-of-directory files; a second server cannot take the lock; a verified restore keeps the previous data | SpecRunner + scripts |
| BAK-03 | 8.4 | A missing or damaged `local-player.json` adopts the only stored player; with several players the start is refused | SpecRunner |
| BAK-04 | 8.4 | A missing run file fails replay and retry and is reported by the audit; a damaged random key stops the start | SpecRunner |
| A11Y-01 | 7.1 | Pages: `lang`, title, zoomable viewport, one `main`, a `header`, one `h1` (game, lab), named sections, unique ids, resolvable references, no positive `tabindex` | SpecRunner (static) |
| A11Y-02 | 7.1, 7.2 | Named buttons, links and fields; legends; canvases named or hidden; labelled dialog that returns focus; live status and alert regions | SpecRunner (static) |
| A11Y-03 | 7.2, 7.3 | Visible `:focus-visible` outlines, none removed; reduced motion stops CSS motion; primary targets at least 44 px, others at least 24 px | SpecRunner (static) |
| A11Y-04 | 7.1 | WCAG contrast from the CSS tokens: text 4.5:1, outlined text against its outline 4.5:1, focus rings 3:1 on every background they sit on | SpecRunner (static) |
| PLAY-01 | 1.4 | `scripts/playtest-report.ps1` on a generated world: cycles, buckets, rewards by type and ledger source, safety limits, timing, newest-N selection, orphan runs skipped, unknown and missing run fields tolerated | SpecRunner + script |
| PERF-05 | 13.8 | 100 PLACE+TOPPLE cycles after a warm-up: the live managed heap, sampled every 10 cycles, increases by less than 512 KiB in total | SpecRunner (measured, reported) |
| G-03, G-04 (updated) | 11.2, 13.7 | The URL scan reads every non-binary file whatever its extension; the inventory refuses binary content in any file; backups and restore leftovers are excluded like `data/` | `scripts/scan-urls.ps1`, `scripts/approval-inventory.ps1` |

Open in Phase 5: the economy (balance) report, which needs the Phase 4 progression and its incentive simulation.

Deferred by phase: Charge, Perfect Topple, Legacy, capacity upgrades, the Freeze, Magnet and Legacy stones and the multiplier (Phase 4); incentive simulation 13.6 (Phase 4).

### Phase 4 — progression (ADR-0008, ADR-0009, ADR-0010)

Implemented on 2026-12-09 with `config/game-config.v4.json` as the active version. The Phase 5 economy report is now [economy-report.md](economy-report.md).

| ID | Spec | Behavior | Verified by |
|---|---|---|---|
| CHG-01 | 2.4 | Charge formula with the v4 values (hand-computed lengths, tier points, depth cap, per-TOPPLE cap, Perfect and Legacy Charge on top), exact integer square root, nothing below the qualifying length; from the run's own combos and reactions | SpecRunner |
| CHG-02 | 2.4, 5.3 | Through the use cases Charge is granted once (retry, triple submit), lifetime minus spent holds, the level rises only at a TOPPLE; bootstrap shows Charge, level, next threshold and unlocks | SpecRunner |
| LVL-01 | 2.2, 6.3 | PLACE draws only enabled stones unlocked at the level, by the drawable weights only, each level adding its unlocks | SpecRunner |
| UPG-01 | 2.2, 2.3 | An upgrade spends its price for one step; regeneration settles at the old capacity, the partial interval is kept and the new room fills only by regeneration | SpecRunner |
| UPG-02 | 2.3, 5.3 | Idempotent retry, key conflict and stale revision `409`, triple submit applies once; `NotEnoughCharge`, `CapacityAtMaximum` (after 14 upgrades) and `FeatureUnavailable` change nothing | SpecRunner |
| PFT-01 | 6.3 | Targets drawn from their own stream, only from templates feasible at the level, deterministic per player and generation; evaluation of every kind and minimum length | SpecRunner |
| PFT-02 | 6.3, 4.3 | A met qualifying TOPPLE claims once (Perfect entries, Charge, one stage, next target); unmet or short TOPPLEs keep the target | SpecRunner |
| PFT-03 | 6.3, 12 | Claim, replacement and persistence through the use cases and a restart; impossible targets reported by the validator and `POST /api/v1/admin/config/validate` | SpecRunner (+ HTTP) |
| LEG-01 | 6.2, 3.1 | Legacy stones carry a hidden token, drop from their own stream at a qualifying TOPPLE, ranks rise to the cap then give surplus Charge, new items fill free slots, the token never reaches the client | SpecRunner |
| LEG-02 | 6.2, 10 | `SetLegacyLoadout`: unknown, unowned, duplicate, too many items `400`; locked by the first PLACE (`422`); retries, key conflicts and stale revisions; the TOPPLE uses the locked ranks | SpecRunner |
| LEG-03 | 6.2 | Golden (capped share of base Coins), Lightning (+percent), Wild (draw weight), Chain (+1 replay), Lucky (positive roll from the run's stream, preview chance) | SpecRunner |
| FRZ-01 | 3.1 | Freeze banks a capped bonus at a qualifying TOPPLE, the next qualifying TOPPLE pays all of it once, a short TOPPLE keeps it; preview of payout and banking; the dev simulation reports the capped bank | SpecRunner |
| MAG-01 | 3.1, 3.4 | Magnet pulls nearest and left first, one `ReactionBurst` and one `ChainReaction` per firing, Mystery copies as bonuses, never copies reactions, replayed by Chain one level deeper; forged pulls refused, hash seals firings | SpecRunner |
| MUL-01 | 6.4 | Multiplier from the value before the TOPPLE, eligible types only, own grants only (never itself or other bonuses), guaranteed/bonus split, +1 step with a paid combo, cap x1.5, nothing below the qualifying length | SpecRunner |
| PRV-03 | 7.1, 7.2 | On 60 random sequences with a full progression state the preview's guaranteed totals, Charge, Freeze payout, Legacy bonus, multiplier share and Perfect claim equal what TOPPLE grants | SpecRunner |
| DET-04 | 5.1, 9.2 | Runs are schema 4 with the `outcome-v4` hash over every progression field; the schema-3 form ignores them, so older runs keep their hashes | SpecRunner |
| CFG-11 | 12 | Validation of levels, Charge, upgrades, multiplier, Freeze, Perfect rewards, Legacy pool and effects (per-kind parameters and rank-bounded caps), bonus pacing and the stage reserve in `maxRewardEvents` | SpecRunner |
| AUD-08 | 11.3 | Audit balances `charge`, `progression`, `legacy`, `frozen`; kinds `Upgrade` and `Loadout`; TOPPLE Charge equals the run's award; tampered upgrades, TOPPLE Charge or multiplier, loadout changes and PLACE are detected | SpecRunner |
| AUD-09 | 11.3 | Audit balance `legacyCopies` (Legacy card copies): TOPPLE copies equal the run's drops, a tampered TOPPLE or PLACE is detected, records written before the group existed still verify | SpecRunner |
| SEC-05 | 10, 11.3 | The two routes: `405` with `Allow`, key required, `415`, client-supplied prices, capacities or ranks and malformed item lists `400`; nothing changes | SpecRunner (HTTP) |
| API-09 | 10 | Bootstrap progression and flags, TOPPLE `progress` and `progressionTotals`, `422`/`400`/`409` mapping of the new routes | SpecRunner (HTTP) |
| DEV-07 | dev | Odds per level, bounded and reproducible incentive endpoint, simulation at a level, progression shortcuts revision checked and audited as `Other`, all absent from a normal server | SpecRunner (HTTP) |
| INC-01 | 13.6 | Incentive simulation with the active config (400 cycles): the four acceptance criteria hold, the run is reproducible and bounded | SpecRunner |
| JS-PRG-01/02 | VA, 7.2 | One stage at a time after the falls with exactly its grants, then the Charge award, Legacy reveals at their stones; forged stages, grants, Charge or reveals are refused | VIS-03 (Edge) |
| CFG-01, DEV-01, A11Y-03/04 (updated) | 12, 7.1 | v4 is the active version and the dev config is regenerated from it; the progression panel's targets, focus and contrast pairs are checked | SpecRunner |

Phase 4 files:

| File | Purpose | Tests |
|---|---|---|
| `config/game-config.v4.json`, `config/game-config.schema.json`, `config/dev/game-config.dev.json` | v4 values (levels, Charge, upgrades, multiplier, Freeze, Magnet, Legacy stone, Perfect templates, Legacy items, `bonusStageMs`) and their schema; the dev config regenerated from v4 | CFG-01, CFG-11, DEV-01 |
| `src/DominoRush.Domain/Rules/ProgressionMath.cs` | `ChargeMath`, `CapacityUpgrades`, `PerfectTargets`, `LegacyItems` | CHG, UPG, PFT, LEG |
| `src/DominoRush.Domain/Rules/ProgressionStage.cs` | The TOPPLE progression stage shared with the preview | CHG, FRZ, LEG, MUL, PFT, PRV-03 |
| `src/DominoRush.Domain/` (`GameConfig`, `GameConfigValidator`, `PlayerState`, `ToppleRun`, `ToppleEngine`, `ToppleResolver`, `PlaceRules`, `SequencePreview`, `OutcomeAndInvariants`, `Errors`) | Config model and validation, persisted members, Magnet, timeline v4, hash v4, invariants, PLACE level filter and loadout lock | all of the above |
| `src/DominoRush.Application/IncentiveSimulation.cs` | Seeded parallel incentive simulation (spec 13.6) | INC-01, DEV-07 |
| `src/DominoRush.Application/` (`Contracts`, `ViewMapper`, `UseCases`, `Ports`, `Idempotency`, `DevTools`) | Progression views, `UpgradeCapacity`, `SetLegacyLoadout`, schema 3, dev odds per level and shortcuts | API-09, LEG-02, UPG, DEV-07 |
| `src/DominoRush.Infrastructure/` (`FileGameRepository`, `AuditLog`, `AuditVerifier`, `FileGameConfigProvider`) | Migration 2 to 3, audited progression balances and kinds, verifier rules, host wiring | AUD-08 |
| `src/DominoRush.Server/Http/` (`GameEndpoints`, `DevEndpoints`, `ApiJson`, `ApiResults`, `ApiMethods`, `HiddenDirectoryFileProvider`, `SecurityHeaders`, `StrictJson`) | The two routes, 422 codes, dev incentive endpoint and shortcuts | API-09, SEC-05, DEV-07 |
| `src/DominoRush.Server/wwwroot/` (`index.html`, `css/progression.css`, `js/app.js`, `js/api.js`, `js/presentation/cues.js`, `director.js`, `theme.js`, `visual/theme.default.json`, `dev/*`) | HUD Charge, progression panel, preview and summary lines, stage cues, `stone-legacy` preset, dev editor groups, odds per level, incentive simulation | JS-PRG-01/02, A11Y-01..04, VIS-01 |
| `tests/DominoRush.SpecRunner/Specs/ProgressionSpecs.cs`, `ProgressionApiSpecs.cs`, `IncentiveSpecs.cs`, `IncentiveCli.cs` | Phase 4 specs and the `--incentive` command | above |
| `scripts/incentive-simulation.ps1`, `docs/economy-report.md` | Reproducible 100,000-cycle simulation and its report | INC-01 |

### Phase 6 — deployment package and rollback (ADR-0012)

Implemented on 2026-12-08: the release mechanics of the Internal Shared Pilot, independent of the host. Database readiness and identity follow below; the database adapter, the identity provider, DNS and the certificate are approval-gated. Runbook: [deployment.md](deployment.md).

| ID | Spec | Behavior | Verified by |
|---|---|---|---|
| API-10 | 14, 11.3 | `GET /api/v1/health` in every host mode: exactly `status`, `version` (`<Version>` of `Directory.Build.props`), `configVersion`, `startedAt` (server clock at start, UTC); `no-store` and the security headers; POST, PUT, DELETE, PATCH, HEAD `405` with `Allow: GET` | SpecRunner (HTTP) |
| DEP-01 | 14, 11.2 | `package-release.ps1 -AppDirectory`: manifest lists exactly every file with size and SHA-256, zip entries equal the files, installed configs without `config/dev`, client without `wwwroot/dev`, the release scripts, version and data formats; `install-release.ps1` refuses a changed, extra or missing file, an unsafe path, a non-zip, a folder without its files and a wrong `-ExpectedManifestSha256` before writing anything | SpecRunner + scripts |
| DEP-02 | 14 | First install: health on the package version, `current.json`, PID file with the process start time, logs, history, PLACE, TOPPLE and replay over HTTP; stop and start idempotent; a changed installed file refuses the start | SpecRunner + scripts (port 5091) |
| DEP-03 | 14, 8.4 | Failed health check: automatic rollback to the previous version; unchanged data kept byte for byte; data the failed version wrote restored from the pre-upgrade backup and kept aside | SpecRunner + scripts |
| DEP-04 | 14, 11.3 | Stop and start refuse a PID file naming another program, another deployment's server or a server outside the root, and leave the process running; PID files of exited or reused processes are removed | SpecRunner + scripts (port 5093 for the foreign server) |
| DEP-05 | 14, 8.4 | Upgrade from a package folder keeps the data and takes a quiescent pre-upgrade backup; rollback without `-RestoreData` keeps the progress; reinstalling rolls forward; a rollback onto migrated player files is refused with the `-RestoreData` explanation; `-RestoreData` restores the backup and keeps the replaced data | SpecRunner + scripts |
| DEP-06 | 14, 13.7 | Real offline `dotnet publish` (`-Version`): output only under `<Output>\.artifacts`, nothing written under `src\*\bin` or `obj`, no apphost, the binary reports the package version, manifest and zip complete | SpecRunner + `package-release.ps1` (background from DEP-01) |
| G-03, G-04 (updated) | 11.2, 13.7 | `releases/` (published binaries) is excluded from the URL scan and the approval inventory like `data/` and `backups/` | `scripts/scan-urls.ps1`, `scripts/approval-inventory.ps1` |

Phase 6 deployment files:

| File | Purpose | Tests |
|---|---|---|
| `Directory.Build.props` | `<Version>`, the one product version; informational version without a source revision | API-10 |
| `src/DominoRush.Server/Http/HealthEndpoint.cs`, `ServerApp.cs`, `Program.cs` | Health endpoint, `ServerInfo` (version, `--version` identity with the data formats) | API-10, DEP-01, DEP-06 |
| `scripts/package-release.ps1` | Offline publish or `-AppDirectory`, package folder, manifest, zip | DEP-01, DEP-06 |
| `scripts/install-release.ps1`, `rollback-release.ps1`, `start-release.ps1`, `stop-release.ps1`, `release-launch.ps1`, `release-common.ps1` | Install and upgrade with automatic rollback, manual rollback, start, stop, detached launch, shared verification, identity and data checks | DEP-01..05 |
| `tests/DominoRush.SpecRunner/Specs/DeploymentSpecs.cs` | API-10 and DEP specs, shared release packages, deployments in temporary directories | API-10, DEP-01..06 |
| `docs/deployment.md`, `docs/adr/0012-deployment-package-and-rollback.md` | Runbook and decision record | - |
| `.gitignore`, `scripts/scan-urls.ps1`, `scripts/approval-inventory.ps1` | `releases/` ignored and excluded from the scans | G-03, G-04 |

### Phase 6 — database readiness (ADR-0011)

The database adapter is approval-gated. These specs prove that every layer above the store is correct for a shared database.

| ID | Spec | Behavior | Verified by |
|---|---|---|---|
| REPO-09 | 8.4, 9.2 | The file repository and a reference model of the shared store keep the same contract: create-only, compare-and-swap on the loaded revision with nothing changed on a conflict, insert-only runs scoped to their player, the local player pointer; the file store compares with the backup that a load would recover | SpecRunner |
| DBR-01 | 5.3, 9.2, 14 | Two server instances with separate player locks on one store. Forced races: a stale intent gets 409 after a retry from a fresh load, a double submit gets one identical answer, a double TOPPLE gives one ledger and an orphan run that is never served. Free contention: every successful PLACE is exactly one commit, one stone and one turn | SpecRunner |

Phase 6 database files:

| File | Purpose | Tests |
|---|---|---|
| `src/DominoRush.Application/Ports.cs`, `UseCases.cs`, `DevTools.cs` | `SaveAsync(document, expectedRevision)` compare-and-swap, `PlayerConflictException`, `CommitRetry` | REPO-09, DBR-01 |
| `src/DominoRush.Infrastructure/FileGameRepository.cs`, `AuditLog.cs`, `LocalPlayerRecovery.cs` | Revision check on disk (the main file, or the backup a load recovers); pass-through decorators | REPO-09 |
| `tests/DominoRush.SpecRunner/ReferenceStore.cs`, `Specs/DatabaseReadinessSpecs.cs` | Reference model of a shared store; conformance and two-instance specs | REPO-09, DBR-01 |
| `docs/db/postgresql-schema.sql`, `docs/adr/0011-database-ready-persistence.md` | Relational layout for PostgreSQL (design only; nothing connects) and the decision record | - |

### Phase 6 — identity and internal shared host (ADR-0013)

Implemented on 2026-12-08: built-in authentication (`--auth local|dev-users|jwt`), one player per identity through `IPlayerDirectory`, per-identity rate limiting and the `InternalShared` host mode. The identity provider, the internal-CA certificate, the DNS name and the network host are approval-gated. How to run: [internal-shared.md](internal-shared.md).

| ID | Spec | Behavior | Verified by |
|---|---|---|---|
| AUTH-01 | 8.5, 11.3 | The JWT validator accepts RS256, ES256 and HS256 tokens of the configured keys; the issuer maps to a stable provider id | SpecRunner |
| AUTH-02 | 8.5, 11.3 | Refused: `alg` `none`, unlisted algorithms, HMAC with a public key, key-injection headers, unknown or mismatched `kid`, malformed, duplicate-member and oversized tokens | SpecRunner |
| AUTH-03 | 8.5, 11.3 | Claims: `exp` required; `exp`, `nbf` and `iat` with 60 s skew; exact `iss`; `aud` string or array; `sub` 1-255 visible ASCII | SpecRunner |
| AUTH-04 | 8.5, 11.3 | JWKS key file: public keys only, RSA 2048-8192 bits, P-256 points on the curve; unusable keys skipped with a note; bad files refuse the start | SpecRunner |
| AUTH-05 | 8.5 | `dev-users` over HTTP: each name is its own player (case-insensitive); a missing or invalid header is 401 with a challenge; loopback only; `session` in the bootstrap | SpecRunner (HTTP) |
| AUTH-06 | 8.5, 11.3 | `jwt` over HTTP: a missing, expired or invalid token is 401 with a Bearer challenge; a valid token creates the player once and reuses it; a token in the URL is ignored | SpecRunner (HTTP) |
| AUTH-07 | 8.4, 8.5 | Player directory: concurrent first binds converge on one player across instances; files hold only the subject hash; a damaged binding fails closed; a binding without a document is completed | SpecRunner |
| SEC-06 | 11.3, 5.3 | Player isolation: one player cannot read another's runs or change its state; idempotency keys are per player; no subject or token is written to disk | SpecRunner (HTTP) |
| HOST-01 | 8.5, 11.4 | Start-up options fail closed: `InternalShared` needs `jwt`, `--listen`, `--allowed-hosts` and exactly one TLS option and refuses dev tools; `LocalPrototype` refuses the shared options; exit code 2 with a message | SpecRunner |
| HOST-02 | 8.5, 11.4 | `InternalShared` behind a trusted proxy: other peers 403, plain HTTP at the proxy 403, forwarded HTTPS 200 with HSTS, a foreign `Host` 400, no dev or admin endpoints | SpecRunner (HTTP) |
| HOST-03 | 8.5, 11.4 | `InternalShared` with its own TLS certificate: HTTPS with HSTS and host filtering by the configured names | SpecRunner (HTTPS) |
| HOST-04 | 11.3, 14 | Per-identity rate limiting: 429 with `Retry-After` and a structured error; other identities, health and static files unaffected | SpecRunner (HTTP) |
| HOST-05 | 11.4, 14 | `DOMINORUSH_*` environment settings form the same fail-closed options as the command line, the command line wins, and `DOMINORUSH_RNG_KEY` supplies the random key without a key file | SpecRunner |
| LOAD-01 | 13.8, 14 | 50 concurrent dev-user players (2x the 25-player pilot) bootstrap, PLACE and TOPPLE over HTTP: no 5xx or lost update, every audit ledger verifies, latency percentiles recorded | SpecRunner (HTTP) |

Phase 6 identity files:

| File | Purpose | Tests |
|---|---|---|
| `src/DominoRush.Application/Identity.cs` | `IPlayerDirectory` port (insert-if-absent binding), provider ids, subject hash, `EnsurePlayer` | AUTH-07, SEC-06 |
| `src/DominoRush.Infrastructure` (`FilePlayerDirectory`) | `data\identities\{provider}\{subjectHash}.json`, atomic create-only bindings, fail closed on damage | AUTH-07 |
| `src/DominoRush.Server` | `--host-mode` and `--auth` validation, built-in JWT validator, dev users, per-request player resolution, rate limiting, TLS, trusted proxy, HSTS, `DOMINORUSH_*` environment configuration | AUTH-01..06, SEC-06, HOST-01..05 |
| `src/DominoRush.Server/wwwroot/js/api.js`, the game page's Player field | `setDevUser`, `setTokenProvider` (tokens in memory), retry after `expired` and 429 with the same idempotency key | AUTH-05, HOST-04 |
| `run-pilot-server.cmd` | Local multi-player pilot on port 5082 with `dev-users` and `data\pilot` | - |
| `tests/DominoRush.SpecRunner` | AUTH, SEC-06, HOST and LOAD specs | AUTH-01..07, SEC-06, HOST-01..05, LOAD-01 |
| `docs/internal-shared.md`, `docs/adr/0013-identity-and-internal-shared-host.md` | How to run the modes and the decision record | - |

## 4. File-by-file plan

### Root and guardrails

| File | Purpose | Tests |
|---|---|---|
| `global.json` | Pin SDK `10.0.403`, `rollForward: disable` | G-01 |
| `NuGet.config` | `<clear/>` package sources, fallback folders, audit sources | G-02 |
| `Directory.Build.props` | `net10.0`, nullable, warnings as errors, deterministic, invariant globalization, `NuGetAudit=false`, build error on any `PackageReference` | G-03 |
| `DominoRush.slnx` | Solution with 4 `src` projects + spec runner | G-05 |
| `.gitignore` | `data/`, `bin/`, `obj/`, `*.tmp` | — |
| `README.md` | Offline build/run/test commands | — |
| `LICENSE_AND_APPROVALS.md` | Exact SDK/browser/shell versions, hashes, evidence, status | G-01 |
| `THIRD_PARTY_NOTICES.md` | States that no third-party component is bundled | G-03 |
| `TASKS.md` | Check off completed items | — |

### `config/`

| File | Purpose | Tests |
|---|---|---|
| `game-config.v1.json` | Turn rules, sequence rules, reward types, Gold/Gem/Mystery stones, positive Mystery pool, abilities, caps, animation timing | CFG-01 |
| `game-config.v2.json` | v1 rules plus the Wild stone, reward value weights, seven combos and `animation.comboDelayMs` | CFG-01, CMB-02 |
| `game-config.v3.json` | Active version: v2 rules plus Fire, Lightning and Chain with their `reaction` rules, rebalanced weights and `animation.reactionStepMs` | CFG-01, CFG-10, RCT-* |
| `game-config.schema.json` | JSON Schema (subset, no remote `$schema`/`$id` URL), `additionalProperties: false` everywhere; optional `combos`, `valueWeight`, `comboDelayMs`, `abilities[].reaction`, `reactionStepMs` | CFG-02, CFG-09, CFG-10 |
| `dev/game-config.dev.json` | Dev sandbox values (`configVersion "dev"`); read and written only by a `--dev` server | DEV-01, DEV-05 |

### `src/DominoRush.Domain/` (no references, no I/O, no clock/random globals)

| File | Purpose | Tests |
|---|---|---|
| `DominoRush.Domain.csproj` | Class library, no references | DOM-01 |
| `Abstractions.cs` | `IClock`, `IRandomStream`, `IRandomStreamFactory`, `IIdGenerator` | DOM-01, DET-02 |
| `Errors.cs` | `GameErrorCode`, `GameError`, `GameResult<T>` | API-04 |
| `Config/GameConfig.cs` | Immutable config records (`StoneDefinition` etc.) | CFG-* |
| `Config/GameConfigValidator.cs` | Semantic invariants incl. Mystery positivity, caps, hard rules | CFG-03..08, MYS-05 |
| `Model/PlayerState.cs` | `PlayerState`, `TurnWallet`, `ActiveSequence`, `PlacedStone`, `Progression`, history entries | PLACE-01, TOP-09 |
| `Model/ToppleRun.cs` | `ToppleRun`, `RewardLedgerEntry`, `MysteryResolution`, `AnimationTimeline`, `TimelineEvent` | TOP-04, MYS-02 |
| `Rules/TurnMath.cs` | Pure regeneration math (ticks, integer floor) | TURN-01..05 |
| `Rules/WalletAndDraw.cs` | `WalletMath`, unbiased `WeightedDraw` with ordinal-ID ordering, `PlayerFactory` | PLACE-05, DET-01 |
| `Rules/PlaceRules.cs` | Pure PLACE reducer (eligibility, draw, hidden token, turn spend) | PLACE-01..07 |
| `Rules/SequencePreview.cs` | Guaranteed (base + achieved combos + fixed reaction grants, run through the engine) vs Possible (Mystery, Fire bursts, replayed Mystery, next tiers) preview, Wild choices, reaction summaries and the cap warning | MYS-04, PRV-01, PRV-02 |
| `Rules/ComboRules.cs` | Collection/Streak/Interaction evaluation, anchors, progress, exact Wild optimizer with the earliest-Wild tie-break | CMB-01, WILD-01, PERF-04 |
| `Rules/ToppleEngine.cs` | Shared engine for TOPPLE and the preview: own activations, combos, the FIFO reaction queue (Fire, Lightning, Chain), targeting, rounding and caps | RCT-01..07, PERF-06 |
| `Rules/ToppleResolver.cs` | `ToppleResolver` (Mystery → engine → ledger → timeline → hash, Fire strengths from the run stream), `TimelineBuilder` (v2: `ComboBonus`; v3: `ChainReaction`), `ToppleCommit` | TOP-*, MYS-01..04, CMB-02, RCT-06, RCT-08, DET-01, DET-03, PERF-03 |
| `Rules/OutcomeAndInvariants.cs` | `OutcomeHasher` (SHA-256 over a canonical outcome text; mode excluded; v2 adds config fingerprint, Wilds, combos; v3 adds event depth, ability, targets and reactions), `StateInvariants` (section 9.2, combo grants, reaction links) | TOP-05, CMB-02, RCT-08, all mutation specs |

### `src/DominoRush.Application/`

| File | Purpose | Tests |
|---|---|---|
| `DominoRush.Application.csproj` | References Domain only | — |
| `Ports.cs` | `IGameRepository`, `IGameConfigProvider`, `IConfigDocumentValidator`, `PlayerDocument`, `IdempotencyRecord`, `GameContext` | REPO-* |
| `Contracts.cs` | API DTOs (`BootstrapResponse`, `PlaceResponse`, `ToppleResponse` used for TOPPLE and replay, views, commands) | API-01, MYS-06 |
| `ViewMapper.cs` | State → DTO; never maps `hiddenResolutionToken` | MYS-06 |
| `Idempotency.cs` | Key/id validation, request fingerprint, idempotency log, structured errors, invariant guard | PLACE-03/04, TOP-02 |
| `UseCases.cs` | `EnsureLocalPlayer`, `GetBootstrapState`, `PlaceStone`, `ToppleSequence`, `GetToppleReplay`, `ValidateConfig` | all behavior specs |
| `ConfigSnapshots.cs` | `ConfigFingerprints` (canonical document hash), `SequenceConfigs` (which config a sequence plays, stamping) | SNAP-01..03 |
| `DevTools.cs` | Dev sandbox: `DevOddsAnalyzer` (exact odds, sampled combo and reaction outlook), `DevSimulator` (incl. combos, Wilds and reactions), `DevPlayerTools` (refill, place-many, restart, install-config-and-restart) | DEV-02, DEV-03, DEV-05, DEV-06 |

### `src/DominoRush.Infrastructure/`

| File | Purpose | Tests |
|---|---|---|
| `DominoRush.Infrastructure.csproj` | References Domain + Application | — |
| `RandomAndClock.cs` | `SystemClock`, `CryptoIdGenerator` (only place with those globals), `HmacRandomStreamFactory` (HMAC-SHA256 counter stream, rejection sampling), `ServerKeyStore` (32-byte key in `data/secrets`) | DOM-01, DET-02, PLACE-05 |
| `AtomicFile.cs` | `AtomicFileWriter` (tmp + flush-to-disk + single `.bak` + atomic rename, bounded retry, fault hooks for tests), `DataDirectoryLock` | REPO-01..03 |
| `FileGameRepository.cs` | Per-player lock, schema check and 1 → 2 migration, backup fallback, immutable run files, path containment | REPO-*, TOP-03/07, SNAP-02 |
| `FileConfigSnapshotStore.cs` | Write-once `data/config-snapshots/{version}.{fingerprint}.json`, verified load, start-up guard against editing a released version | SNAP-01 |
| `JsonSchemaSubsetValidator.cs` | Built-in evaluator for the schema keywords used; unknown keywords fail | CFG-02 |
| `FileGameConfigProvider.cs` | Load `config/game-config.<version>.json`, schema + semantic validation, registry by version | CFG-01, TOP-06 |
| `LocalGameHost.cs` | Composition root shared by the server and the spec runner | TOP-06 |
| `DevSandbox.cs` | `DevSandbox` (dev config file, validation, fingerprint restart, locked apply), `DevConfigProvider`, seeded `DevRandom` | DEV-01, DEV-04..06 |

### `src/DominoRush.Server/`

| File | Purpose | Tests |
|---|---|---|
| `DominoRush.Server.csproj` | `Microsoft.NET.Sdk.Web`, no packages | G-03 |
| `Program.cs`, `ServerApp.cs` | `ServerOptions`; loopback-only Kestrel, host filtering, local player, static files, endpoints | API-01, API-08 |
| `Http/SecurityHeaders.cs`, `Http/StrictJson.cs` | `SecurityHeaders` (CSP, `no-store` on API), `StrictJson` (allowlisted bodies, size and content-type checks) | API-03..05, SEC-04 |
| `Http/ApiJson.cs` | Shared `JsonSerializerOptions` with enum string conversion | API-03..05 |
| `Http/ApiResults.cs` | `ApiResults` (error mapping, correlation id, 405 with `Allow`, 500 without stack trace), `MethodNotAllowed`, `WriteUnhandledAsync`, `ErrorBody`/`ErrorEnvelope` records | API-03..05, SEC-02 |
| `Http/ApiMethods.cs` | `ApiMethods.AllowedFor`: methods accepted by mapped API endpoints for a path | SEC-02 |
| `Http/GameEndpoints.cs` | `/api/v1/bootstrap`, `/place`, `/topple`, `/topples/{runId}`, `/admin/config/validate` | API-*, TOP-04 |
| `wwwroot/index.html` | Single screen; no inline script/style; overlay canvas for reward flights | G-04, UI-* |
| `wwwroot/css/app.css` | Design tokens, system font stack, CSS-only icons, cartoon UI | G-04 |
| `wwwroot/css/combos.css` | Combo, Wild and next-tier lines in the preview and summary | G-04 |
| `wwwroot/js/api.js` | Fetch wrapper: idempotency key per intent, timeout, same-key retry | UI-02, UI-03 |
| `wwwroot/js/app.js` | Composition root: state, button rules, countdown, summary modal, replay; composes theme, director and adapters | UI-01..05 |
| `wwwroot/js/presentation/*.js` | Animation event system (`cues.js`), director, scene, camera, effects, particles, theme, wallet display, quality | VIS-02, VIS-03 |
| `wwwroot/js/render/*.js` | Adapter contract, Canvas 2D adapter, placed-stones panel drawing, sprites and symbols, Web Audio sounds | VIS-02, VIS-03 |
| `wwwroot/js/ui/sequence-panel.js` | Placed-stones panel below the track view (DOM input only; no API) | VIS-02, JS-SEQ-02 |
| `wwwroot/js/shared/*.js` | Projection, math, color, particle format, visual vocabulary | VIS-02 |
| `wwwroot/visual/theme.default.json` | Visual presets per `visualToken`, effect lists, camera, timing, quality tiers | VIS-01, JS-THEME-01 |
| `wwwroot/lab.html`, `wwwroot/js/lab.js` | Visual lab: presets, effects, modes, Combo/Chain cues, 500-stone stress; no API import | VIS-02 |
| `Http/DevEndpoints.cs`, `wwwroot/dev/*`, `wwwroot/css/dev-strip.css` | Dev sandbox API and panel (odds, editor, simulation, shortcuts), mapped and served only with `--dev`; DEV strip on the game page | DEV-04..06 |
| `Http/HealthEndpoint.cs` | `GET /api/v1/health` (status, version, config version, start time) and `ServerInfo` (product version, `--version` identity with the data formats) | API-10 |

### `tests/`

| File | Purpose | Tests |
|---|---|---|
| `DominoRush.SpecRunner/DominoRush.SpecRunner.csproj` | Console app; references all projects + ASP.NET shared framework | all |
| `DominoRush.SpecRunner/Program.cs` | Discover `[Spec]` methods, filter, run, print IDs + counts, exit code | all |
| `DominoRush.SpecRunner/Framework.cs` | `SpecAttribute`, `Check` assertions, measurements | all |
| `DominoRush.SpecRunner/TestWorld.cs` | Fake clock, sequential IDs, fixed key, temp data dir, restart, crash injection, real-server `TestServer` | all |
| `DominoRush.SpecRunner/Specs/*.cs` | Guardrail and config, turn and place, topple, Mystery and determinism, repository, API, scenario, presentation and performance specs | per ID |
| `DominoRush.SpecRunner/Specs/PresentationSpecs.cs` | VIS-01..04, fixtures from the real use cases, loopback spec host, headless approved Edge runner | VIS-* |
| `web/presentation-specs.html`, `web/presentation-specs.js`, `web/recording-renderer.js` | Browser presentation specs and a second rendering adapter | JS-* |
| `scenarios/phase1-vertical-slice.json` | SCN-01 steps | SCN-01 |
| `scenarios/phase1-retry-double-click.json` | SCN-02 steps | SCN-02 |
| `scenarios/phase2-combo-matrix.json` | Hand-computed combo and Wild cases on top of v2 | CMB-01 |
| `DominoRush.SpecRunner/Specs/ComboSpecs.cs` | Phase 2 specs: matrix runner, exhaustive Wild reference, TOPPLE/preview/snapshot/migration/performance checks | CMB-*, WILD-01, PRV-01, SNAP-*, CFG-09, PERF-04 |
| `DominoRush.SpecRunner/Specs/ReactionSpecs.cs` | Phase 3 specs: Fire, Lightning, Chain, caps, timeline, rounding, mode independence, preview, validation, performance | RCT-*, PRV-02, CFG-10, PERF-06 |
| `fixtures/phase1-save/` | A save (state, runs, raw replays) written by the Phase 1 build; no server key | SNAP-03 |
| `DominoRush.SpecRunner/Specs/DeploymentSpecs.cs` | Phase 6 release specs: health endpoint, package and refusals, install, automatic and manual rollback, foreign processes, real publish; shared packages (`ReleaseFixture`), temporary deployments (`Deployment`) | API-10, DEP-01..06 |

### `scripts/`

| File | Purpose | Tests |
|---|---|---|
| `offline-env.ps1` | Telemetry/first-run/workload-update/dev-cert off; proxy black-hole | G-05 |
| `approval-inventory.ps1` | Register vs. global.json, NuGet sources, package/asset scans, assets files | G-01..03 |
| `scan-urls.ps1` | Runtime URL/CDN/font scan; non-runtime files may only reference loopback | G-04 |
| `offline-check.ps1` | Inventory → restore/build → spec runner → URL scan → summary, non-zero exit on failure | G-05 |
| `run-server.ps1` | Start the local server on `localhost`; `-Dev` starts the dev sandbox (Debug build, port 5081, `data/dev`) | UI-*, DEV-* |
| `package-release.ps1` | Offline `dotnet publish` (or `-AppDirectory`) into `releases/`: package folder, `release-manifest.json` with every SHA-256, zip | DEP-01, DEP-06 |
| `install-release.ps1` | Verify, unpack, verified stop, pre-upgrade backup, switch, start, health check, automatic rollback | DEP-01..03, DEP-05 |
| `rollback-release.ps1` | Back to the previous version; refused onto migrated player files unless `-RestoreData` | DEP-05 |
| `start-release.ps1`, `stop-release.ps1` | Idempotent start and stop of a deployment's verified server | DEP-02, DEP-04 |
| `release-launch.ps1`, `release-common.ps1` | Detached server launch without inherited handles; shared manifest, state, identity, health and data functions | DEP-01..05 |

### `docs/`

| File | Purpose |
|---|---|
| `architecture.md` | Layers, data flow, commit protocol, idempotency ordering, file layout |
| `game-rules.md` | Phase 1 to Phase 3 rules as implemented (v3 values) |
| `threat-model.md` | Initial LocalPrototype controls (full review in Phase 5) |
| `adr/0001-stack-and-zero-dependencies.md` | SDK-only stack decision |
| `adr/0002-topple-commit-protocol.md` | Run file first, atomic state replace as commit point |
| `adr/0003-idempotency-window-and-rejections.md` | Bounded idempotency window; rejected intents are not recorded |
| `adr/0005-combos-and-wild-maximization.md` | Combos as versioned data, anchors and ledger, exact Wild maximization and tie-break |
| `adr/0006-versioned-config-snapshots.md` | Config fingerprints, write-once snapshots, immutable released versions, schema 1 migration |
| `adr/0007-chain-reaction-engine.md` | Reactions as config data, one engine for TOPPLE and the preview, FIFO queue, caps, rounding, preview exactness, presentation checks |
| `deployment.md` | Phase 6 runbook: package, install, upgrade, health check, start and stop, rollback, data rule, logs, unattended operation (approval needed) |
| `adr/0012-deployment-package-and-rollback.md` | Product version, health endpoint, verified packages, side-by-side versions, install sequence, data rule, process identity, detached start |
| `adr/0011-database-ready-persistence.md` | Compare-and-swap saves, commit retry, the adapter boundary, the PostgreSQL mapping, rules for a managed database, pending approvals |
| `db/postgresql-schema.sql` | Relational layout for a shared PostgreSQL store (design only; nothing connects) |
| `internal-shared.md` | Phase 6 how-to: host modes, `dev-users` pilot, `jwt` with a JWKS file, `InternalShared` behind a gateway or with its own certificate, options, rate limits, start-up failures, what the operator provides, pending approvals |
| `adr/0013-identity-and-internal-shared-host.md` | Host modes, authentication modes, built-in JWT validator, identity-to-player map, per-request player resolution, rate limiting, trusted proxy, tokens in browser memory, pending approvals |

## 5. Key design decisions

1. **Commit protocol.** TOPPLE writes the immutable run file (`runs/{runId}.json`) first, then atomically replaces `state.json`. The state file is the commit point: it credits the wallet, consumes the sequence, creates the new empty sequence, appends history and stores the idempotency record in one write. A run file the state does not reference is an orphan. It is never served and grants nothing.
2. **Idempotency ordering.** Key lookup comes first (same fingerprint → stored response; different → `409`), then the revision check, then rule checks. Rejections (`4xx`) change nothing and store nothing.
3. **Random contexts.** PLACE uses `place|{playerId}|{sequenceId}|{position}`, so a crash before commit re-draws the same stone. TOPPLE uses `topple|{runId}`, with a per-Mystery sub-stream bound to the stone's hidden token. Each context is HMAC-keyed with the server key. No `Math.random()` or `System.Random` anywhere in rewards.
4. **Regeneration is lazy.** Reads compute the regenerated view without writing. Mutations persist it. Revision changes only on PLACE/TOPPLE.
5. **Timeline.** A single canonical timeline is computed from the ledger. Animation mode is presentation metadata only and is excluded from the outcome hash.
6. **Config.** Schema (structure) plus semantic validator (invariants). Sequences remember the config version they were started with. TOPPLE resolves with that version or fails with a structured `422` if it is unavailable.
