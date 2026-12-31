-- Domino Rush: relational layout for a shared PostgreSQL database (ADR-0011).
--
-- IMPLEMENTED for players (player_id, revision, schema_version, document, updated_at), topple_runs, build state
-- (build_sessions, build_progress, build_runs) and meta by PostgresGameRepository/PostgresBuildStore
-- (ADR-0023, ADR-0043; 2026-12-09, aligned to this schema 2026-12-14). A store created by the first
-- adapter is upgraded in place: schema_version/updated_at are added and runs is renamed to topple_runs.
-- config_snapshots, player_identities and audit_records remain file-based for now; the adapter keeps the
-- audit ledger beside the virtual state path. The full schema below is the target for the shared pilot.
--
-- Rules every database adapter keeps. They are proven against a reference model of this store by the specs
-- REPO-09 (contract conformance) and DBR-01 (two server instances sharing one store):
--   * players: the whole player document is replaced by a compare-and-swap on revision. That update is the commit
--     point of every mutation, and its idempotency records travel inside the document.
--   * topple_runs, config_snapshots, player_identities and audit_records are insert-only.
--   * The browser never talks to the database: only the game server's own database role does.

create table players (
    player_id      text        primary key check (player_id ~ '^[A-Za-z0-9_-]{1,80}$'),
    revision       bigint      not null check (revision >= 1),
    schema_version integer     not null check (schema_version >= 1),
    -- PlayerDocument (state and idempotency records) in the same JSON as data/players/{id}/state.json.
    -- Older schema versions are migrated on read by the application, as with files.
    document       jsonb       not null,
    updated_at     timestamptz not null default now()
);

-- Create:  insert into players (...) values (...) on conflict (player_id) do nothing;
--          0 rows inserted -> PlayerConflictException (the player already exists).
-- Commit:  update players
--             set revision = $new_revision, schema_version = $schema, document = $document, updated_at = now()
--           where player_id = $player_id and revision = $expected_revision;
--          0 rows updated  -> PlayerConflictException (another instance committed first); the use case retries
--                             from a fresh load (CommitRetry).

-- The LocalPrototype pointer; InternalShared does not use it.
create table meta (
    key   text primary key,
    value text not null
);

create table topple_runs (
    player_id    text        not null references players (player_id),
    run_id       text        not null check (run_id ~ '^[A-Za-z0-9_-]{1,80}$'),
    outcome_hash text        not null,
    -- ToppleRun in the same JSON as data/players/{id}/runs/{runId}.json. Inserted before the player commit
    -- (ADR-0002); a run that no committed history entry references is an orphan and is never served.
    document     jsonb       not null,
    created_at   timestamptz not null default now(),
    primary key (player_id, run_id)
);

create table build_sessions (
    player_id text  primary key references players (player_id),
    -- BuildSessionDocument: the server-owned placements, seed and revision; replaced on every place.
    document  jsonb not null
);

create table build_progress (
    player_id text  primary key references players (player_id),
    -- BuildProgressDocument: best stars, last run per level and the bounded commit idempotency records.
    document  jsonb not null
);

create table build_runs (
    player_id  text        not null references players (player_id),
    run_id     text        not null check (run_id ~ '^[A-Za-z0-9_-]{1,80}$'),
    -- BuildRunDocument: the committed BuildToppleResult timeline and hash. Insert-only.
    document   jsonb       not null,
    created_at timestamptz not null default now(),
    primary key (player_id, run_id)
);
-- Commit: insert the run, upsert build_progress and delete build_sessions in one transaction (ADR-0043).

create table config_snapshots (
    fingerprint    text        primary key check (fingerprint ~ '^[0-9a-f]{64}$'),
    config_version text        not null,
    -- Exact canonical text: the fingerprint is the SHA-256 of these bytes, so it is stored as text, not jsonb.
    document       text        not null,
    created_at     timestamptz not null default now()
);
-- Write-once: insert ... on conflict (fingerprint) do nothing.

create table player_identities (
    provider     text        not null,
    -- SHA-256 of the identity provider's subject; the raw subject is not needed to find the player (PII minimised).
    subject_hash text        not null check (subject_hash ~ '^[0-9a-f]{64}$'),
    player_id    text        not null references players (player_id),
    created_at   timestamptz not null default now(),
    primary key (provider, subject_hash)
);
-- Bind:  insert ... on conflict (provider, subject_hash) do nothing; then select the winning player_id, so two first
--        requests of one identity on two instances end on one player.

create table audit_records (
    player_id  text        not null references players (player_id),
    seq        bigint      not null check (seq >= 1),
    kind       text        not null,
    revision   bigint      not null,
    prev_hash  text        not null check (prev_hash ~ '^[0-9a-f]{64}$'),
    hash       text        not null check (hash ~ '^[0-9a-f]{64}$'),
    -- The sealed record line exactly as written to audit.jsonl: its hash covers these bytes, so text, never jsonb.
    record     text        not null,
    created_at timestamptz not null default now(),
    primary key (player_id, seq)
);
-- Append-only. In a database the audit insert belongs to the same transaction as the player commit, which closes the
-- revision gaps a crash can leave between the state file and audit.jsonl (threat model T-32).

-- The game server is the only client. Row level security is enabled with no policies, so any role other than the
-- server's (for example a provider's public "anon" or "authenticated" roles) can read and write nothing.
alter table players           enable row level security;
alter table topple_runs       enable row level security;
alter table build_sessions    enable row level security;
alter table build_progress    enable row level security;
alter table build_runs        enable row level security;
alter table config_snapshots  enable row level security;
alter table player_identities enable row level security;
alter table audit_records     enable row level security;

-- Least privilege for the server role (create it with a secret password kept outside the repository):
--   grant select, insert, update, delete on build_sessions to domino_server;
--   grant select, insert, update on build_progress to domino_server;
--   grant select, insert on build_runs to domino_server;
--   grant select, insert, update on players to domino_server;
--   grant select, insert on topple_runs, config_snapshots, player_identities, audit_records to domino_server;
--   no delete and no update on the insert-only tables.
