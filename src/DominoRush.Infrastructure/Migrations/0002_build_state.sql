-- 0002_build_state.sql - server-owned build sessions, progress and immutable runs (ADR-0043).
-- RLS is enabled with no policies, like the other tables: only the server's own database role reaches them.

CREATE TABLE IF NOT EXISTS build_sessions (
    player_id TEXT PRIMARY KEY REFERENCES players (player_id),
    document JSONB NOT NULL
);

CREATE TABLE IF NOT EXISTS build_progress (
    player_id TEXT PRIMARY KEY REFERENCES players (player_id),
    document JSONB NOT NULL
);

CREATE TABLE IF NOT EXISTS build_runs (
    player_id TEXT NOT NULL REFERENCES players (player_id),
    run_id TEXT NOT NULL CHECK (run_id ~ '^[A-Za-z0-9_-]{1,80}$'),
    document JSONB NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (player_id, run_id)
);

ALTER TABLE build_sessions ENABLE ROW LEVEL SECURITY;
ALTER TABLE build_progress ENABLE ROW LEVEL SECURITY;
ALTER TABLE build_runs ENABLE ROW LEVEL SECURITY;
