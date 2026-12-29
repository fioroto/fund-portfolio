-- portfolio: the portfolios, as they were registered.
-- pub:       what the screen reads. It is a contract, described in docs/view-contract.md.
-- Both belong to dbo, like the list of funds. Otherwise who reads the views would need permission on the tables behind them.
create schema portfolio authorization dbo;
go
create schema pub authorization dbo;
go

-- The identity of this API writes data and never changes the structure.
create role portfolio_writer;
grant select, insert, update, delete on schema::portfolio to portfolio_writer;

-- Who feeds the screen reads the contract and nothing else.
create role portfolio_reader;
grant select on schema::pub to portfolio_reader;
go
