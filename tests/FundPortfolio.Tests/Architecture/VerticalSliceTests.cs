using ArchUnitNET.Domain;
using ArchUnitNET.Fluent.Slices;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using FundPortfolio.Ingestion.Shared;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace FundPortfolio.Tests.Architecture;

/// <summary>Each folder under Features is a slice: it talks to the others only through the tables they write.</summary>
public sealed class VerticalSliceTests
{
    private const string Features = "FundPortfolio.Ingestion.Features";
    private const string Shared = "FundPortfolio.Ingestion.Shared";

    private static readonly ArchUnitNET.Domain.Architecture Ingestion = new ArchLoader()
        .LoadAssemblies(typeof(Cnpj).Assembly)
        .LoadAssemblies(
            typeof(Azure.Storage.Blobs.BlobClient).Assembly,
            typeof(HttpClient).Assembly,
            typeof(Microsoft.Data.SqlClient.SqlConnection).Assembly)
        .Build();

    [Fact]
    public void Slices_do_not_depend_on_each_other() =>
        SliceRuleDefinition.Slices().Matching($"{Features}.(*)").Should().NotDependOnEachOther().Check(Ingestion);

    [Fact]
    public void Shared_code_does_not_depend_on_a_slice() =>
        Types().That().ResideInNamespaceMatching($"^{Shared}")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching($"^{Features}"))
            .Check(Ingestion);

    /// <summary>
    /// Only the types that move data may touch the database, the storage or the network. The rules are what is
    /// left, and they are tested without any of them.
    /// </summary>
    [Fact]
    public void Rules_do_not_touch_database_storage_or_network()
    {
        IObjectProvider<IType> outsideWorld = Types().That()
            .ResideInNamespaceMatching("^(Microsoft.Data.SqlClient|Azure.Storage|System.Net.Http)").As("database, storage or network");

        Classes().That().ResideInNamespaceMatching($"^{Features}")
            .And().DoNotHaveNameMatching("(Store|Client|Handler|Registration)$")
            .Should().NotDependOnAny(outsideWorld)
            .WithoutRequiringPositiveResults()
            .Check(Ingestion);
    }
}
