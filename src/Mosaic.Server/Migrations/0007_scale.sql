-- "Is this fact still the current one?" is asked for every fact in every list: it must not read the whole table.
create index fact_replaces on fact (replaces) where replaces is not null;
-- The named faces of a person, for "looks like" and the counts per person.
create index fact_person on fact (person_id, kind) where person_id is not null;
