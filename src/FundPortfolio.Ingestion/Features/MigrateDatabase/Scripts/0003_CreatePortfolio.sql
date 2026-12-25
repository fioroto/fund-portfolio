-- Ids are reserved in blocks, so that a portfolio and its holdings are written together in bulk.
create sequence portfolio.PortfolioId as int start with 1 increment by 1;
go

-- One row per fund, month and version. Never updated: a correction from CVM is a new version.
create table portfolio.Portfolio
(
    PortfolioId           int            not null constraint PK_Portfolio primary key,
    Cnpj                  char(14)       not null,
    ReferenceDate         date           not null,
    Version               int            not null,
    SourceFileId          int            not null constraint FK_Portfolio_SourceFile references ingestion.SourceFile (SourceFileId),
    FundName              nvarchar(250)  not null,
    IsEtf                 bit            not null,
    NetAssetValue         decimal(19, 2) not null,
    -- Net share that the manager hides. With the weights and UndetailedPercentage it adds up to 100.
    HiddenPercentage      decimal(19, 6) not null,
    -- The same without netting assets against liabilities: the measure of how much cannot be seen.
    GrossHiddenPercentage decimal(19, 6) not null,
    HiddenUntil           date           null,
    UndetailedPercentage  decimal(19, 6) not null,
    Status                varchar(10)    not null constraint CK_Portfolio_Status check (Status in ('Valid', 'Rejected')),
    RejectionReason       nvarchar(200)  null,
    ContentHash           char(64)       not null,
    CreatedAt             datetime2(3)   not null constraint DF_Portfolio_CreatedAt default sysutcdatetime(),
    constraint UQ_Portfolio unique (Cnpj, ReferenceDate, Version),
    constraint CK_Portfolio_RejectionReason check ((Status = 'Rejected' and RejectionReason is not null) or (Status = 'Valid' and RejectionReason is null))
);
create index IX_Portfolio_ReferenceDate on portfolio.Portfolio (ReferenceDate, Cnpj, Version) include (Status, IsEtf);
go

-- The positions as the manager declared them, one row per asset.
create table portfolio.Holding
(
    PortfolioId int            not null constraint FK_Holding_Portfolio references portfolio.Portfolio (PortfolioId),
    SortOrder   int            not null,
    AssetKey    varchar(120)   collate Latin1_General_100_BIN2 not null,
    HoldingKind varchar(10)    not null constraint CK_Holding_HoldingKind check (HoldingKind in ('Asset', 'Liability', 'Derivative')),
    Quantity    decimal(28, 8) null,
    MarketValue decimal(19, 2) not null,
    -- Percentage of the net asset value, from 0 to 100. Null for a derivative that is out of the sum.
    Weight      decimal(19, 6) null,
    constraint PK_Holding primary key (PortfolioId, SortOrder) with (data_compression = page)
);
go

-- What the funds in the zip say about each asset in each month. One row per distinct set of facts.
create table portfolio.DeclaredAsset
(
    ReferenceDate date           not null,
    LineNumber    int            not null,
    AssetKey      varchar(120)   collate Latin1_General_100_BIN2 not null,
    AssetType     varchar(20)    not null,
    -- The type in the words of CVM, such as "Ação preferencial" or "Letra Financeira".
    SecurityType  nvarchar(80)   null,
    AssetCode     varchar(60)    null,
    Isin          varchar(12)    null,
    DeclaredName  nvarchar(250)  null,
    IssuerCnpj    char(14)       null,
    IssuerName    nvarchar(150)  null,
    StartDate     date           null,
    MaturityDate  date           null,
    IndexCode     varchar(10)    null,
    IndexPercentage decimal(19, 6) null,
    Spread        decimal(19, 6) null,
    FixedRate     decimal(19, 6) null,
    Country       nvarchar(60)   null,
    -- How many funds declared exactly this.
    FundCount     int            not null,
    constraint PK_DeclaredAsset primary key (ReferenceDate, LineNumber) with (data_compression = page)
);
go
