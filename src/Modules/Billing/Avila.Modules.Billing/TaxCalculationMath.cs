using Avila.SharedKernel;

namespace Avila.Modules.Billing;

/// <summary>
/// Deterministic tax arithmetic per ADR-010: quantities use 6 decimals,
/// rates use 6 decimals, and monetary bases/taxes use 4 decimals with
/// half-away-from-zero rounding. No default rates or legal values live here.
/// </summary>
public static class TaxCalculationMath
{
    public const int QuantityScale = 6;
    public const int RateScale = 6;
    public const int AmountScale = 4;

    public static string NormalizeCurrency(string? currency)
    {
        var normalized = currency?.Trim().ToUpperInvariant();
        if (normalized is null
            || normalized.Length != 3
            || normalized.Any(character => character is < 'A' or > 'Z'))
        {
            throw new DomainException("TAX_CURRENCY_INVALID");
        }

        return normalized;
    }

    public static decimal NormalizeRate(decimal rate)
    {
        if (rate < 0m)
        {
            throw new DomainException("TAX_RATE_INVALID");
        }

        return Money.Round(rate, RateScale);
    }

    public static decimal NormalizeQuantity(decimal quantity)
    {
        if (quantity <= 0m)
        {
            throw new DomainException("TAX_LINE_INPUT_INVALID");
        }

        return Money.Round(quantity, QuantityScale);
    }

    public static decimal NormalizeUnitPrice(decimal unitPrice)
    {
        if (unitPrice < 0m)
        {
            throw new DomainException("TAX_LINE_INPUT_INVALID");
        }

        return Money.Round(unitPrice, AmountScale);
    }

    public static decimal CalculateLineBase(
        decimal quantity,
        decimal unitPrice,
        decimal discountAmount)
    {
        if (discountAmount < 0m)
        {
            throw new DomainException("TAX_LINE_INPUT_INVALID");
        }

        var normalizedQuantity = NormalizeQuantity(quantity);
        var normalizedUnitPrice = NormalizeUnitPrice(unitPrice);
        var gross = Money.Round(normalizedQuantity * normalizedUnitPrice, AmountScale);
        var discount = Money.Round(discountAmount, AmountScale);
        if (discount > gross)
        {
            throw new DomainException("TAX_DISCOUNT_EXCEEDS_BASE");
        }

        return Money.Round(gross - discount, AmountScale);
    }

    public static decimal CalculateTaxAmount(decimal taxableBase, decimal rate, bool isExempt)
    {
        var normalizedRate = NormalizeRate(rate);
        if (isExempt)
        {
            if (normalizedRate != 0m)
            {
                throw new DomainException("TAX_EXEMPT_RATE_INVALID");
            }

            return 0m;
        }

        if (taxableBase < 0m)
        {
            throw new DomainException("TAX_BASE_INVALID");
        }

        return Money.Round(taxableBase * normalizedRate, AmountScale);
    }
}
