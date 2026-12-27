-- What each fund may show today. An old portfolio leaves by itself, even if the program stops running. The day changes
-- at midnight UTC. Only the views below read it.
create or alter view portfolio.vw_CurrentPublication
as
select Cnpj, ReferenceDate, PortfolioId, LookThroughPortfolioId, DisplayUntil, PublishedAt
from portfolio.Publication
where IsCurrent = 1 and DisplayUntil >= cast(getutcdate() as date);
go

-- What became of each month of each fund, by its newest version. A month still being processed is left out.
create or alter view portfolio.vw_DeliveredMonth
as
select month.Cnpj, month.ReferenceDate, month.FundName, month.Status, month.HiddenUntil
from (
    select
        portfolio.Cnpj,
        portfolio.ReferenceDate,
        portfolio.FundName,
        lookThrough.HiddenUntil,
        case
            when publication.Cnpj is not null then 'Open'
            when portfolio.Status = 'Rejected' then 'Rejected'
            when lookThrough.HiddenUntil is not null then 'Hidden'
        end as Status,
        row_number() over (partition by portfolio.Cnpj, portfolio.ReferenceDate order by portfolio.Version desc) as Recency
    from portfolio.Portfolio as portfolio
    left join portfolio.Publication as publication
        on publication.Cnpj = portfolio.Cnpj and publication.ReferenceDate = portfolio.ReferenceDate
    outer apply (
        select top (1) candidate.HiddenUntil
        from portfolio.LookThroughPortfolio as candidate
        where candidate.PortfolioId = portfolio.PortfolioId
        order by candidate.LookThroughPortfolioId desc
    ) as lookThrough
) as month
where month.Recency = 1 and month.Status is not null;
go

-- Contract with the API, described in docs/view-contract.md.
create or alter view pub.vw_CurrentPortfolio
as
select
    fund.Cnpj,
    fund.Ticker,
    coalesce(fund.FundName, portfolio.FundName) as FundName,
    publication.ReferenceDate,
    portfolio.NetAssetValue,
    lookThrough.HiddenPercentage,
    lookThrough.UndetailedPercentage,
    lookThrough.HoldingCount as AssetCount,
    publication.PublishedAt,
    lookThrough.Presentation,
    publication.DisplayUntil
from ingestion.vw_FundList as fund
join portfolio.vw_CurrentPublication as publication on publication.Cnpj = fund.Cnpj
join portfolio.Portfolio as portfolio on portfolio.PortfolioId = publication.PortfolioId
join portfolio.LookThroughPortfolio as lookThrough on lookThrough.LookThroughPortfolioId = publication.LookThroughPortfolioId;
go

create or alter view pub.vw_HoldingHistory
as
select
    fund.Cnpj,
    fund.Ticker,
    publication.ReferenceDate,
    holding.SortOrder,
    asset.AssetCode,
    asset.Isin,
    asset.AssetName,
    asset.AssetDescription,
    asset.AssetType,
    asset.Sector,
    asset.Issuer,
    asset.MaturityDate,
    asset.Country,
    asset.HeldFundCnpj,
    holding.Quantity,
    holding.MarketValue,
    holding.Weight,
    holding.HoldingKind
from ingestion.vw_FundList as fund
join portfolio.Publication as publication on publication.Cnpj = fund.Cnpj
join portfolio.LookThroughHolding as holding on holding.LookThroughPortfolioId = publication.LookThroughPortfolioId
join portfolio.Asset as asset on asset.AssetKey = holding.AssetKey;
go

create or alter view pub.vw_LookThroughHolding
as
select
    fund.Cnpj,
    fund.Ticker,
    publication.ReferenceDate,
    holding.SortOrder,
    asset.AssetCode,
    asset.Isin,
    asset.AssetName,
    asset.AssetDescription,
    asset.AssetType,
    asset.Sector,
    asset.Issuer,
    asset.MaturityDate,
    asset.Country,
    asset.HeldFundCnpj,
    holding.Quantity,
    holding.MarketValue,
    holding.Weight,
    holding.HoldingKind
from ingestion.vw_FundList as fund
join portfolio.vw_CurrentPublication as publication on publication.Cnpj = fund.Cnpj
join portfolio.LookThroughHolding as holding on holding.LookThroughPortfolioId = publication.LookThroughPortfolioId
join portfolio.Asset as asset on asset.AssetKey = holding.AssetKey;
go

create or alter view pub.vw_DeclaredHolding
as
select
    fund.Cnpj,
    fund.Ticker,
    publication.ReferenceDate,
    holding.SortOrder,
    asset.AssetCode,
    asset.Isin,
    asset.AssetName,
    asset.AssetDescription,
    asset.AssetType,
    asset.Sector,
    asset.Issuer,
    asset.MaturityDate,
    asset.Country,
    asset.HeldFundCnpj,
    holding.Quantity,
    holding.MarketValue,
    holding.Weight,
    holding.HoldingKind
from ingestion.vw_FundList as fund
join portfolio.vw_CurrentPublication as publication on publication.Cnpj = fund.Cnpj
join portfolio.Holding as holding on holding.PortfolioId = publication.PortfolioId
join portfolio.Asset as asset on asset.AssetKey = holding.AssetKey;
go

create or alter view pub.vw_Coverage
as
select
    fund.Cnpj,
    fund.Ticker,
    coalesce(fund.FundName, delivery.FundName) as FundName,
    case
        when delivery.ReferenceDate is null then iif(anyMonth.Cnpj is null, 'NotFound', 'NotDelivered')
        -- Managers deliver during the month that follows, so only the second month without a portfolio counts.
        when delivery.ReferenceDate < eomonth(newest.ReferenceDate, -1) then 'NotDelivered'
        -- The last portfolio is open, and too old for the screen. If other funds have a newer month, the manager is late.
        -- If none has, the files stopped coming.
        when delivery.Status = 'Open' and currentPublication.Cnpj is null
            then iif(delivery.ReferenceDate < newest.ReferenceDate, 'NotDelivered', 'Outdated')
        else delivery.Status
    end as Status,
    currentPublication.ReferenceDate as CurrentReferenceDate,
    iif(delivery.Status = 'Hidden', nextOpening.HiddenUntil, null) as HiddenUntil
from ingestion.vw_FundList as fund
cross join (select max(ReferenceDate) as ReferenceDate from portfolio.Portfolio) as newest
outer apply (
    select top (1) portfolio.Cnpj
    from portfolio.Portfolio as portfolio
    where portfolio.Cnpj = fund.Cnpj
) as anyMonth
outer apply (
    select top (1) month.ReferenceDate, month.FundName, month.Status
    from portfolio.vw_DeliveredMonth as month
    where month.Cnpj = fund.Cnpj
    order by month.ReferenceDate desc
) as delivery
left join portfolio.vw_CurrentPublication as currentPublication on currentPublication.Cnpj = fund.Cnpj
outer apply (
    -- Of the hidden months after the one on the screen, the first to open. Once that day has passed there is no date to
    -- promise: the portfolio enters when CVM remakes the file.
    select min(month.HiddenUntil) as HiddenUntil
    from portfolio.vw_DeliveredMonth as month
    where month.Cnpj = fund.Cnpj
        and month.Status = 'Hidden'
        and month.ReferenceDate > coalesce(currentPublication.ReferenceDate, '0001-01-01')
    having min(month.HiddenUntil) >= cast(getutcdate() as date)
) as nextOpening;
go
