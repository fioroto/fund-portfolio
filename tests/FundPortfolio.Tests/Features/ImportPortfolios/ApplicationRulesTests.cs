using FundPortfolio.Ingestion.Features.ImportPortfolios;

namespace FundPortfolio.Tests.Features.ImportPortfolios;

public sealed class ApplicationRulesTests
{
    /// <summary>Every value of TP_APLIC in the files from November 2025 to November 2026.</summary>
    [Theory]
    [InlineData("Ações", nameof(Application.Share))]
    [InlineData("Ações e outros TVM cedidos em empréstimo", nameof(Application.Share))]
    [InlineData("Brazilian Depository Receipt - BDR", nameof(Application.Share))]
    [InlineData("Certificado ou recibo de depósito de valores mobiliários", nameof(Application.Share))]
    [InlineData("Compras a termo a receber", nameof(Application.Forward))]
    [InlineData("Cotas de Fundos", nameof(Application.FundQuota))]
    [InlineData("Cotas de fundos de investimento - Instrução Nº 409", nameof(Application.FundQuota))]
    [InlineData("Cotas de fundos de renda fixa", nameof(Application.FundQuota))]
    [InlineData("Cotas de fundos de renda variável", nameof(Application.FundQuota))]
    [InlineData("Debêntures", nameof(Application.Debenture))]
    [InlineData("Debêntures conversíveis", nameof(Application.Debenture))]
    [InlineData("Debêntures simples", nameof(Application.Debenture))]
    [InlineData("Depósitos a prazo e outros títulos de IF", nameof(Application.Deposit))]
    [InlineData("DIFERENCIAL DE SWAP A PAGAR", nameof(Application.SwapPayable))]
    [InlineData("DIFERENCIAL DE SWAP A RECEBER", nameof(Application.SwapReceivable))]
    [InlineData("Disponibilidades", nameof(Application.Cash))]
    [InlineData("Investimento no Exterior", nameof(Application.Foreign))]
    [InlineData("Mercado Futuro - Posições compradas", nameof(Application.BoughtFuture))]
    [InlineData("Mercado Futuro - Posições vendidas", nameof(Application.SoldFuture))]
    [InlineData("Obrigações por ações e outros TVM recebidos em empréstimo", nameof(Application.BorrowedShare))]
    [InlineData("Obrigações por compra a termo a pagar", nameof(Application.ForwardObligation))]
    [InlineData("Obrigações por venda a termo a entregar", nameof(Application.ForwardObligation))]
    [InlineData("Opções - Posições lançadas", nameof(Application.WrittenOption))]
    [InlineData("Opções - Posições titulares", nameof(Application.BoughtOption))]
    [InlineData("Operações Compromissadas", nameof(Application.Repo))]
    [InlineData("Outras aplicações", nameof(Application.Other))]
    [InlineData("Outras operações passivas e exigibilidades", nameof(Application.OtherLiability))]
    [InlineData("Outros valores mobiliários ofertados privadamente", nameof(Application.Credit))]
    [InlineData("Outros valores mobiliários registrados na CVM objeto de oferta pública", nameof(Application.Credit))]
    [InlineData("Títulos de Crédito Privado", nameof(Application.Credit))]
    [InlineData("Títulos ligados ao agronegócio", nameof(Application.Credit))]
    [InlineData("Títulos Públicos", nameof(Application.GovernmentBond))]
    [InlineData("Valores a pagar", nameof(Application.Payable))]
    [InlineData("Valores a receber", nameof(Application.Receivable))]
    [InlineData("Vendas a termo a receber", nameof(Application.Forward))]
    [InlineData("Obrigações de um tipo que ainda não existe", nameof(Application.OtherLiability))]
    public void Recognises_every_group_of_positions(string text, string expected) =>
        Assert.Equal(expected, ApplicationRules.Parse(text).ToString());

    [Theory]
    [InlineData("Um tipo que ainda não existe")]
    [InlineData("")]
    public void Refuses_a_group_that_does_not_exist_yet(string text) =>
        Assert.Throws<InvalidDataException>(() => ApplicationRules.Parse(text));

    [Theory]
    [InlineData(nameof(Application.Share), 10, 10)]
    [InlineData(nameof(Application.Share), -10, -10)]
    [InlineData(nameof(Application.Payable), 10, -10)]
    [InlineData(nameof(Application.Payable), -10, -10)]
    [InlineData(nameof(Application.OtherLiability), 10, -10)]
    [InlineData(nameof(Application.BorrowedShare), 10, -10)]
    [InlineData(nameof(Application.ForwardObligation), 10, -10)]
    [InlineData(nameof(Application.BoughtOption), -10, 10)]
    [InlineData(nameof(Application.WrittenOption), 10, -10)]
    [InlineData(nameof(Application.SwapReceivable), 10, 10)]
    [InlineData(nameof(Application.SwapPayable), 10, -10)]
    [InlineData(nameof(Application.BoughtFuture), -10, -10)]
    [InlineData(nameof(Application.SoldFuture), 10, 10)]
    public void Liabilities_subtract_even_when_the_file_shows_them_positive(string application, int value, int expected) =>
        Assert.Equal(expected, Enum.Parse<Application>(application).Signed(value));
}
