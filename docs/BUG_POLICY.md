# Bug policy and quality gates

This is the working bug policy for the Domino Rush 2.0 build-and-topple product. It applies to the server solver, the
Unity client, content, LiveOps and the hidden legacy line.

## 1. Severity

| Severity | Definition | Response |
|---|---|---|
| **P0** | Data loss, wrong reward, duplicate topple, ledger corruption, crash on a supported device, solver/visual divergence that changes the result, total outage | Stop the build; fix, regression spec, postmortem |
| **P1** | Core build/topple blocked, level uncompletable, deterministic solver failure, replay hash mismatch, legacy mode leaks currency | Fix before the next build; regression spec |
| **P2** | Workaround exists; common-path visual, audio or UX defect | Fix within two builds |
| **P3** | Rare edge case or cosmetic defect | Backlog with a reproduction |
| **P4** | Polish idea | Design backlog |

A solver or timeline divergence that changes **score, stars, gems or rewards** is always **P0**, even when the visual
looks plausible.

## 2. Required evidence

Every bug report includes:

- build/version, host mode and config version;
- device and OS, or server environment;
- `levelId`, `levelVersion`, `runId` and `seed`;
- the ordered placements and the expected vs actual score/stars/events;
- a video or log, and the outcome **hash** when a run is involved.

A report without a seed and placements is triaged as P3 until reproduced.

## 3. Bug budget

- No phase exits with an open P0 or P1.
- Every P0/P1 fix ships with a regression spec (`BLD-*`, `PAR-*` or the relevant suite) before the fix is closed.
- P2 burn-down is a gate metric; the closed-beta gate is 0 P0/P1 and a reviewed P2 list.
- A cap change, replay-hash change or event-order change is a **parity** change: it needs a new level/config version,
  never a silent edit to a released run.

## 4. Daily triage

- One daily triage for P0/P1 with an owner and a next action.
- P2 reviewed twice a week; P3/P4 reviewed at phase boundaries.
- The dashboard must stay truthful: a bug is open until its fix and regression spec are both green.

## 5. Test pyramid and gates

| Layer | Examples |
|---|---|
| Domain/solver | `BLD-01..43`: linter, validation, determinism, seeded Mystery, abilities, stars, caps, hash, shop, pass, goals, ads, league, ledger, telemetry |
| Level data | schema/codec, linter, completability, star thresholds, migration |
| API/contract | build/place/topple/replay, idempotency, revisions, rejected intents, legacy routes |
| Unity | PlayMode, timeline parity, device input, FTUE, save/load, offline |
| Performance/soak | 8-hour soak, thermal, memory, minimum-tier fallback |
| Security | solver abuse, duplicate rewrites, auth, rate limits, receipt fraud |
| Accessibility/localization | screen reader, contrast, RTL, pseudo-locale |

Gates (from the master roadmap): Prototype (5-stone build + server solver + Unity topple), Vertical slice, Alpha,
Closed beta (0 P0/P1), RC (0 P0/P1/P2), Gold, Global live.

## 6. Current status

- Server build/topple core is green: `BLD-01..43`, 347/347 specs, clean Release build.
- Telemetry is live locally: `/metrics` counts committed toppled and stalled (stuck) build runs per level without
  double counting retries, and `POST /api/v1/telemetry/client-error` stores only allow-listed `kind`/`route` counts
  (never a message, stack or player id); `/preview` sends `js-error` and `unhandled-rejection` beacons (`BLD-42`).
- Unity client, HTTP wiring and persistence are not implemented yet, so their P0/P1 classes are not yet in scope;
  the policy applies as soon as those surfaces land.
- The legacy line remains feature-frozen; a legacy regression or a currency leak is P1 minimum.
