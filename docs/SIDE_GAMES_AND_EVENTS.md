# Side games and temporary events

Status: implemented foundation + Merge Island MVP, 2026-12-15. Companion ADR: `docs/adr/0038-side-games-and-turn-exchange.md`.

## 1. Goal

Domino Rush should host many small side games that feed the main game and each other through turns,
not currencies. A side game is a temporary event with its own turn wallet, its own progress and a
two-way exchange:

```text
Domino play  ->  side-game turns  ->  side-game progress  ->  Domino turns
     ^                                                           |
     +-------------------------  levels, bonuses  --------------+
```

The first side game is a merge board. Domino TOPPLEs grant merge turns; merging two equal pieces
creates the next tier; a merge pays Domino turns. Reaching the top tier pays a milestone. Later games
(Fire, timing, match-3, idle, ...) reuse the same event, wallet, reward and persistence envelope.

## 2. Event cadence

Events are explicit half-open UTC windows `[startsAt, endsAt)`, like the config v8 live events:

| Template | Length | Typical use |
|---|---:|---|
| Flash | 48 h | weekend merge sprint |
| Sprint | 72 h | long weekend / holiday |
| Weekly | 7 d | rotating side game |
| Monthly | 30 d | season-long board |
| Long | 60 d | two-month progression track |

Several events may be installed; the active event is the one whose window contains server time.
Recurring content is produced by adding another entry with a new id and window, never by editing a
released config file (ADR-0006). An event owns its own progress: the next event with the same game id
starts a fresh board and a fresh side wallet. Old event runs stay persisted for history and audit.

## 3. Generic side-game envelope

Every side game implements the same contract:

- `id`, display name, `kind`, optional theme.
- A starting side-turn balance.
- Earning rules from Domino: side turns per qualifying TOPPLE, per stones in the TOPPLE, and optional
  per-day cap.
- An action cost in side turns and a deterministic action rule.
- Rewards back to Domino: Domino turns per action tier and milestone rewards.
- A `maxTier` or equivalent terminal milestone so the event ends with a clear goal.

The server is authoritative. The client sends intents (`exchange`, `spawn`, `merge`); it never computes
a result locally. Every action is revision checked, idempotent and audited.

## 4. Merge game

### Board

- Configurable grid, prototype **5 x 5**.
- Empty cells are `0`; pieces are tiers `1..13` (values 2^1 .. 2^13).
- `spawn` costs one merge turn and places a tier-1 piece in the first empty cell (row-major).
  `spawnPerAction` may place a batch when an event wants a faster prototype.
- `merge` is free, picks two different cells with the same tier `< maxTier`, and leaves
  one piece at tier + 1 in the drop cell. The source cell becomes empty.
- A full board with no equal pair is a loss state; the player can reset the board for a configured
  cost or wait for the event to end. No hidden randomness is needed for this game.
- The server returns the committed board, side turns and the Domino-turn reward of the action.

### Prototype reward table

| New tier | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12 | 13 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Domino turns | 1 | 1 | 2 | 3 | 5 | 8 | 13 | 21 | 34 | 55 | 89 | 144 |

The top tier also pays a one-time milestone (for example 500 Domino turns) and marks the run complete.
Values are prototype balance, owned by config v11 and tuned in the dev sandbox.

### Merge economy

Reaching tier 13 from tier 1 takes 4096 tier-1 pieces. A 48-hour event cannot require 4096 separate
taps, so the config supports:

- `spawnPerAction` (batch spawn) and/or a rising spawn tier tied to merges;
- milestone turns that unlock a faster spawn tier;
- a per-event cap on Domino turns earned, so one merge event cannot replace the main economy.

The first slice ships conservative rates and a configurable `dominoTurnsByTier`; balance is measured
with the incentive simulation before a public event.

## 5. Turn exchange and anti-inflation

- Side turns are a separate wallet per event run. They do not regenerate unless a future game config
  says so; they are earned from Domino and from milestones.
- Domino -> side: a qualifying TOPPLE grants side turns according to the event's `earn` block. The
  main turn wallet is not charged, so the side game is a bonus activity, not a tax on normal play.
- Side -> Domino: merges and milestones grant Domino turns through `TurnMath.Add`, so the existing
  "bonus turns may exceed capacity" rule applies (ADR-0033).
- Exchange caps: per action, per event day and per event run. The config validator must prove that the
  maximum side turns earnable in an event cannot produce unbounded Domino turns without actions.
- No Coins or Gems are minted by side games in the first slice. Currency rewards, if added later, go
  through the existing economy ledger with an explicit reason and cap.
- The loop is intentionally net-positive for engagement but bounded: side turns pay for actions, and
  action rewards are lower than the value of the Domino turns spent to earn those side turns on
  average. Balance evidence is required before enabling an event in production.

## 6. Data model

Config (`game-config.v11.json`):

```json
"sideGames": {
  "events": [
    { "id": "merge-lab-2026-12", "gameId": "merge-lab", "title": "Merge Island",
      "startsAt": "2026-12-15T00:00:00Z", "endsAt": "2027-02-15T00:00:00Z" }
  ],
  "games": [
    { "id": "merge-lab", "title": "Merge Island", "kind": "Merge",
      "startingSideTurns": 10,
      "sideTurnsPerDominoTurn": 1,
      "earn": { "sideTurnsPerQualifyingTopple": 5, "maxSideTurnsPerEvent": 500 },
      "merge": { "columns": 5, "rows": 5, "maxTier": 13, "spawnPerAction": 1,
                 "turnsPerAction": 1, "mergeTurnsPerAction": 0,
                 "dominoTurnsByTier": [0,0,1,1,2,3,5,8,13,21,34,55,89,144],
                 "topTierBonus": 500 } }
  ]
}
```

Player state (schema migration):

```text
SideGames:
  Runs[]:
    EventId, GameId, StartedAt, CompletedAt?
    SideTurns, Cells[], HighestTier, Merges, DominoTurnsEarned
```

The state is additive. Older player files load with no side-game runs and are stamped by the next
mutation. Released configs and old runs remain replayable.

## 7. API and UI

- `GET /api/v1/side-games` or the bootstrap `meta.sideGames` view: active event, side turns, board,
  reward table and current run.
- `POST /api/v1/side-games/exchange` `{ expectedRevision, eventId, dominoTurns }`: exchange Domino turns
  for side turns under the event rate.
- `POST /api/v1/side-games/spawn` `{ expectedRevision, eventId }`.
- `POST /api/v1/side-games/merge` `{ expectedRevision, eventId, fromCell, toCell }`.
- A feature screen shows the board, side turns, the current Domino reward table and the event end.
- The Merge Island screen follows the Coin Master reference: island board, top "Find all items to win"
  reward cards, item-collection strip, producer and spark counter, drag-to-merge (with tap fallback),
  item inspector, a crab guide, floating rewards and short spawn/merge/collection motion. Toasts are
  non-blocking and reserved for errors, completion and PWA actions; routine successes stay in the board.
  Every action uses the existing meta-intent protocol (idempotency key, revision, audit).

## 8. Phases

1. **Foundation (this change):** ADR, config model/schema/validator, player state, pure merge engine,
   domain specs. No player-facing event yet.
2. **Merge MVP:** config v11 event, API routes, bootstrap view, audit and HTTP specs, simple feature
   screen.
3. **Events:** multiple windows, daily caps, event end/restart, milestone notifications.
4. **More games:** reuse the envelope; each game adds only its pure rules and a UI module.

## 9. Guardrails

- Server-authoritative, deterministic, idempotent and revision checked.
- No unbounded reward loop: config validation caps earn and reward rates.
- No new dependency; the board is plain integer data.
- Side-game actions never change the Domino sequence, run hashes or existing replays.
- Every event has a written spec and a rollback note before release.
