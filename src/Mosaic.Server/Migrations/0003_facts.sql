-- Facts: what a person said. The most valuable data Mosaic holds, because it costs our own evenings.
-- A fact is only ever added. A correction or an undo is a new fact that names the one it replaces.

create table person (
    id         bigint generated always as identity primary key,
    uid        uuid not null unique default gen_random_uuid(),   -- the lasting name, used in the facts files
    name       text not null,
    kind       text not null default 'person',                   -- 'person' or 'pet'
    created_at timestamptz not null default now()
);

create table fact (
    id         bigint generated always as identity primary key,
    uid        uuid not null unique,
    asset_id   bigint not null references asset,
    region     jsonb,                                  -- null: the whole asset
    kind       text not null,
    answer     text not null check (answer in ('yes', 'no', 'withdrawn')),
    person_id  bigint references person,
    replaces   bigint unique references fact,          -- a fact is replaced at most once
    source     jsonb not null default '{}',            -- the finding it came from, copied: runs can be deleted
    created_by text not null,
    created_at timestamptz not null default now()
);
create index fact_asset on fact (asset_id);

-- The database itself refuses to change or remove a fact, whatever the code above it does.
create function fact_is_append_only() returns trigger language plpgsql as $$
begin
    raise exception 'Facts are only ever added. A correction is a new fact that replaces the old one.'
        using errcode = 'P0001';
end $$;

create trigger fact_no_update_or_delete before update or delete on fact
    for each row execute function fact_is_append_only();
create trigger fact_no_truncate before truncate on fact
    for each statement execute function fact_is_append_only();

-- The facts that hold now: not replaced, and not an undo.
create view fact_current as
select f.* from fact f
 where f.answer <> 'withdrawn'
   and not exists (select 1 from fact newer where newer.replaces = f.id);

-- Which facts are already in the plain files (see FactStore). Kept apart because facts cannot be updated.
create table fact_export (
    fact_id     bigint primary key references fact,
    exported_at timestamptz not null default now()
);
