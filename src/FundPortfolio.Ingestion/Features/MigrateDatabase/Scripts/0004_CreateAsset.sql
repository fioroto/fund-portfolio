-- First four letters of a stock or debenture code and the company behind it.
create table portfolio.Issuer
(
    IssuerCode  char(4)       collate Latin1_General_100_BIN2 not null constraint PK_Issuer primary key,
    Cnpj        char(14)      not null,
    TradeName   nvarchar(150) null,
    LegalName   nvarchar(150) null,
    Sector      nvarchar(100) null,
    -- Declared: the company told CVM that the code is its own.
    -- Matched: deduced from the issue and maturity dates of a debenture.
    MatchSource varchar(10)   not null constraint CK_Issuer_MatchSource check (MatchSource in ('Declared', 'Matched')),
    UpdatedAt   datetime2(3)  not null constraint DF_Issuer_UpdatedAt default sysutcdatetime()
);
go

-- How each asset appears on the screen. Rebuilt on every run from DeclaredAsset and Issuer.
create table portfolio.Asset
(
    AssetKey         varchar(120)  collate Latin1_General_100_BIN2 not null constraint PK_Asset primary key,
    AssetType        varchar(20)   not null,
    AssetCode        varchar(60)   null,
    Isin             varchar(12)   null,
    AssetName        nvarchar(250) not null,
    AssetDescription nvarchar(250) null,
    Issuer           nvarchar(150) null,
    Sector           nvarchar(100) null,
    MaturityDate     date          null,
    Country          nvarchar(60)  null,
    HeldFundCnpj     char(14)      null,
    UpdatedAt        datetime2(3)  not null constraint DF_Asset_UpdatedAt default sysutcdatetime()
);
go
