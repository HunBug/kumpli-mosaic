-- Small choices a person makes for the whole lab, kept on the server so every app sees the same:
-- for a start, which tools are ticked by default when a run is started.
create table setting (
    key        text primary key,
    value      jsonb not null,
    changed_at timestamptz not null default now()
);
