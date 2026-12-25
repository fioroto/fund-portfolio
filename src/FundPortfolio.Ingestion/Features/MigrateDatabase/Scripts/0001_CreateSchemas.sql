-- ingestion: files received from CVM and the list of funds to follow.
-- portfolio: portfolios, assets and what is published.
-- pub:       read-only contract with the API.
-- All belong to dbo, like the list of funds. Otherwise the API would need permission on the tables behind the views.
create schema ingestion authorization dbo;
go
create schema portfolio authorization dbo;
go
create schema pub authorization dbo;
go

-- The ingestion identity writes data and never changes the structure.
create role ingestion_writer;
grant select, insert, update, delete on schema::ingestion to ingestion_writer;
grant select, insert, update, delete on schema::portfolio to ingestion_writer;

-- The API identity reads the contract and nothing else.
create role portfolio_reader;
grant select on schema::pub to portfolio_reader;
go
