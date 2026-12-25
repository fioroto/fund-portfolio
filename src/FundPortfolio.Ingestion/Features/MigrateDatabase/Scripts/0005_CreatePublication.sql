create sequence portfolio.LookThroughPortfolioId as int start with 1 increment by 1;
go

-- A portfolio with the funds inside it opened. A new row appears when a fund inside it changes.
create table portfolio.LookThroughPortfolio
(
    LookThroughPortfolioId int            not null constraint PK_LookThroughPortfolio primary key,
    PortfolioId            int            not null constraint FK_LookThroughPortfolio_Portfolio references portfolio.Portfolio (PortfolioId),
    HoldingCount           int            not null,
    HiddenPercentage       decimal(19, 6) not null,
    HiddenUntil            date           null,
    UndetailedPercentage   decimal(19, 6) not null,
    -- Hidden here or in the funds inside, or still missing there: what the investor cannot see this month.
    UnavailablePercentage  decimal(19, 6) not null,
    ContentHash            char(64)       not null,
    CreatedAt              datetime2(3)   not null constraint DF_LookThroughPortfolio_CreatedAt default sysutcdatetime()
);
create index IX_LookThroughPortfolio_PortfolioId on portfolio.LookThroughPortfolio (PortfolioId, LookThroughPortfolioId) include (HiddenUntil, UnavailablePercentage);
go

create table portfolio.LookThroughHolding
(
    LookThroughPortfolioId int            not null constraint FK_LookThroughHolding_LookThroughPortfolio references portfolio.LookThroughPortfolio (LookThroughPortfolioId),
    SortOrder              int            not null,
    AssetKey               varchar(120)   collate Latin1_General_100_BIN2 not null,
    HoldingKind            varchar(10)    not null constraint CK_LookThroughHolding_HoldingKind check (HoldingKind in ('Asset', 'Liability', 'Derivative')),
    Quantity               decimal(28, 8) null,
    MarketValue            decimal(19, 2) not null,
    Weight                 decimal(19, 6) null,
    constraint PK_LookThroughHolding primary key (LookThroughPortfolioId, SortOrder) with (data_compression = page)
);
go

-- What the API shows. The only table that changes what is on the screen, in a single transaction.
create table portfolio.Publication
(
    Cnpj                   char(14)     not null,
    ReferenceDate          date         not null,
    PortfolioId            int          not null constraint FK_Publication_Portfolio references portfolio.Portfolio (PortfolioId),
    LookThroughPortfolioId int          not null constraint FK_Publication_LookThroughPortfolio references portfolio.LookThroughPortfolio (LookThroughPortfolioId),
    IsCurrent              bit          not null,
    PublishedAt            datetime2(3) not null constraint DF_Publication_PublishedAt default sysutcdatetime(),
    constraint PK_Publication primary key (Cnpj, ReferenceDate)
);
create unique index UX_Publication_Current on portfolio.Publication (Cnpj) where IsCurrent = 1;
go
