# Storage adapter plan (M3, issue #8)

The game already commits through `IGameRepository` with a compare-and-swap on the loaded
revision, and `docs/db/postgresql-schema.sql` is the relational layout (ADR-0011). The missing
piece is an adapter that uses a real store. The audit ledger is the blocker: `AuditLog` currently
depends on `FileGameRepository` for `StatePath`, so state and audit are coupled to the file layout.

## Step 1 - decouple the audit from the file repository

Implemented 2026-12-09: `IStorageLayout` provides `DataDirectory` and `StatePath`; `AuditLog`,
`AuditVerifier` and `LocalPlayerRecovery` depend on interfaces, and `FileGameRepository` implements
the layout. All 215 specs pass unchanged.

- Introduce `IStorageLayout` (or a small `IAuditPathResolver`) with `StatePath(playerId)` and
  `DataDirectory`, implemented by `FileGameRepository`.
- Change `AuditLog` and `AuditVerifier` to take that abstraction instead of the concrete file class.
- Change `LocalPlayerRecovery` and `LocalGameHost.Repository` to `IGameRepository`; the pointer
  file stays a separate file concern.
- No behavior change: the existing specs must pass unchanged.

## Step 2 - SQLite adapter (single host, zero external service)

Implemented 2026-12-09: `SqliteGameRepository` (Microsoft.Data.Sqlite 10.0.16), `--store sqlite`,
`REPO-10`, `DBR-02`, and the Windows native runtime in the package are in place. The audit stays
the file ledger through `IStorageLayout`; `backup-data.ps1` refuses a hot SQLite copy until the
server is stopped so WAL is checkpointed. See ADR-0022.

- Add `Microsoft.Data.Sqlite` (pinned version, recorded in `THIRD_PARTY_NOTICES.md`).
- Tables: `players(player_id, revision, document)`, `runs(player_id, run_id, document)`,
  `meta(key, value)`; audit stays a file beside the data root through Step 1.
- Implement `SqliteGameRepository` with the same contract: create-only insert, CAS on revision,
  insert-only runs, local player pointer, ordered player list.
- Add `REPO-10` (contract conformance) and `DBR-02` (two instances on one database).
- Wire a start option: `--store sqlite --store-path data\dominorush.db`; the default stays file.

## Step 3 - PostgreSQL adapter (shared multi-instance)

Implemented 2026-12-09: `PostgresGameRepository` (Npgsql 10.0.4), `--store postgres`,
`REPO-11`/`DBR-03`, `--migrate-from` and `scripts\migrate-data-to-store.ps1`. Backup/restore use
pg_dump/pg_restore; config snapshots, identities and the audit remain file-based for now. See ADR-0023.

- Add `Npgsql` and implement the same repository against the schema in `docs/db/postgresql-schema.sql`.
- Run the contract and two-instance specs against a real PostgreSQL, then `LOAD-01`.
- Keep SQLite for single-host installs and PostgreSQL for the shared pilot.

## Step 4 - migration and operations

- A one-time `scripts/migrate-data-to-store.ps1`: reads `data\`, writes players/runs/meta, verifies
  every run replays and every audit verifies, then records a manifest.
- Backup/restore and the release rollback gain a store-aware path.

## Acceptance

- No gameplay behavior changes; all existing specs stay green.
- Every adapter passes the same repository contract and the two-instance race spec.
- A file data directory can be migrated and verified once.
- Secrets and player data never enter the repository; the store file/database is gitignored.
