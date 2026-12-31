-- 0001_baseline.sql - the three implemented tables, their in-place upgrades and RLS.
-- Applied once by PostgresMigrations inside a transaction and recorded in schema_migrations.
-- The remaining documented tables (config_snapshots, player_identities, audit_records) and the
-- one-transaction run+state commit are still PX-27 work.

CREATE TABLE IF NOT EXISTS players (
    player_id TEXT PRIMARY KEY CHECK (player_id ~ '^[A-Za-z0-9_-]{1,80}$'),
    revision BIGINT NOT NULL CHECK (revision >= 1),
    schema_version INTEGER NOT NULL CHECK (schema_version >= 1),
    document JSONB NOT NULL,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT now()
);
-- A store created by the first adapter has players without schema_version/updated_at; upgrade it in place.
ALTER TABLE players ADD COLUMN IF NOT EXISTS schema_version INTEGER;
UPDATE players SET schema_version = 1 WHERE schema_version IS NULL;
ALTER TABLE players ALTER COLUMN schema_version SET NOT NULL;
ALTER TABLE players ADD COLUMN IF NOT EXISTS updated_at TIMESTAMPTZ NOT NULL DEFAULT now();

-- The first adapter named the run table runs; the documented schema names it topple_runs.
DO $$
BEGIN
    IF to_regclass('topple_runs') IS NULL AND to_regclass('runs') IS NOT NULL THEN
        ALTER TABLE runs RENAME TO topple_runs;
    END IF;
END
$$;
CREATE TABLE IF NOT EXISTS topple_runs (
    player_id TEXT NOT NULL REFERENCES players (player_id),
    run_id TEXT NOT NULL CHECK (run_id ~ '^[A-Za-z0-9_-]{1,80}$'),
    outcome_hash TEXT NOT NULL,
    document JSONB NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (player_id, run_id)
);
ALTER TABLE topple_runs ADD COLUMN IF NOT EXISTS outcome_hash TEXT;
UPDATE topple_runs SET outcome_hash = COALESCE(document ->> 'outcomeHash', '') WHERE outcome_hash IS NULL;
ALTER TABLE topple_runs ALTER COLUMN outcome_hash SET NOT NULL;
ALTER TABLE topple_runs ADD COLUMN IF NOT EXISTS created_at TIMESTAMPTZ NOT NULL DEFAULT now();

CREATE TABLE IF NOT EXISTS meta (
    key TEXT PRIMARY KEY,
    value TEXT NOT NULL
);

-- Documented target: RLS on, no policies. The table owner still has access; a runtime role must be
-- granted the narrow DML it needs and is denied every other row operation until policies exist.
ALTER TABLE players ENABLE ROW LEVEL SECURITY;
ALTER TABLE topple_runs ENABLE ROW LEVEL SECURITY;
ALTER TABLE meta ENABLE ROW LEVEL SECURITY;
