# ADR-0011: Database-ready persistence through a compare-and-swap contract

- Status: Accepted for the architecture (2026-12-08). The database adapter itself waits for approval.
- Context:
  - Spec 8.4 keeps the file repository for the prototype and a small team, and requires an organisationally approved database adapter before multi-user use.
  - Phase 6 lists that adapter as approval-gated.
  - The product owner wants a free network database later and names Supabase (managed PostgreSQL).
  - The project rules forbid any unapproved driver, service or network call, so the database cannot be connected now.
  - What can be done now is to make every layer above the store correct for a shared database, and to prove it.

## Decision

1. **The adapter boundary is `IGameRepository`, plus the write-once `IConfigSnapshotStore` and the identity map (ADR-0013).** A database adapter implements these interfaces; nothing above them changes.
2. **Every player save is a compare-and-swap.**
   - `SaveAsync(document, expectedRevision)` succeeds only while the stored document still has the revision the caller loaded. With `expectedRevision: null` it succeeds only if the player does not exist yet.
   - Otherwise it changes nothing and throws `PlayerConflictException`.
   - The file repository checks the revision on disk, using the backup exactly as a load would recover it.
   - The in-process player lock remains, but only as an optimisation for one server: correctness no longer depends on it.
3. **Use cases retry a lost race from a fresh load.**
   - `CommitRetry` makes up to 3 attempts for PLACE, TOPPLE, capacity upgrades and loadout changes.
   - Every attempt repeats the idempotency lookup and the revision check:
     - a retried intent that another instance already committed gets its stored answer;
     - a stale intent gets the usual 409;
     - a run file written by the losing TOPPLE attempt is an orphan that is never served (ADR-0002).
   - After the last attempt the client gets 409 and refreshes.
4. **The commit protocol of ADR-0002 maps onto PostgreSQL.** `docs/db/postgresql-schema.sql` defines it:
   - **Runs:** inserted first.
   - **Commit point:** a single `update ... where revision = $expected`. Zero rows updated means a conflict.
   - **Creation:** `insert ... on conflict do nothing`.
   - **Insert-only tables:** snapshots, identities and audit records.
   - **Stored formats:**
     - player and run documents are `jsonb` in the same JSON as the files, so schema migrations stay in the application;
     - snapshots and sealed audit lines are exact `text`, because their hashes cover the bytes.
   - **Transaction:** the run insert, the player commit and the audit insert belong to one transaction. That removes the crash gap between state and audit that files have (T-32).
5. **The browser never talks to the database.** These rules apply to Supabase or any provider:
   - Only the game server connects, as its own least-privilege role.
   - Row level security is enabled on every table with no policies, so public client roles see nothing.
   - Credentials and service keys live in an approved secret store or an environment variable, never in the repository and never in the browser.
6. **The contract is executable.**
   - REPO-09 runs the same conformance checks against the file repository and a reference model of the shared store: create-only, compare-and-swap, a stale save changes nothing, insert-only runs, runs scoped to their player, the local player pointer.
   - DBR-01 runs two server instances (separate player locks) on one reference store:
     - forced races: the loser of a race with a different intent gets 409; a double submit gets one identical answer; a double TOPPLE yields one ledger, one answer and an unserved orphan run;
     - free contention: 12 workers on 2 instances, where every successful PLACE is exactly one commit, one stone and one turn.
   - A future adapter must pass REPO-09 before use.

## Pending (approval-gated)

- **The database service:** for example Supabase (managed PostgreSQL), or an organisational PostgreSQL. Needs approval of the service, region, data residency, privacy, legal terms and cost.
- **The access path.** Both options are `PENDING`:
  - a PostgreSQL ADO.NET driver (Npgsql, a NuGet package);
  - the provider's HTTP data interface through the built-in `HttpClient` (no package, but still an external service).
- **The adapter and the migration:**
  - the adapter implementation, run against REPO-09;
  - a one-time export of `data\` (players, runs, snapshots, identities, audit) into the tables, verified with the audit verifier;
  - load tests against the real database.

## Consequences

- One server on files behaves exactly as before: every existing spec passes. The extra revision read per save stops at `state.revision` instead of parsing the whole document.
- Several server instances become safe as soon as a store keeps the contract. That is the precondition for any networked deployment, including the owner's future Supabase and Vercel plan.
- Rejected alternatives:
  - **Distributed locks.** They need extra infrastructure and still need a compare-and-swap for safety.
  - **Storing idempotency records in their own table.** The commit would no longer be atomic without a transaction spanning tables; inside the document they share the commit.
  - **Normalising the player state into many tables.** It would duplicate the schema migrations, which today live in one place.
