-- What explains the fund to the investor. The next run finds out: until then every fund shows its list of assets.
alter table portfolio.LookThroughPortfolio add Presentation varchar(12) null
    constraint CK_LookThroughPortfolio_Presentation check (Presentation in ('Holdings', 'SingleAsset', 'Futures'));
-- The last day on the screen, chosen by the program and checked by the views.
alter table portfolio.Publication add DisplayUntil date null;
go

update portfolio.LookThroughPortfolio set Presentation = 'Holdings';
update publication
set DisplayUntil = eomonth(publication.ReferenceDate, iif(portfolio.IsEtf = 1, 2, 8))
from portfolio.Publication as publication
join portfolio.Portfolio as portfolio on portfolio.PortfolioId = publication.PortfolioId;
go

alter table portfolio.LookThroughPortfolio alter column Presentation varchar(12) not null;
alter table portfolio.Publication alter column DisplayUntil date not null;
go
