namespace FundPortfolio.IntegrationTests.Infrastructure;

/// <summary>Chooses the date and leaves timers alone, so waits between attempts still end.</summary>
internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
