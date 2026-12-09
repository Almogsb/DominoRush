# ADR-0015: Endless progression, Legacy cards, HOLD FOR AUTO PLACE and the portrait single screen

- Status: Accepted (2026-12-08), product owner decisions
- Context: The product owner asked for four changes: (1) holding PLACE for more than 1.5 seconds should keep placing,
  like "HOLD FOR AUTOSPIN" in casual mobile games; (2) "nothing in the game should have an end to levels; everything is
  endless and upgrades with the game economy" (v4 stopped at level 4, the multiplier at x1.5, Legacy ranks at 1-3);
  (3) a clear decision on what Legacy items do and how they improve; (4) a portrait phone layout on one screen that never
  scrolls, with the features on the sides. Spec 6.4 says the multiplier "does not grow without limit"; spec 2.3 caps the
  prototype capacity at 100. This ADR records how the owner's decisions are met without breaking the fairness rules.

## Decision

1. **HOLD FOR AUTO PLACE (client only).** Holding PLACE (pointer, Space or Enter) for `autoPlaceHoldMs` (1500) latches
   AUTO: the button turns gold and reads STOP, and the page sends one ordinary PLACE intent every `autoPlaceIntervalMs`
   (250), each with its own idempotency key and expected revision, never two at once (the next waits for both the answer
   and the pace timer). AUTO ends when the player presses the button again, presses anywhere else on the screen or
   presses Escape, or on no turns, a full sequence, TOPPLE, a hidden tab, an open sheet or dialog. A lost PLACE answer
   is resent quietly with the same key and body (400, 1,200 and 2,500 ms later) before AUTO gives up and shows the Retry
   bar; a 409/422 answer refreshes the state before the next PLACE. A Perfect target that becomes claimable does not
   stop AUTO (it stopped it until 2026-12-08, which players saw as AUTO "stopping by itself"): the Perfect rail and
   TOPPLE play a golden burst and the player chooses when to TOPPLE. The server is unchanged: AUTO is a convenience that
   cannot do anything a fast player could not. Timing values are presentation config in `visual/theme.default.json`.
   Code: `js/ui/auto-place.js` (JS-UI-01).
2. **Endless levels.** `progression.levelCurve { stepCharge, stepIncrease }`: k levels after the last listed threshold T
   need `T + k x stepCharge + k(k-1)/2 x stepIncrease` lifetime Charge (v5: 300, 100, so level 5 at 650, 6 at 1,050, 7 at
   1,550, ...). The level is solved exactly with a bounded binary search in 128-bit integers; there is no highest level.
   With a curve the validator accepts unlock levels above the listed ones. Configs without a curve keep their top level.
3. **The multiplier cap rises with the level.** `multiplier.maxBonusPerLevelBasisPoints` (v5: 100) adds +1% to the cap
   per level above the start: x1.50 at level 1, x1.53 at level 4, x2.49 at level 100. At any level the multiplier is
   still capped and never multiplies itself (spec 6.4 holds per level); over a career it never ends. A TOPPLE raises it up
   to the cap of the level it reaches. A technical ceiling of x101 keeps the integer math exact.
4. **Turn capacity.** v5 raises `turns.maxCapacity` to 1,000 (a technical safety cap far above play); upgrades keep
   getting more expensive (40, 60, 80, ... Charge), so capacity grows with the Charge economy.
5. **Legacy cards.** `legacy.cards { copiesBase, copiesIncrease }` switches Legacy items to endless cards (v5: 1, 1):
   - A card is a permanent bonus that works only while it is in one of the 3 slots; the first PLACE locks the slots.
   - A Legacy stone in a qualifying TOPPLE reveals a card: a new card at level 1, or a copy of an owned card.
   - Level L needs `copiesBase + (L-1) x copiesIncrease` copies for level L+1 (v5: 1, 2, 3, ... copies); the copies are
     used up. Levels never end and copies never turn into surplus Charge.
   - An item's `maxRank` becomes its full-strength level: every level up to it adds the whole per-level value, every
     level after it adds `perRank x maxRank x (level - maxRank) / level`. A card always grows and never reaches twice its
     full-strength value, so the validator bounds every effect by that ceiling (Lucky below 100%, Lightning below the
     reaction cap, Chain replays at most 3).
   - v5 Chain Legacy becomes "Chain stones are drawn more often" (a +1 replay was already the spec 3.4 cap at level 1).
   - State: `LegacyItemStack.Copies`; runs: `LegacyDrop.CopiesBefore/After` (hashed only when non-zero, so older runs
     keep their outcome hash). The run invariants accept exactly one copy per stone. The audit still records levels;
     copies are not part of the audit balances yet (known gap).
   - Configs without `cards` (v4) keep capped ranks and surplus Charge exactly as before.
6. **Portrait single screen.** The game page is a phone column (at most 480 px, centred on wide screens) of exactly the
   viewport height: HUD at the top, the scene in the middle, the console (status, PLACE, TOPPLE, animation modes) at the
   bottom. A left rail opens the game panels (Level, Cards, Perfect, Bonus preview, Replay, Settings) and the right rail
   the feature screens, each as a sheet over the game. The page never scrolls; only a sheet's content may. Code:
   `css/layout.css`, `js/ui/panel-sheets.js`.

## Consequences

- Every gameplay result stays server-authoritative, idempotent and revision checked; AUTO only sends normal intents.
- Long careers keep progressing: levels, the multiplier cap, capacity and Legacy cards have no end, with costs and
  diminishing returns keeping each step bounded.
- Economy values are config only (v5); v1-v4 are unchanged and replay unchanged.
- Specs: JS-UI-01, LVL-02, MUL-02, LEG-04; existing CHG, LVL-01, MUL-01, LEG-01..03, CFG and A11Y specs keep passing.
