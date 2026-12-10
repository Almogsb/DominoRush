# ADR-0024: Local random key protection at rest

Status: accepted, 2026-12-09.

## Context

`data/secrets/rng.key` makes the server random streams deterministic for a player. It is gitignored but
was stored as 32 plain bytes. Backups copy the data directory, so the key must be protected on disk and
still be recoverable for this operator.

## Decision

- Store the key in a versioned envelope: the ASCII magic `DRKEY2\n` followed by the Windows DPAPI
  ciphertext (`DataProtectionScope.CurrentUser`). `ServerKeyStore` refuses a file of any other length
  or a tampered envelope.
- A legacy 32-byte plain key is accepted once and encrypted in place, so existing data directories keep
  working without regenerating the key.
- On a non-Windows host a no-op protector exists for tests only; the shipped server is Windows.
- The envelope binds the key to the Windows user and machine. A restore on another user or machine
  fails closed with a clear `InvalidDataException`; the operator restores the encrypted key together
  with the data and follows the documented recovery/rotation path instead of silently generating a new
  key.
- Backups keep the encrypted key. Player data in a backup is not additionally encrypted by the app;
  deployments should keep the backup root on an encrypted volume or an approved encrypted store.

## Consequences

- `KEY-01` proves envelope creation, reload, one-time legacy migration and tamper refusal.
- `BAK-03` now checks the envelope instead of a 32-byte plain file.
- Rotation is an operational step: archive the old data, replace `rng.key` with a new envelope, and
  document that old runs are unaffected because they are stored, while future draws use the new key.
