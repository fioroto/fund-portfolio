-- False when the file says neither the name of the asset nor who issued it. The next run finds out.
alter table portfolio.Asset add IsIdentified bit not null constraint DF_Asset_IsIdentified default 1;

alter table portfolio.LookThroughPortfolio drop constraint CK_LookThroughPortfolio_Presentation;
alter table portfolio.LookThroughPortfolio add constraint CK_LookThroughPortfolio_Presentation
    check (Presentation in ('Holdings', 'SingleAsset', 'Futures', 'Unidentified'));
go
