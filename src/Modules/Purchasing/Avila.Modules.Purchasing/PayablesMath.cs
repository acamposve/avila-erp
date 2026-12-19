using Avila.SharedKernel;

namespace Avila.Modules.Purchasing;

public static class PayablesMath
{
    public const int AmountScale = 4;

    public static string NormalizeCurrency(string? currency)
    {
        var normalized = currency?.Trim().ToUpperInvariant();
        if (normalized is null
            || normalized.Length != 3
            || normalized.Any(character => character is < 'A' or > 'Z'))
        {
            throw new DomainException("PAYABLE_CURRENCY_INVALID");
        }

        return normalized;
    }

    public static decimal NormalizeSignedAmount(decimal amount)
    {
        var normalized = Money.Round(amount, 4);
        if (normalized == 0m)
        {
            throw new DomainException("PAYABLE_AMOUNT_INVALID");
        }

        return normalized;
    }

    public static decimal NormalizePaymentAmount(decimal amount)
    {
        var normalized = Money.Round(amount, 4);
        if (normalized <= 0m)
        {
            throw new DomainException("PAYABLE_PAYMENT_AMOUNT_INVALID");
        }

        return normalized;
    }

    public static decimal NormalizeAllocationAmount(decimal amount)
    {
        var normalized = Money.Round(amount, 4);
        if (normalized <= 0m)
        {
            throw new DomainException("PAYABLE_ALLOCATION_INVALID");
        }

        return normalized;
    }

    public static void EnsurePaymentIsFullyAllocated(decimal paymentAmount, decimal allocated)
    {
        if (Money.Round(paymentAmount, 4) != Money.Round(allocated, 4))
        {
            throw new DomainException("PAYABLE_PAYMENT_ALLOCATION_MISMATCH");
        }
    }

    public static void EnsureNotOverpaid(decimal openAmount, decimal allocation)
    {
        if (allocation > openAmount)
        {
            throw new DomainException("PAYABLE_OVERPAYMENT");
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
