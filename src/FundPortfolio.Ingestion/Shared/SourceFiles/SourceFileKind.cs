namespace FundPortfolio.Ingestion.Shared.SourceFiles;

internal enum SourceFileKind
{
    /// <summary>The monthly zip with the portfolio of every fund (CDA).</summary>
    Portfolios,

    /// <summary>The list of public companies.</summary>
    CompanyRegister,

    /// <summary>The yearly registration forms (FCA): stock codes and sector of each company.</summary>
    CompanyForm,

    /// <summary>The yearly reference forms (FRE): debentures issued by each company.</summary>
    ReferenceForm,
}
