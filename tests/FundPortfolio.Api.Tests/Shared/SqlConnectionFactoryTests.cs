using Microsoft.Data.SqlClient;

namespace FundPortfolio.Api.Tests.Shared;

public sealed class SqlConnectionFactoryTests
{
    /// <summary>
    /// No line of code uses the package that does it (Microsoft.Data.SqlClient.Extensions.Azure), so only production
    /// would notice that it is gone.
    /// </summary>
    [Fact]
    public void Knows_how_to_log_in_with_the_identity_of_the_workload() =>
        Assert.NotNull(SqlAuthenticationProvider.GetProvider(SqlAuthenticationMethod.ActiveDirectoryWorkloadIdentity));
}
