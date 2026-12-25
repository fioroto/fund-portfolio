namespace FundPortfolio.Ingestion.Shared;

/// <summary>What an asset is, as shown to the API.</summary>
internal enum AssetType
{
    Stock,
    Unit,
    Bdr,
    SubscriptionRight,
    Etf,
    Fund,
    Foreign,
    GovernmentBond,
    Repo,
    Debenture,
    BankDeposit,
    PrivateCredit,
    Option,
    Future,
    Swap,
    Forward,
    Cash,
    Receivable,
    Payable,
    Other,
}
