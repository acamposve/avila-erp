using Avila.SharedKernel;

namespace Avila.Modules.Purchasing;

public static class PurchasingMath
{
    public const int QuantityScale = 6;
    public const int AmountScale = 4;
    public const int CostScale = 6;

    public static string NormalizeCurrency(string? currency)
    {
        var normalized = currency?.Trim().ToUpperInvariant();
        if (normalized is null
            || normalized.Length != 3
            || normalized.Any(character => character is < 'A' or > 'Z'))
        {
            throw new DomainException("PURCHASING_CURRENCY_INVALID");
        }

        return normalized;
    }

    public static decimal NormalizeQuantity(decimal quantity)
    {
        var normalized = Money.Round(quantity, QuantityScale);
        if (normalized <= 0m)
        {
            throw new DomainException("PURCHASING_QUANTITY_INVALID");
        }

        return normalized;
    }

    public static decimal NormalizeAmount(decimal amount)
    {
        if (amount < 0m)
        {
            throw new DomainException("PURCHASING_AMOUNT_INVALID");
        }

        return Money.Round(amount, AmountScale);
    }

    public static decimal LineTotal(decimal quantity, decimal unitCost)
    {
        var normalizedQuantity = NormalizeQuantity(quantity);
        if (unitCost < 0m)
        {
            throw new DomainException("PURCHASING_COST_INVALID");
        }

        return Money.Round(normalizedQuantity * unitCost, AmountScale);
    }

    public static decimal BaseQuantity(decimal quantity, decimal conversionFactor)
    {
        var normalizedQuantity = NormalizeQuantity(quantity);
        if (conversionFactor <= 0m)
        {
            throw new DomainException("PURCHASING_CONVERSION_INVALID");
        }

        var converted = Money.Round(normalizedQuantity * conversionFactor, QuantityScale);
        if (converted <= 0m)
        {
            throw new DomainException("PURCHASING_CONVERSION_INVALID");
        }

        return converted;
    }

    public static decimal BaseUnitCost(decimal totalCost, decimal baseQuantity)
    {
        if (totalCost < 0m || baseQuantity <= 0m)
        {
            throw new DomainException("PURCHASING_COST_INVALID");
        }

        return Money.Round(totalCost / baseQuantity, CostScale);
    }
}
