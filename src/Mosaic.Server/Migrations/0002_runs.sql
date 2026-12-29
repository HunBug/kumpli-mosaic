-- Runs: one tool over one sample. run_item is the queue and the progress at once.

create table tool (
    name          text not null,
    version       text not null,
    reads         jsonb not null,          -- media types it takes
    finds         jsonb not null,          -- kinds of finding it gives
    gpu_memory_mb int not null default 0,
    first_seen_at timestamptz not null default now(),
    primary key (name, version)
);

create table runner (
    id           bigint generated always as identity primary key,
    name         text not null unique,
    trust        text not null default 'home',   -- 'home' or 'guest'; set by a person, never by the runner
    paused       boolean not null default false,
    tools        jsonb not null default '[]',
    info         jsonb not null default '{}',
    last_seen_at timestamptz not null default now()
);

create table run (
    id           bigint generated always as identity primary key,
    tool         text not null,
    tool_version text not null,
    settings     jsonb not null default '{}',
    sample_id    bigint not null references sample,
    kind         text not null default 'experiment',
    stopped      boolean not null default false,
    note         text,
    created_at   timestamptz not null default now()
);

create table run_item (
    run_id       bigint not null references run on delete cascade,
    asset_id     bigint not null references asset,
    state        text not null default 'waiting',   -- waiting, working, done, failed
    attempts     int not null default 0,
    runner_id    bigint references runner,
    leased_until timestamptz,
    started_at   timestamptz,
    finished_at  timestamptz,
    duration_ms  int,
    error        text,
    primary key (run_id, asset_id)
);
create index run_item_open on run_item (run_id, asset_id) where state in ('waiting', 'working');

-- What a tool said in a run. A guess, never a fact. Goes away with its run.
create table finding (
    id       bigint generated always as identity primary key,
    run_id   bigint not null references run on delete cascade,
    asset_id bigint not null references asset,
    kind     text not null,
    region   jsonb,                 -- null: the whole asset
    score    real,
    data     jsonb not null default '{}'
);
create index finding_run_asset on finding (run_id, asset_id);
