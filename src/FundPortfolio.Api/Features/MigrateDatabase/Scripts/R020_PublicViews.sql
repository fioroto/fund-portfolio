-- The month that each fund may show today: the newest released one. An old portfolio leaves by itself, even if nobody
-- registers anything any more. The day changes at midnight UTC. Only the views below read it.
create or alter view portfolio.vw_CurrentMonth
as
select Cnpj, max(ReferenceDate) as ReferenceDate
from portfolio.Portfolio
where IsReleased = 1 and DisplayUntil >= cast(getutcdate() as date)
group by Cnpj;
go

-- Contract with the screen, described in docs/view-contract.md.
create or alter view pub.vw_CurrentPortfolio
as
select
    fund.Cnpj,
    fund.Ticker,
    coalesce(fund.FundName, portfolio.FundName) as FundName,
    portfolio.ReferenceDate,
    portfolio.NetAssetValue,
    portfolio.HiddenPercentage,
    portfolio.UndetailedPercentage,
    holdings.AssetCount,
    portfolio.UpdatedAt as PublishedAt,
    portfolio.Presentation,
    portfolio.DisplayUntil
from portfolio.vw_FundList as fund
join portfolio.vw_CurrentMonth as currentMonth on currentMonth.Cnpj = fund.Cnpj
join portfolio.Portfolio as portfolio on portfolio.Cnpj = currentMonth.Cnpj and portfolio.ReferenceDate = currentMonth.ReferenceDate
cross apply (
    select count(*) as AssetCount
    from portfolio.Holding as holding
    where holding.Cnpj = portfolio.Cnpj and holding.ReferenceDate = portfolio.ReferenceDate
) as holdings;
go

create or alter view pub.vw_HoldingHistory
as
select
    fund.Cnpj,
    fund.Ticker,
    holding.ReferenceDate,
    holding.SortOrder,
    holding.AssetCode,
    holding.Isin,
    holding.AssetName,
    holding.AssetDescription,
    holding.AssetType,
    holding.Sector,
    holding.Issuer,
    holding.MaturityDate,
    holding.Country,
    holding.HeldFundCnpj,
    holding.Quantity,
    holding.MarketValue,
    holding.Weight,
    holding.HoldingKind
from portfolio.vw_FundList as fund
join portfolio.Portfolio as portfolio on portfolio.Cnpj = fund.Cnpj and portfolio.IsReleased = 1
join portfolio.Holding as holding on holding.Cnpj = portfolio.Cnpj and holding.ReferenceDate = portfolio.ReferenceDate;
go

create or alter view pub.vw_LookThroughHolding
as
select
    fund.Cnpj,
    fund.Ticker,
    holding.ReferenceDate,
    holding.SortOrder,
    holding.AssetCode,
    holding.Isin,
    holding.AssetName,
    holding.AssetDescription,
    holding.AssetType,
    holding.Sector,
    holding.Issuer,
    holding.MaturityDate,
    holding.Country,
    holding.HeldFundCnpj,
    holding.Quantity,
    holding.MarketValue,
    holding.Weight,
    holding.HoldingKind
from portfolio.vw_FundList as fund
join portfolio.vw_CurrentMonth as currentMonth on currentMonth.Cnpj = fund.Cnpj
join portfolio.Holding as holding on holding.Cnpj = currentMonth.Cnpj and holding.ReferenceDate = currentMonth.ReferenceDate;
go

create or alter view pub.vw_Coverage
as
select
    fund.Cnpj,
    fund.Ticker,
    coalesce(fund.FundName, newest.FundName) as FundName,
    case
        when newest.ReferenceDate is null then 'NotFound'
        when newest.IsReleased = 0 then newest.BlockReason
        -- The newest portfolio is released, and too old for the screen: nobody registers anything any more.
        when currentMonth.ReferenceDate is null then 'Outdated'
        else 'Open'
    end as Status,
    currentMonth.ReferenceDate as CurrentReferenceDate,
    iif(newest.BlockReason = 'Hidden', nextOpening.HiddenUntil, null) as HiddenUntil
from portfolio.vw_FundList as fund
left join portfolio.vw_CurrentMonth as currentMonth on currentMonth.Cnpj = fund.Cnpj
outer apply (
    select top (1) month.ReferenceDate, month.FundName, month.IsReleased, month.BlockReason
    from portfolio.Portfolio as month
    where month.Cnpj = fund.Cnpj
    order by month.ReferenceDate desc
) as newest
outer apply (
    -- Of the hidden months after the one on the screen, the first to open. Once that day has passed there is no date to
    -- promise: the portfolio enters when CVM remakes the file.
    select min(month.HiddenUntil) as HiddenUntil
    from portfolio.Portfolio as month
    where month.Cnpj = fund.Cnpj
        and month.BlockReason = 'Hidden'
        and month.ReferenceDate > coalesce(currentMonth.ReferenceDate, '0001-01-01')
    having min(month.HiddenUntil) >= cast(getutcdate() as date)
) as nextOpening;
go
