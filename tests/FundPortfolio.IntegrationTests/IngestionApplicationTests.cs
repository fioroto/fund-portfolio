using FundPortfolio.IntegrationTests.Infrastructure;

namespace FundPortfolio.IntegrationTests;

public sealed class IngestionApplicationTests(Containers containers)
{
    // An exception that nobody catches would end the container with code 139, which looks like a crash of .NET.
    [Fact]
    public async Task A_database_that_does_not_answer_ends_the_run_as_failed()
    {
        var system = await IngestionSystem.CreateAsync(containers);
        system.Settings["Database:ConnectionString"] =
            "Server=127.0.0.1,1;Connect Timeout=1;ConnectRetryCount=0;User Id=nobody;Password=nothing;TrustServerCertificate=True";

        Assert.False(await system.RunAsync("ingest"));
    }
}
