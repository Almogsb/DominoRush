# ADR-0022: SQLite as the single-host player store

Status: accepted, 2026-12-09.

## Context

The file store keeps one JSON document per player and one file per run. It is simple, auditable and
works well on a developer machine, but a shared pilot on one host benefits from one transactional
store, create-only runs and a compare-and-swap that two server processes can share. PostgreSQL is
the target for multi-instance deployment (ADR-0011), but it needs a service. SQLite is the step
between them: one file, no service, real transactions.

The audit ledger is hash-chained file content. Moving it into the database would be a larger change
and would alter the audit contract, so Phase 2 keeps the ledger beside the store.

## Decision

- `SqliteGameRepository` stores `players(player_id, revision, document)`, `runs(player_id, run_id,
  document)` and a small `meta` table for the local player pointer.
- Every commit is a compare-and-swap: `UPDATE ... WHERE player_id = ? AND revision = ?` in one
  transaction; a create is an insert. A lost race reports the stored revision through
  `PlayerConflictException`, exactly like the file store.
- Runs are insert-only; a duplicate is an `IOException`.
- Documents are the same JSON bytes as the file store (`PlayerDocumentCodec`), so migrations,
  fingerprints, sequence snapshots and audit records stay identical. A document moved between file
  and SQLite keeps its revision.
- The audit ledger still lives under `players/{id}/audit.jsonl` through `IStorageLayout`; the SQLite
  repository exposes a virtual state path for it.
- `--store sqlite [--database <path>]` selects it; the default stays `file`. `--store-path` is an
  accepted alias of `--database`, matching the storage adapter plan. The database defaults to
  `<data>/dominorush.db`.
- Backup: `backup-data.ps1` refuses a hot copy when a `*.db` exists; stop the server, then copy the
  data directory so WAL is checkpointed. Restore already refuses while a server holds the lock.

## Consequences

- `REPO-10` runs the same contract conformance as `REPO-09`; `DBR-02` races two instances on one
  database and proves one commit, one stone and one turn per success.
- The package now carries `runtimes/win-x64/native/e_sqlite3.dll`; packaging accepts that one
  directory.
- PostgreSQL remains the multi-instance adapter; SQLite is the single-host pilot store.
