# Global launch: free for players, official, 10,000 concurrent

Status: proposal and deployment groundwork, 2026-12-14. Nothing external is provisioned yet.
The code-side prerequisites are in the repository (environment settings, portable random key, container
image, production compose and TLS proxy); the accounts, domain, credentials and host remain owner inputs.

## 1. Recommendation

| Layer | Recommendation | Why |
|---|---|---|
| Game server | One small Linux VPS (4-8 vCPU, 8-16 GB) with Docker Compose, in the same region as the database | The server is a long-running ASP.NET Core process with persistent state; this is the cheapest reliable shape and keeps full control |
| TLS / edge | Caddy on the same VPS (automatic certificates) | No external load balancer needed; HTTP to the app only over the private Compose network |
| Database | Supabase PostgreSQL, paid plan, EU region, session pooler | You already know it; managed backups, monitoring and connection pooling; the adapter and migration exist |
| Identity | A standard OIDC provider (Microsoft Entra External ID or Auth0 for the free tier) | The built-in browser sign-in already does authorization code + PKCE and local JWKS validation; no client rewrite |
| DNS | Cloudflare DNS, initially DNS-only | Cheap/free, fast; enable the proxy later with real-client-IP handling and an origin firewall |
| Vercel | Landing page / marketing only | Vercel cannot host a long-running ASP.NET Core game server; the game and API should stay on one origin |
| Domain | Any registrar; Cloudflare is convenient | One name for the game, one for the landing page if desired |

"Free for players" is realistic. "Free for the owner" at 10,000 concurrent is not: free tiers pause,
throttle or cap connections. Budget roughly **USD 35-70/month** (VPS + database + domain; identity and
DNS free at the expected size). The only genuinely free shape is a large always-free VM (for example
Oracle Cloud Always Free) plus a free database tier, with availability and capacity caveats.

## 2. Why Vercel is not the game host

Vercel runs static assets and short serverless functions. This game needs a process that stays up,
holds a data lock, keeps a database connection pool, writes an audit ledger and serves the API and the
client from one origin. Vercel can serve the landing page and can redirect to the game; it cannot run
`DominoRush.Server.dll`.

## 3. Database: Supabase

- Use the **session pooler** connection string for Npgsql (port 5432 on the pooler host). Keep the app's
  pool small (for example 20 connections per instance); many app instances multiply it.
- The adapter is implemented: `--store postgres --database "<connection string>"` or
  `DOMINORUSH_STORE=postgres` + `DOMINORUSH_DATABASE=...`; schema in `docs/db/postgresql-schema.sql`;
  migration with `scripts\migrate-data-to-store.ps1`.
- Players, runs and the local pointer are in PostgreSQL. **The audit ledger, config snapshots and the
  random key are still files** under `--data`. This is the main scaling limit:
  - one app instance with a persistent volume is fine for launch;
  - two or more instances need the audit ledger moved into the database (roadmap item #21 follow-up)
    or a shared volume that is not recommended for SQLite-style writes.
- Back up the database (provider backups plus `scripts\backup-postgres.ps1`) **and** the data volume
  (audit, config snapshots). Back up `DOMINORUSH_RNG_KEY`; losing it changes every player's future draws.
- Use a paid plan for an official launch: no project pausing, enough compute, daily backups and a
  support path. Start small and scale compute vertically after the load test.

## 4. Identity

The shipped sign-in page uses standard OIDC discovery, authorization code + PKCE and a JWKS file the
server reads locally (never fetched at runtime). That works with Microsoft Entra External ID, Auth0,
Keycloak, Zitadel and similar providers.

Supabase Auth is built around its own SDK and endpoints rather than a general OIDC discovery document.
Using it is possible but adds a browser client adapter and a separate test pass; it is not required to
launch. Pick a standard OIDC provider first, keep the existing flow, and revisit Supabase Auth only if
its pricing at high monthly-active-user counts justifies the adapter.

Configuration: issuer, audience (the client id), client id, redirect URI `.../auth/callback`, and the
provider's public keys exported to `keys/jwks.json` (mounted read-only; never committed).

## 5. Hosting options

| Option | Fit | Notes |
|---|---|---|
| Linux VPS + Docker Compose + Caddy (recommended) | Best cost/control for one region | Persistent disk for audit/config, automatic TLS, no platform proxy ambiguity; scale vertically first |
| Fly.io / Render / Railway | Good developer experience, global edge | TLS is terminated by the platform; the app needs a trusted-proxy address (or in-app TLS), and per-machine volumes complicate the file audit; check pricing at 10k |
| Azure App Service | Compliance and support | More expensive; platform proxy and persistent storage need validation |
| Oracle Cloud Always Free | Free owner option | Large ARM VM; capacity and account approval caveats, more operations work |
| Kubernetes | Not for launch | Operational overhead without a need at this scale |

## 6. What 10,000 concurrent means

"Concurrent" is not one number. For a turn-based game it usually means 10,000 players online, most of
them idle between actions. The server only works when they act. Three separate limits matter:

1. **Requests per second** (actions plus bootstrap and reads).
2. **Database writes per second**: every PLACE commits the whole player document (JSONB) and inserts a
   run; every TOPPLE commits once. This is the first bottleneck.
3. **File audit throughput**: one JSONL append per commit on the data volume.

Do not promise 10,000 concurrent before measuring. The launch gate is a load test from a separate
machine (k6, Artillery or a small .NET client) with realistic think time, targeting p95 latency and no
5xx or lost updates. Start at 1,000 virtual users, then 5,000, then 10,000. Record requests/s, database
CPU, connection-pool wait, disk latency and p95/p99.

Scaling path:
1. Vertical: more vCPU/RAM on the VPS and more database compute; tune the Npgsql pool.
2. Edge: cache static assets, enforce rate limits and absorb floods at the proxy.
3. Horizontal: move the audit ledger into PostgreSQL, run two or more app instances behind the proxy,
   and keep every instance on the same database and the same RNG key.
4. Read paths: add caching or read replicas for leaderboards and season reads if they become hot.

The current per-process rate limiter and the file audit are why the first launch is one app instance.
Two instances already share the database safely (DBR-03), but they do not yet share the audit ledger.

## 7. Go-live steps

1. Approve the stack, monthly budget and region (EU is the natural default for a European owner and
   keeps the app close to Supabase).
2. Create the Supabase project and a database; copy the session-pooler connection string into `.env`
   locally or into the host's secret store. Do not paste secrets into chat or commit them.
3. Run the schema (or let the adapter create its tables as documented) and, if migrating, stop the old
   server and run `scripts\migrate-data-to-store.ps1`.
4. Create the OIDC application: public client, PKCE, redirect URI on the final domain; export the
   provider's JWKS to `keys/jwks.json`; set issuer, audience and client id.
5. Provision the VPS; install Docker; clone the repository; copy `.env.example` to `.env`; generate
   `DOMINORUSH_RNG_KEY` once and store it in the password manager/secret store.
6. Start `docker compose -f docker-compose.prod.yml up -d --build`; point DNS at the VPS; wait for
   Caddy's certificate; check `GET /api/v1/health`.
7. Smoke test: sign in, create a player, PLACE, TOPPLE, verify the audit, restart the container and
   confirm the player and the same random stream.
8. Load test from another machine; tune the database and the VPS; run `LOAD-01` against the real host.
9. Configure backups (database plus data volume), monitoring (`/api/v1/health`, 5xx, disk, backup age),
   alerts and a restore drill.
10. Publish privacy policy, terms, support contact and account deletion/export; open the domain.

## 8. What the repository now provides

- `DOMINORUSH_*` environment settings for every start option, with the command line taking precedence
  (`HOST-05`), so containers and platform secret stores can configure the same fail-closed options.
- `DOMINORUSH_RNG_KEY`: the random stream key from the environment, so a Linux container does not store
  a plaintext key file (the Windows DPAPI envelope is not available there).
- A working `Dockerfile`: it copies the game config, runs as an unprivileged user and uses the
  environment defaults; it previously could not find the config or the repository root.
- `docker-compose.prod.yml` + `deploy/Caddyfile`: app behind Caddy with automatic TLS, a private network,
  a trusted-proxy address and persistent data/certificate volumes.
- `.env.example` and a gitignore rule for `.env` and the JWKS directory.
- `docs/global-launch.md` (this file); the operational details remain in `docs/deployment.md`,
  `docs/public-production.md` and `docs/internal-shared.md`.

## 9. Still missing (external)

- The domain and DNS access, and the final host name.
- The Supabase project and its session-pooler connection string (secret).
- The OIDC tenant/application, client id, issuer, audience and JWKS (public keys).
- The VPS/provider account and region, or approval for the always-free option.
- Legal review, privacy/terms text, support contact and deletion/export procedure.
- A load-test run on the real host; 10,000 concurrent is a target until measured.

