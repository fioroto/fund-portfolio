using ArchUnitNET.Fluent.Slices;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace FundPortfolio.Api.Tests.Architecture;

/// <summary>Each folder under Features is a slice: one address of the API with everything that it needs.</summary>
public sealed class VerticalSliceTests
{
    private const string Features = "FundPortfolio.Api.Features";

    private static readonly ArchUnitNET.Domain.Architecture Api = new ArchLoader().LoadAssemblies(typeof(Program).Assembly).Build();

    [Fact]
    public void Slices_do_not_depend_on_each_other() =>
        SliceRuleDefinition.Slices().Matching($"{Features}.(*)").Should().NotDependOnEachOther().Check(Api);

    [Fact]
    public void What_the_slices_share_does_not_depend_on_a_slice() =>
        Types().That().ResideInNamespaceMatching(@"^FundPortfolio\.Api\.(Shared|Contract)")
            .Should().NotDependOnAny(Types().That().ResideInNamespaceMatching($"^{Features}"))
            .Check(Api);
}
