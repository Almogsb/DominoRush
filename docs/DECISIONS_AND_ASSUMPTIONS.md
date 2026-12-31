# Decisions, configurable values and deferred items

## Decided

- Main concept: random powered domino sequence.
- Main actions: PLACE and TOPPLE.
- PLACE costs one regenerating turn; TOPPLE is free.
- Example baseline: one turn every three minutes, starting capacity 30; values remain config.
- Sequence persists across sessions and resets after successful TOPPLE.
- Previous runs affect the future through bounded Legacy/progression, not by retaining the ordinary sequence.
- Most stones are visible. Mystery is visibly a Mystery stone, resolves only positively at TOPPLE and can never harm the player.
- Rewards use a hybrid model: visible potential at PLACE, bounded positive resolution at TOPPLE.
- Combination families: Collection, Streak and Interaction.
- Chain reactions are allowed with strict loop and reward caps.
- Only TOPPLE commits rewards and progression.
- Incentives to topple are positive: Charge, Perfect Topple, Legacy and capped multiplier.
- Normal, Fast and Skip have identical gameplay outcomes.
- Results are host/server authoritative, saved before animation and replayable.
- Prototype is offline, dependency-minimized, local and has no public domain.

## Configurable, not final balance

- Regeneration interval and capacity.
- Stone weights, unlock levels and reward amounts.
- Minimum qualifying length.
- Charge formula/caps.
- Combo thresholds and multipliers. (v2 prototype balance: combos add about 35% of the base value at 25 stones, valuing a Gem at 20 Coins; measured with the dev simulator.)
- Reward value weights used by the Wild stone to compare options (v2: Coins 1, Gems 20).
- Reaction rules: Fire radius and strength range, Lightning radius, targets and percentage, Chain replay count, eligible stones, and the reaction animation step. (v3 prototype balance: at 25 stones reactions add about 28% and combos about 23% of the base value, about 306 Coins per TOPPLE; deepest chain 3; measured with the dev simulator, seed 1.)
- Chain depth/execution caps. (v3: depth 20, 1,000 executions, 4,000 reward events; the reward cap is above the spec's 2,000 because it must cover every guaranteed grant of a 500-stone sequence, ADR-0007. Any config may allow at most 100,000 executions.)
- Maximum technical sequence length.
- Legacy slot count.
- Topple Multiplier steps and cap.
- Animation timing.

## Deferred

- Final name, art direction and trademark check.
- Public market research.
- Public hosting/domain/store accounts.
- Real-money systems or ads.
- Quests, seasons, groups and events.
- Skill-based side game.
- Splitter/branching tracks.
- Production database service (the adapters are implemented: SQLite for one host and PostgreSQL for the shared pilot, ADR-0022/0023; the managed service, region and credentials are external deployment inputs) and an identity provider with a browser sign-in client (validation is built in, ADR-0013; Microsoft Entra ID or Supabase Auth remain candidates).

## Development environment (open world, 2026-12-09)

The product owner withdrew the internal approval gate. The SDK, tools, packages, services and assets may come from public sources under their own licenses. The SDK pinned by `global.json` (10.0.403) is installed and the full suite passes on it. A new dependency still needs a license review and a `THIRD_PARTY_NOTICES.md` entry, and secrets, player data and backups never enter the repository.

## Phase 4 prototype balance (config v4, configurable, not final)

Chosen on 2026-12-09 and checked by the 100,000-cycle incentive simulation in `docs/economy-report.md` (spec 13.6). Reasons: ADR-0008 to ADR-0010.

- Minimum qualifying length 5: only TOPPLEs of 5+ stones earn Charge, claim Perfect targets, reveal Legacy items, pay the Freeze bank and Legacy bonuses and use or raise the multiplier.
- Charge: completion 5, length factor 2 (`floor(sqrt(length) x 2)`), combo tier points 1/2/3, chain depth counted up to 10, at most 50 per TOPPLE; Perfect Charge 10 and Legacy surplus 8 on top.
- Levels by lifetime Charge: 2 at 40 (unlocks Legacy), 3 at 150 (Freeze), 4 at 350 (Magnet). The level only rises, and only at a TOPPLE.
- Capacity upgrades: +5 capacity per upgrade up to 100; cost 40, then +20 per upgrade (2,380 Charge for all 14). The new room fills only by regeneration.
- Topple Multiplier: +2% (200 basis points) per qualifying TOPPLE with a paid combo, cap x1.5 (5000), Coins only, from the sequence's own grants.
- Perfect Topple: 30 Coins + 10 Charge per claim; templates gold-rush (8 Gold, 15+ stones), gem-trio (3 Gems, 12+), twin-fire (2 Fire in a row), rainbow (5 types), cold-pair (2 Freeze, 10+), magnet-field (2 Magnet, 10+).
- Legacy: 3 slots; Golden (5% of base Coins per rank, at most 20 per rank, 3 ranks), Lightning (+25 points per rank, 2 ranks), Wild (+1 draw weight per rank, 3 ranks), Chain (+1 replay, 1 rank), Lucky (10% per rank, 3 ranks); drop weights 30/20/20/10/20.
- New stones (weight 3 each, 5 Coins base): Legacy (level 2), Freeze (level 3: banks 15 Coins, bank at most 45), Magnet (level 4: copies 50% of its Gold, Gem or Mystery neighbours' own grants within 1). Gold, Gem and Mystery weights lowered from 55/16/9 (v3) to 50/15/8.
- Animation: one bonus stage of 300 ms per progression source and for the Charge award.
- Assumption: Charge, levels, Legacy items and the multiplier never decrease in the prototype; no real money, shop, prices or ads are attached to any of them.

## Phase 6 identity and shared host (prototype decisions)

Chosen on 2026-12-08. Reasons: ADR-0013; how to run: `docs/internal-shared.md`.

- Authentication is built in, without a package: a small JWT validator (RS256 and ES256 public keys from a local JWKS file, HS256 from an environment variable) instead of `JwtBearer` or `OpenIdConnect`, which are not in the approved SDK. Bearer tokens kept in browser memory, no cookies or server sessions.
- `dev-users` (the `X-Dev-User` header, loopback and `LocalPrototype` only) is the mode for local multi-player pilots and load tests. It proves nothing and is refused on a shared host.
- An identity maps to a player through `IPlayerDirectory`, keyed by provider and the SHA-256 subject hash; the raw subject is never stored or logged. The server resolves the player on every request; the client never sends a player id.
- `InternalShared` requires `jwt`, TLS (own certificate or a trusted gateway), a Host allowlist and rate limiting, and refuses dev tools; `ExternalProduction` is not representable. Invalid options stop the start with exit code 2.
- Pilot size: 25 players. The load spec runs 50 concurrent players (2x headroom).
- Rate limits (configurable start options, not game balance): 10 requests per second per identity with a burst of 30 in `InternalShared`; half the rate per client address without an identity.
- Assumption: until an identity provider is approved, the shared pilot is not started; the pilot on this machine runs with `run-pilot-server.cmd`.

## Endless progression, Legacy cards and the phone screen (config v5, owner decisions of 2026-12-08)

Reasons and details: ADR-0015. Prototype values, not final balance.

- Owner decision (2026-12-09): there is no end to turns. Config v7 makes `turns.maxCapacity` null (unbounded): capacity upgrades and regeneration continue without a ceiling, so capacity is only how many turns can be banked at once. The per-run technical sequence cap rises from 500 to 2,000 stones as a safety bound, not an economy limit (ADR-0020).
- Owner decision (2026-12-14): a TOPPLE has no practical turn limit either. Config v10 raises the per-run safety bound from 2,000 to 10,000 stones, the engine maximum, with the matching ability and reward caps; it is effectively unlimited in play and still a technical bound rather than an economy limit (ADR-0032).
- Owner decision (2026-12-14): capacity is the regeneration target, not a wallet cap. Bonus turns (daily gifts, Gem packs, quests, dev grants) add in full and may leave the wallet above capacity; free regeneration adds only while below capacity and never removes bonus turns (ADR-0033).
- Owner decision (2026-12-15): temporary side games exchange turns with Domino Rush. A qualifying TOPPLE feeds the active event's side-turn wallet; side-game progress (the first is a 5x5 merge board) pays Domino turns. Events support 48 h, 72 h, weekly, monthly and two-month windows. The envelope is config-driven so more games reuse it (ADR-0038, `docs/SIDE_GAMES_AND_EVENTS.md`).
- Owner decision (2026-12-15): one merge spark produces exactly one item (config v14), and the merge screen follows Coin Master's feel: drag matching items, a visible collection strip, producer and sparks, short spawn/merge/reward motion, and non-blocking toasts used only for errors, milestones and PWA actions.
- Owner decision: Legacy items become endless Legacy cards. A Legacy stone reveals a new card or a copy; level L needs L copies for the next level; effects grow without end with diminishing returns after the item's full-strength level (old maxRank) and never reach twice that value. v5 Chain Legacy raises the Chain draw weight instead of a replay that was already at the spec 3.4 cap.
- Owner decision: holding PLACE latches HOLD FOR AUTO (one PLACE every 250 ms, STOP to end). It only sends ordinary PLACE intents. Revised 2026-12-08: a claimable Perfect target no longer stops it (a golden burst shows it instead); any press elsewhere on the screen stops it; a lost PLACE answer is resent quietly with the same key before AUTO gives up.
- Owner decision: the game page is one portrait phone screen without page scrolling; features sit on side rails and open as sheets.
- Assumption: v5 was not yet frozen by any started sequence when these values were added (no v5 config snapshot existed), so v5 was extended in place rather than adding v6.
