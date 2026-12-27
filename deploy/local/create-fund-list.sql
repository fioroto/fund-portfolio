-- Stands for the table that already exists in production. Run again, it changes nothing.
if db_id('FundPortfolio') is null create database FundPortfolio;
go
use FundPortfolio;
go
if object_id('dbo.FundList') is null
begin
    create table dbo.FundList
    (
        Cnpj     varchar(18)   not null,
        Ticker   varchar(10)   null,
        FundName nvarchar(200) null
    );

    insert into dbo.FundList (Cnpj, Ticker, FundName)
    values ('10.406.511/0001-61', 'BOVA11', N'iShares Ibovespa'),
           ('44.417.598/0001-94', null, N'Persevera Nemesis');
end;
go
