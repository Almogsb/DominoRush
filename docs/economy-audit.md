# Build economy audit and fairness review (R3-05)

Scope: the Domino Rush 2.0 build-and-topple crown economy as shipped in `config/build/rewards.json` (config v18,
2026-12-19). Crafts are board themes only; nothing in the build economy sells score, stars, stones or extra runs.

## 1. Crown sources and sinks

| Flow | Rule | Use case | Spec |
|---|---|---|---|
| Star chests | 14 chests from 3 to 180 total stars, 30-800 crowns, 5,190 crowns across the ladder | `BuildFeature.ToppleAsync` | BLD-30 |
| Collection bonus | 100 crowns once when all ten stones are collected | `ToppleAsync` | BLD-31 |
| Rival bounty | 15 (practice) or 25 crowns, once per level per UTC day | `ToppleAsync` | BLD-34 |
| Daily chest | 20/30/40/50/60/80/120 crowns by streak, once per UTC day | `DailyClaimAsync` | BLD-32 |
| Weekly goals | 60 + 50 + 50 = 160 crowns per UTC ISO week, once per goal | `WeeklyClaimAsync` | BLD-37 |
| Free season pass | 950 crowns over 8 tiers (40-220) plus 6 board themes | `PassClaimAsync` | BLD-38 |
| Rewarded ad | 25 crowns, opt-in, 3 per UTC day (75/day) | `AdClaimAsync` | BLD-39 |
| Crown shop | spends 40-320 crowns per board theme (1,360 crowns for all seven) | `ShopBuyAsync` | BLD-36 |

There is no real-money purchase in the build economy yet; store receipts, spend limits and odds for IAP remain with
the commerce work (R3-01, external accounts). All crown income is server-computed from shipped content and bounded per
day (ad cap 3, daily chest 1) or per week (weekly goals once each, league resets on the ISO week).

## 2. Integrity and anti-cheat controls

- **Server-owned state**: the client sends intents (`itemId`, `goalId`, `tier`, `optIn`) only. Prices, targets, caps,
  star goals, seeds and outcomes come from `config/build/*` and the solver; no request field can set crowns, stars or
  ownership (`BLD-36..39`).
- **Idempotency and revisions**: every build mutation is idempotent by `Idempotency-Key` with a request fingerprint;
  a retry pays nothing and a key reused with another payload is `IdempotencyKeyConflict`. Place and topple are revision
  checked (`BLD-20`, `BLD-21`, `BLD-36..39`).
- **One-time claims**: a chest, pass tier, weekly goal, daily chest, rival bounty, ad view and shop purchase each pay
  once (ledger keys per claim and per UTC day/week), verified by retry and double-claim assertions.
- **Deterministic outcomes**: every committed run is re-resolved on replay and refused if the events or hash differ
  (`BLD-22`, `BLD-27`); a 500-run fuzz and the golden parity vector guard the solver (`BLD-15`, `BLD-16`).
- **Crown ledger**: every build crown movement is appended to `players/{id}/build/economy.jsonl` with a sequence, the
  reason, the signed amount, the balance after it, and a SHA-256 hash chained to the previous line (`BLD-41`). A
  wallet that predates the ledger starts with an `opening` line carrying its pre-existing balance, so the chain still
  reconciles. The verifier checks the chain, the sequence, each balance step and that the sum of amounts equals the
  final balance, which must equal the wallet. Editing, dropping or re-sealing a line fails verification.
- **Run ledger and diagnostics**: committed runs are hash-chained in `build/audit.jsonl` (`BLD-27`); committed runs
  feed toppled/stalled counters on `/metrics` without double counting retries, and the client error beacon accepts only
  allow-listed `kind` and `route` labels, never a message, stack or player id (`BLD-42`).
- **Privacy in social surfaces**: leaderboard and weekly league rows use server-masked names (`Rival xxxxxx`) and
  `You`, never player ids (`BLD-33`, `BLD-40`).

## 3. Fairness review

- **No pay-to-win**: board themes change only sky and track colours; there is no energy, no run purchase and no
  stone or star purchase. Rewarded ads and the pass pay the same cosmetic currency as play.
- **Published odds/contents**: the Mystery stone is deterministic per run seed and draws from the run's own stream;
  chest thresholds and pass tiers are shipped, visible in the world view and verified by `BLD-30`, `BLD-38`.
- **Caps are explicit**: three rewarded ads per UTC day, one daily chest, one rival bounty per level per day, one
  weekly claim per goal, one pass claim per tier, one purchase per item (owned themes re-equip free).
- **Opt-in ads**: `/build/ads/claim` refuses `optIn: false`; analytics consent defaults off (`ANA-01`).
- **Recoverable failure**: a crown ledger or run ledger disk error is reported by its verifier and never fails a
  payout the player already earned (`BLD-27`, `BLD-41`).

## 4. Residual risks and next steps

- Store receipts, refunds and real-money spend limits are not implemented; they belong to the commerce integration
  (R3-01/R4-02) and need the store accounts (blocker V5).
- The root of trust is the local server with loopback trust in the prototype host; shared/multi-tenant hosting needs
  the identity and rate-limit rollout already specified for `InternalShared` (covered by HOST/AUTH specs).
- Re-run this review whenever `config/build/rewards.json` changes; `BLD-30`/`BLD-35` keep the content schema and star
  thresholds honest.
