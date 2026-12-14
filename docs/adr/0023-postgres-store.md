# ADR-0023: PostgreSQL store for the shared pilot

Status: accepted, 2026-12-09.

## Context

SQLite (ADR-0022) gives one host a real transactional store. The shared pilot needs two server processes
to share one database, and ADR-0011 already defines the relational layout. The open-world decision
allows the Npgsql driver now; the service itself is still an external deployment step.

## Decision

- Pin `Npgsql` 10.0.4. `PostgresGameRepository` implements the same `IGameRepository`/
  `IStorageLayout` contract as the file and SQLite stores.
- Tables for players (`player_id`, `revision`, `schema_version`, `document jsonb`, `updated_at`),
  topple runs (`player_id`, `run_id`, `outcome_hash`, `document jsonb`, `created_at`) and the
  LocalPrototype pointer (`meta`). They follow `docs/db/postgresql-schema.sql`; a store created by the
  first adapter is upgraded in place (columns added, `runs` renamed to `topple_runs`). Config
  snapshots, identities and the audit remain file-based for now, so the audit ledger is still copied
  to the target data root.
- Creates use `ON CONFLICT DO NOTHING`; updates are a single `UPDATE ... WHERE revision = @expected`,
  so two instances sharing the database can never lose an update. Runs are insert-only.
- `--store postgres --database "<connection string>"` selects it; `--data` is the audit/data root.
- `scripts\migrate-data-to-store.ps1` (or the server's `--migrate-from`) copies an existing file data
  directory into SQLite/PostgreSQL, verifies every document and run byte-for-byte, verifies the copied
  audit ledger with `AuditVerifier` and writes `<data>\migration-manifest.json` with the counts, and
  refuses a running source.
- `REPO-11`, `DBR-03` and `MIG-01` cover the adapter and migration; `REPO-11`/`DBR-03` skip with a
  measurement unless `DOMINORUSH_POSTGRES` points at a test database, so CI stays service-free.

## Consequences

- The shared pilot can run two instances against one PostgreSQL; the 20-race spec proves one commit
  per revision.
- The audit ledger is still per data root; a future phase moves it into the same transaction. Until
  then the shared pilot uses one audit root.
- `[EXT]` remains: a managed PostgreSQL service, credentials, region/residency and a real backup
  policy.
