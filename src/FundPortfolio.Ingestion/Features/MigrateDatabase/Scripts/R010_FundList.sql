-- The only door for the list of funds: the table and the columns come from the configuration of the migration.
-- The CNPJ may come with punctuation or without its leading zeros.
create or alter view ingestion.vw_FundList
as
select distinct
    cast(right(replicate('0', 14) + normalized.Cnpj, 14) as char(14)) as Cnpj,
    cast(source.$FundListTickerColumn$ as varchar(20)) as Ticker,
    cast(source.$FundListNameColumn$ as nvarchar(250)) as FundName
from $FundListTable$ as source
cross apply (
    select upper(replace(replace(replace(replace(cast(source.$FundListCnpjColumn$ as varchar(30)), '.', ''), '/', ''), '-', ''), ' ', '')) as Cnpj
) as normalized
where normalized.Cnpj <> '';
go
