using FundPortfolio.Ingestion.Shared;

namespace FundPortfolio.Ingestion.Features.NameAssets;

/// <summary>Everything the funds say about the same thing. They disagree, so each field goes to the vote.</summary>
internal sealed class Declarations(IEnumerable<Declaration> items)
{
    public static readonly Declarations None = new([]);

    private readonly Declaration[] _items = [.. items];

    public int FundCount => _items.Sum(item => item.FundCount);

    public DateOnly LastReferenceDate => _items.Select(item => item.LastReferenceDate).DefaultIfEmpty().Max();

    public AssetType Type => MostCommon<AssetType>(item => item.AssetType) ?? AssetType.Other;

    /// <summary>The text in use in the latest month that has one. Names change, and the old one stays the most common for a while.</summary>
    public string? Latest(Func<Declaration, string?> read) => LatestWithRivals(read) is [var text, ..] ? text : null;

    /// <summary>
    /// The text in use in the latest month, and then the others of that month with at least half of its votes: while a
    /// name changes, the managers split between the old and the new.
    /// </summary>
    public IReadOnlyList<string> LatestWithRivals(Func<Declaration, string?> read)
    {
        var votes = Count(read)
            .OrderByDescending(vote => vote.LastReferenceDate)
            .ThenByDescending(vote => vote.FundCount)
            .ThenBy(vote => vote.Text.Length)
            .ThenBy(vote => vote.Text, StringComparer.Ordinal)
            .ToArray();
        return [.. votes.Where(vote => vote.LastReferenceDate == votes[0].LastReferenceDate && vote.FundCount >= votes[0].FundCount / 2).Select(vote => vote.Text)];
    }

    /// <summary>The text that most funds gave, counting all the months.</summary>
    public string? MostCommon(Func<Declaration, string?> read) => Count(read)
        .OrderByDescending(vote => vote.FundCount)
        .ThenBy(vote => vote.Text.Length)
        .ThenBy(vote => vote.Text, StringComparer.Ordinal)
        .Select(vote => vote.Text)
        .FirstOrDefault();

    public T? MostCommon<T>(Func<Declaration, T?> read)
        where T : struct => _items
        .Where(item => read(item) is not null)
        .GroupBy(item => read(item))
        .OrderByDescending(group => group.Sum(item => item.FundCount))
        .ThenByDescending(group => group.Max(item => item.LastReferenceDate))
        .Select(group => group.Key)
        .FirstOrDefault();

    private IEnumerable<(string Text, DateOnly LastReferenceDate, int FundCount)> Count(Func<Declaration, string?> read) => _items
        .Select(item => (Text: read(item), item.LastReferenceDate, item.FundCount))
        .Where(item => !string.IsNullOrWhiteSpace(item.Text))
        .GroupBy(item => item.Text!, StringComparer.Ordinal)
        .Select(group => (group.Key, group.Max(item => item.LastReferenceDate), group.Sum(item => item.FundCount)));
}
