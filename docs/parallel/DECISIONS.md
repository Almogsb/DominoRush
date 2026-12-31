# Decision log (DEC-01..DEC-08)

Status: on 2026-12-15 the product owner delegated the open choices with "do what's best". The
recommended option is accepted for each decision; implementation and evidence still belong to the
blocking lane. A decision is only *evidenced* when the lane ships the spec, dashboard or drill named
below.

| ID | Decision | Accepted choice | Blocks | Owner | State |
|---|---|---|---|---|---|
| **DEC-01** | OIDC provider | **Standard OIDC (Entra External ID or Auth0)** for v1; Supabase only behind a tested adapter. ADR-0035 implements a provider-agnostic server-side flow; the tenant is chosen at provisioning. | WP2/PX-07 | Product + security | **accepted** (ADR-0035); tenant external |
| **DEC-02** | Client language and toolchain | **JavaScript + JSDoc/`checkJs` + ESLint**; no TypeScript build step for v1. **Shipped**: `tools/web` (ESLint 10, TypeScript 5) and `scripts/check-web.ps1`; `checkJs` is opt-in per module with `// @ts-check` (the shared modules opt in today). CI runs `npm ci` and the gate in verify and release. | PX-13 | Engineering lead | **accepted and implemented** |
| **DEC-03** | Monetization rules | **No turn bundles that indirectly buy Coins.** Sell the pass, cosmetics, deterministic boosts and explicit time-savers with no coin linkage; update `BattleSpecs` by ADR when a paid product lands. Side games are not a money-to-turn channel. | PX-20 | Product + economy | **accepted**; product catalog pending |
| **DEC-04** | Deployment shape | **Single VPS + Caddy + managed Postgres first**; add Redis/queue and the horizontal app tier after the audit move. No autoscale claim before it exists. | PX-27/PX-28 | Engineering lead | **accepted**; infrastructure external |
| **DEC-05** | Session store | **Managed Redis** for sessions, rate limits and one-time tickets; in-process store for dev and the single-instance fallback. ADR-0035 defines the `ISessionStore` contract. | PX-06 | Engineering lead | **accepted** (ADR-0035); Redis external |
| **DEC-06** | Config and ADR versioning | **Freeze v10 and ADR-0032**; v11 is the side-game event release (ADR-0038); the commercial schema is v12 or later; ADR-0033 records bonus turns; new records start at ADR-0039. | PX-20 | Product + architecture | **closed** by ADR-0039 and ADR-0038 |
| **DEC-07** | Scope cut if capacity is lower than assumed | Cut L5 wave 3 and L4 wave 3 first; never cut L0, L1, L7 or the quality guilds. | Program | Product | **accepted** (standing rule) |
| **DEC-08** | Analytics, ads and consent vendors | One product analytics, one experimentation and one ads mediation vendor; route all through a same-origin proxy; consent-gate everything. Vendor selection happens at G3 provisioning. | PX-21/PX-26 | Product + legal | **accepted as policy**; vendors at G3 |

## What "accepted" means here

The choice is no longer an open question blocking design or code. It does **not** mean the feature is
done: each row still lists the lane and evidence that closes it. DEC-02 is implemented (ESLint 10,
TypeScript 5, `checkJs` and the CI gate); DEC-04 is accepted as single-VPS-first, but PX-27/PX-28
still need the migration and the load evidence.

## Closure format

When a decision changes, add an ADR with:

1. The decision and the rejected alternatives.
2. The lane and work package it unblocks.
3. The evidence the gate will require (spec ids, dashboards, drills).
4. The date and the accountable owner.

Then change the state here to `closed by ADR-NNNN` and update the blocking lane.
