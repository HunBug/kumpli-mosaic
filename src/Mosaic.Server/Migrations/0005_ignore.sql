-- A third answer a person can give: "ignore". Something is there that should not count: too small, too
-- blurred, one of a crowd, a head turned away. A tool is neither rewarded nor punished for it, and nobody is
-- asked about it again. Only the list of allowed answers grows; no fact is touched.
alter table fact drop constraint fact_answer_check;
alter table fact add constraint fact_answer_check check (answer in ('yes', 'no', 'ignore', 'withdrawn'));
