-- The catalog: what is in the archive. Nothing here is ever written back to the archive.

create table asset (
    id            bigint generated always as identity primary key,
    sha256        text not null unique,          -- content hash in hex: the lasting name of a file
    size          bigint not null,
    media_type    text not null,
    width         int,                           -- of the upright image, when known
    height        int,
    image_error   text,                          -- why the image could not be decoded, if so
    first_seen_at timestamptz not null default now()
);

create table scan (
    id              bigint generated always as identity primary key,
    root            text not null,
    sub_path        text,
    state           text not null,
    started_at      timestamptz not null default now(),
    finished_at     timestamptz,
    files_seen      int not null default 0,
    files_new       int not null default 0,
    files_unchanged int not null default 0,
    files_failed    int not null default 0,
    paths_missing   int not null default 0,
    error           text
);

create table scan_failure (
    id       bigint generated always as identity primary key,
    scan_id  bigint not null references scan on delete cascade,
    rel_path text not null,
    reason   text not null
);
create index scan_failure_scan on scan_failure (scan_id);

-- One asset can be in several places. A place is a named root plus a path below it,
-- so the catalog stays valid when the archive is mounted somewhere else.
create table asset_path (
    id             bigint generated always as identity primary key,
    asset_id       bigint not null references asset,
    root           text not null,
    rel_path       text not null,
    size           bigint not null,
    mtime          timestamptz not null,
    last_seen_scan bigint references scan on delete set null,
    missing_since  timestamptz,
    unique (root, rel_path)
);
create index asset_path_asset on asset_path (asset_id);
create index asset_path_prefix on asset_path (root, rel_path text_pattern_ops);

-- Every date we found for an asset, with where it came from. 'value' has no time zone:
-- metadata and file names give local time, the file system gives UTC.
create table asset_date (
    asset_id bigint not null references asset,
    source   text not null,
    value    timestamp not null,
    detail   text,
    primary key (asset_id, source)
);

create table sample (
    id          bigint generated always as identity primary key,
    name        text not null unique,
    description text not null,
    created_at  timestamptz not null default now()
);

create table sample_asset (
    sample_id bigint not null references sample on delete cascade,
    asset_id  bigint not null references asset,
    position  int not null,
    primary key (sample_id, asset_id)
);
create index sample_asset_order on sample_asset (sample_id, position);
