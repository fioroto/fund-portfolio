using System.ComponentModel.DataAnnotations;

namespace FundPortfolio.Api.Contract;

/// <summary>Every portfolio is of the last day of a month. Any other day would be a second portfolio of the same month.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class LastDayOfMonthAttribute() : ValidationAttribute("{0} must be the last day of a month, such as 2026-11-30.")
{
    public override bool IsValid(object? value) => value is DateOnly date && date.Day == DateTime.DaysInMonth(date.Year, date.Month);
}
