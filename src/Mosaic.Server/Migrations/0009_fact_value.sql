-- Some facts say more than yes or no: "the level of this photo is nude", "this box shows a female breast, exposed".
-- What is said goes into "value". Only a column is added; no fact is touched (they cannot be).
alter table fact add column value text;

-- The view names its columns when it is made: make it again so that it has the new one.
create or replace view fact_current as
select f.* from fact f
 where f.answer <> 'withdrawn'
   and not exists (select 1 from fact newer where newer.replaces = f.id);
