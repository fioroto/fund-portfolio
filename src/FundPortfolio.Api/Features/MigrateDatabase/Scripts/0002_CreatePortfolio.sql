-- One row per fund and month: the portfolio when it is released, or why it is not. SQL Server keeps what each row was
-- before, so the portfolio that was on the screen on any day can be shown again.
create table portfolio.Portfolio
(
    Cnpj                 char(14)       not null,
    -- Last day of the month of the portfolio.
    ReferenceDate        date           not null,
    FundName             nvarchar(250)  not null,
    -- Decided by who registers the portfolio. The views only show what is released.
    IsReleased           bit            not null,
    BlockReason          varchar(20)    null,
    BlockDetail          nvarchar(250)  null,
    NetAssetValue        decimal(19, 2) null,
    -- Percentages of the net asset value, from 0 to 100. With the weights they add up to 100.
    HiddenPercentage     decimal(19, 6) null,
    UndetailedPercentage decimal(19, 6) null,
    -- When what the manager hides becomes visible.
    HiddenUntil          date           null,
    -- What explains the fund to the investor.
    Presentation         varchar(20)    null,
    -- Last day on the screen.
    DisplayUntil         date           null,
    -- Where the portfolio came from: the file of CVM and the version of the program that read it.
    SourceFile           varchar(100)   not null,
    ScriptVersion        varchar(20)    not null,
    -- Tells who registers whether anything changed.
    ContentHash          char(64)       not null,
    UpdatedAt            datetime2(3)   generated always as row start not null,
    ReplacedAt           datetime2(3)   generated always as row end hidden not null,
    period for system_time (UpdatedAt, ReplacedAt),
    constraint PK_Portfolio primary key (Cnpj, ReferenceDate),
    constraint CK_Portfolio_ReferenceDate check (ReferenceDate = eomonth(ReferenceDate)),
    constraint CK_Portfolio_IsReleased check
    (
        (IsReleased = 1 and BlockReason is null and NetAssetValue is not null and HiddenPercentage is not null
            and UndetailedPercentage is not null and Presentation is not null and DisplayUntil is not null)
        or (IsReleased = 0 and BlockReason is not null)
    )
)
with (system_versioning = on (history_table = portfolio.ReplacedPortfolio));
go

-- The assets of each released portfolio, in the order of the screen, with everything that the screen shows about them.
create table portfolio.Holding
(
    Cnpj             char(14)       not null,
    ReferenceDate    date           not null,
    SortOrder        int            not null,
    -- Asset adds up, Liability subtracts and Derivative stays out of the sum.
    HoldingKind      varchar(10)    not null,
    AssetType        varchar(20)    not null,
    AssetCode        varchar(60)    null,
    Isin             varchar(12)    null,
    AssetName        nvarchar(250)  not null,
    AssetDescription nvarchar(250)  null,
    Issuer           nvarchar(150)  null,
    Sector           nvarchar(100)  null,
    MaturityDate     date           null,
    Country          nvarchar(60)   null,
    HeldFundCnpj     char(14)       null,
    Quantity         decimal(28, 8) null,
    MarketValue      decimal(19, 2) not null,
    Weight           decimal(19, 6) null,
    InsertedAt       datetime2(3)   generated always as row start hidden not null,
    ReplacedAt       datetime2(3)   generated always as row end hidden not null,
    period for system_time (InsertedAt, ReplacedAt),
    constraint PK_Holding primary key (Cnpj, ReferenceDate, SortOrder) with (data_compression = page),
    constraint FK_Holding_Portfolio foreign key (Cnpj, ReferenceDate) references portfolio.Portfolio (Cnpj, ReferenceDate)
)
with (system_versioning = on (history_table = portfolio.ReplacedHolding));
go
