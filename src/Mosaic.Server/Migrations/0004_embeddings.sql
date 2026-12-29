-- Embeddings: the numbers a model gives for a finding (a face, later a picture or a text), used to find
-- what is alike. Kept apart from the finding because they are large. They go away with their finding.
create extension if not exists vector;

create table finding_embedding (
    finding_id bigint primary key references finding on delete cascade,
    model      text not null,          -- vectors of different models must never be compared
    dims       int not null,
    embedding  vector not null         -- no fixed length here: each model has its own. Indexes come per model.
);
create index finding_embedding_model on finding_embedding (model);
