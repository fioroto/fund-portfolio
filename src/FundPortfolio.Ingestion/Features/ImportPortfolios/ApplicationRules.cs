namespace FundPortfolio.Ingestion.Features.ImportPortfolios;

/// <summary>How each group of positions is recognised and enters the sum of the portfolio.</summary>
internal static class ApplicationRules
{
    /// <summary>The first prefix that matches wins.</summary>
    private static readonly (string Prefix, Application Application)[] Prefixes =
    [
        ("Títulos Públicos", Application.GovernmentBond),
        ("Operações Compromissadas", Application.Repo),
        ("Ações", Application.Share),
        ("Certificado ou recibo de depósito", Application.Share),
        ("Brazilian Depository Receipt", Application.Share),
        ("Obrigações por ações", Application.BorrowedShare),
        ("Debêntures", Application.Debenture),
        ("Investimento no Exterior", Application.Foreign),
        ("Cotas de ", Application.FundQuota),
        ("DIFERENCIAL DE SWAP A PAGAR", Application.SwapPayable),
        ("DIFERENCIAL DE SWAP", Application.SwapReceivable),
        ("Opções - Posições titulares", Application.BoughtOption),
        ("Opções", Application.WrittenOption),
        ("Mercado Futuro - Posições vendidas", Application.SoldFuture),
        ("Mercado Futuro", Application.BoughtFuture),
        ("Compras a termo", Application.Forward),
        ("Vendas a termo", Application.Forward),
        ("Obrigações por compra a termo", Application.ForwardObligation),
        ("Obrigações por venda a termo", Application.ForwardObligation),
        ("Depósitos a prazo", Application.Deposit),
        ("Títulos de Crédito Privado", Application.Credit),
        ("Títulos ligados ao agronegócio", Application.Credit),
        ("Outros valores mobiliários", Application.Credit),
        ("Disponibilidades", Application.Cash),
        ("Valores a receber", Application.Receivable),
        ("Valores a pagar", Application.Payable),
        ("Outras operações passivas", Application.OtherLiability),
        ("Obriga", Application.OtherLiability),
        ("Outras aplicações", Application.Other),
    ];

    /// <exception cref="InvalidDataException">
    /// The group is new. Without knowing if it adds or subtracts, a debt could enter the sum as an asset.
    /// </exception>
    public static Application Parse(string text)
    {
        foreach (var (prefix, application) in Prefixes)
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return application;
            }
        }

        throw new InvalidDataException($"The group of positions '{text}' is not known.");
    }

    /// <summary>
    /// The value as it enters the sum. Liabilities come positive in the file and subtract from the portfolio.
    /// Futures come with the sign of the day's adjustment.
    /// </summary>
    public static decimal Signed(this Application application, decimal value) => application switch
    {
        Application.SwapReceivable or Application.BoughtOption => Math.Abs(value),
        Application.SwapPayable or Application.WrittenOption or Application.BorrowedShare or Application.ForwardObligation
            or Application.Payable or Application.OtherLiability => -Math.Abs(value),
        _ => value,
    };

    public static bool IsFuture(this Application application) => application is Application.BoughtFuture or Application.SoldFuture;

    public static bool IsSwap(this Application application) => application is Application.SwapReceivable or Application.SwapPayable;

    /// <summary>Whether the position is on the other side of the asset, such as a borrowed share or a written option.</summary>
    public static bool IsShort(this Application application) =>
        application is Application.BorrowedShare or Application.WrittenOption or Application.SoldFuture;
}
