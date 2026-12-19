using Avila.SharedKernel;

namespace Avila.Modules.Billing;

public static class ReceivablesMath
{
    public const int MoneyScale = 4;

    public static decimal NormalizeCollectionAmount(decimal amount)
    {
        var normalized = Money.Round(amount, MoneyScale);
        if (normalized <= 0m)
        {
            throw new DomainException("RECEIVABLE_COLLECTION_AMOUNT_INVALID");
        }

        return normalized;
    }

    public static decimal NormalizeAllocationAmount(decimal amount)
    {
        var normalized = Money.Round(amount, MoneyScale);
        if (normalized <= 0m)
        {
            throw new DomainException("RECEIVABLE_ALLOCATION_INVALID");
        }

        return normalized;
    }

    public static string NormalizeCurrency(string? currency)
    {
        var normalized = currency?.Trim().ToUpperInvariant();
        if (normalized is null
            || normalized.Length != 3
            || normalized.Any(character => character is < 'A' or > 'Z'))
        {
            throw new DomainException("RECEIVABLE_CURRENCY_INVALID");
        }

        return normalized;
    }

    public static void EnsureCollectionIsFullyAllocated(decimal collectionAmount, decimal allocated)
    {
        if (Money.Round(collectionAmount, MoneyScale) != Money.Round(allocated, MoneyScale))
        {
            throw new DomainException("RECEIVABLE_COLLECTION_ALLOCATION_MISMATCH");
        }
    }

    public static void EnsureNotOverpaid(decimal openAmount, decimal allocation)
    {
        if (allocation > openAmount)
        {
            throw new DomainException("RECEIVABLE_OVERPAYMENT");
        }
    }

    public static string StatusFor(decimal originalAmount, decimal openAmount)
    {
        if (openAmount == 0m)
        {
            return "settled";
        }

        return Math.Abs(openAmount) < Math.Abs(originalAmount)
            ? "partial"
            : "open";
    }

    public static string AgingBucket(DateOnly documentDate, DateOnly? dueDate, DateOnly asOfDate)
    {
        var basis = dueDate ?? documentDate;
        var days = asOfDate.DayNumber - basis.DayNumber;
        return days switch
        {
            <= 0 => "current",
            <= 30 => "1-30",
            <= 60 => "31-60",
            <= 90 => "61-90",
            _ => "over90"
        };
    }
}
