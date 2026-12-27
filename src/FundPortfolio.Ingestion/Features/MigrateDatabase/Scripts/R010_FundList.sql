-- The only door for the list of funds: the table and the columns come from the configuration of the migration.
-- The CNPJ may come with punctuation or without its leading zeros, the texts with spaces around them, and the
-- columns with another collation.
create or alter view ingestion.vw_FundList
as
select distinct
    cast(right(replicate('0', 14) + normalized.Cnpj, 14) as char(14)) collate database_default as Cnpj,
    nullif(upper(trim(cast(source.$FundListTickerColumn$ as varchar(20)))), '') collate database_default as Ticker,
    nullif(trim(cast(source.$FundListNameColumn$ as nvarchar(250))), '') collate database_default as FundName
from $FundListTable$ as source
cross apply (
    select upper(replace(replace(replace(replace(cast(source.$FundListCnpjColumn$ as varchar(30)), '.', ''), '/', ''), '-', ''), ' ', '')) as Cnpj
) as normalized
where normalized.Cnpj <> '';
go
