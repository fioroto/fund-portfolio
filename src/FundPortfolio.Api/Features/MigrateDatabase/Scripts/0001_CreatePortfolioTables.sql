-- It belongs to dbo, like the list of funds. Otherwise who reads the list through the view would need permission on the
-- table behind it.
create schema portfolio authorization dbo;
go

-- One row per fund and month. A portfolio that is not good enough to be shown is not here.
create table portfolio.Portfolio
(
    -- Text without punctuation. Since July 2026 the first twelve positions may hold letters.
    Cnpj             char(14)       not null,
    -- The day of the portfolio: the last one of its month.
    ReferenceDate    date           not null,
    -- As CVM had it on that day.
    FundName         nvarchar(250)  not null,
    -- In reais, on that day.
    NetAssetValue    decimal(19, 2) not null,
    -- What the manager hides, from 0 to 100. It is not among the assets.
    HiddenPercentage decimal(19, 6) not null,
    -- When it becomes visible.
    HiddenUntil      date           null,
    -- Tells who registers whether anything changed.
    ContentHash      char(64)       not null,
    -- In UTC.
    UpdatedAt        datetime2(3)   not null,
    constraint PK_Portfolio primary key (Cnpj, ReferenceDate),
    constraint CK_Portfolio_ReferenceDate check (ReferenceDate = eomonth(ReferenceDate))
);
go

-- The assets of each portfolio, with the funds inside it opened.
create table portfolio.Holding
(
    Cnpj             char(14)       not null,
    ReferenceDate    date           not null,
    -- From the largest to the smallest: assets, then liabilities, then derivatives.
    SortOrder        int            not null,
    -- Asset adds up, Liability subtracts and Derivative stays out of the sum.
    HoldingKind      varchar(10)    not null,
    AssetType        varchar(20)    not null,
    AssetCode        varchar(60)    null,
    Isin             varchar(12)    null,
    -- The main text of the line, such as "Banco do Brasil", and the smaller one, such as "BBAS3, ação ordinária".
    AssetName        nvarchar(250)  not null,
    AssetDescription nvarchar(250)  null,
    Issuer           nvarchar(150)  null,
    Sector           nvarchar(100)  null,
    MaturityDate     date           null,
    Country          nvarchar(60)   null,
    -- The fund behind the quota.
    HeldFundCnpj     char(14)       null,
    Quantity         decimal(28, 8) null,
    -- In reais. Negative for a liability.
    MarketValue      decimal(19, 2) not null,
    -- Percentage of the net asset value, from 0 to 100. Null for a derivative.
    Weight           decimal(19, 6) null,
    constraint PK_Holding primary key (Cnpj, ReferenceDate, SortOrder) with (data_compression = page),
    constraint FK_Holding_Portfolio foreign key (Cnpj, ReferenceDate) references portfolio.Portfolio (Cnpj, ReferenceDate)
);
go

-- The identity of this API writes data and never changes the structure.
create role portfolio_writer;
grant select, insert, update, delete on schema::portfolio to portfolio_writer;

-- Who shows the portfolios only reads them.
create role portfolio_reader;
grant select on schema::portfolio to portfolio_reader;
go
