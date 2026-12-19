using Avila.SharedKernel;

namespace Avila.Modules.Sales;

public static class SalesMath
{
    public const int QuantityScale = 6;
    public const int MoneyScale = 4;

    public static decimal NormalizeQuantity(decimal quantity)
    {
        var normalized = Money.Round(quantity, QuantityScale);
        if (normalized <= 0m)
        {
            throw new DomainException("SALES_QUANTITY_INVALID");
        }

        return normalized;
    }

    public static decimal NormalizeUnitPrice(decimal unitPrice)
    {
        var normalized = Money.Round(unitPrice, MoneyScale);
        if (normalized < 0m)
        {
            throw new DomainException("SALES_UNIT_PRICE_INVALID");
        }

        return normalized;
    }

    public static decimal NormalizeDiscount(decimal discount)
    {
        var normalized = Money.Round(discount, MoneyScale);
        if (normalized < 0m)
        {
            throw new DomainException("SALES_DISCOUNT_INVALID");
        }

        return normalized;
    }

    public static decimal NormalizeCreditLimit(decimal creditLimit)
    {
        var normalized = Money.Round(creditLimit, MoneyScale);
        if (normalized < 0m)
        {
            throw new DomainException("SALES_CREDIT_LIMIT_INVALID");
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
            throw new DomainException("SALES_CURRENCY_INVALID");
        }

        return normalized;
    }

    public static void EnsureCreditLimit(decimal exposure, decimal orderTotal, decimal creditLimit)
    {
        var used = Money.Round(exposure + orderTotal, MoneyScale);
        if (used > Money.Round(creditLimit, MoneyScale))
        {
            throw new DomainException("SALES_CREDIT_LIMIT_EXCEEDED");
        }
    }
}
