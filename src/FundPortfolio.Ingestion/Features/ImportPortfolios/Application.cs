namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>The group under which a manager files a position (TP_APLIC).</summary>
internal enum Application
{
    GovernmentBond,
    Repo,
    Share,
    BorrowedShare,
    Debenture,
    Foreign,
    FundQuota,
    SwapReceivable,
    SwapPayable,
    BoughtOption,
    WrittenOption,
    BoughtFuture,
    SoldFuture,
    Forward,
    ForwardObligation,
    Deposit,
    Credit,
    Cash,
    Receivable,
    Payable,
    Other,
    OtherLiability,
}
