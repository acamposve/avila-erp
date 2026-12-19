using Avila.SharedKernel;

namespace Avila.Modules.Billing;

public static class FiscalBillingMath
{
    public const int QuantityScale = 6;
    public const int MoneyScale = 4;

    public static decimal NormalizeCreditQuantity(decimal quantity)
    {
        var normalized = Money.Round(quantity, QuantityScale);
        if (normalized <= 0m)
        {
            throw new DomainException("BILLING_CREDIT_QUANTITY_INVALID");
        }

        return normalized;
    }

    public static decimal NormalizeNoteQuantity(decimal quantity)
    {
        var normalized = Money.Round(quantity, QuantityScale);
        if (normalized <= 0m)
        {
            throw new DomainException("BILLING_NOTE_QUANTITY_INVALID");
        }

        return normalized;
    }

    public static decimal ProportionalCredit(
        decimal originalAmount,
        decimal originalQuantity,
        decimal creditQuantity)
    {
        if (originalQuantity <= 0m || creditQuantity <= 0m)
        {
            throw new DomainException("BILLING_CREDIT_QUANTITY_INVALID");
        }

        return Money.Round(originalAmount * creditQuantity / originalQuantity, MoneyScale);
    }

    public static void EnsureCreditDoesNotExceedRemaining(decimal requested, decimal remaining)
    {
        if (requested > remaining)
        {
            throw new DomainException("BILLING_CREDIT_EXCEEDS_INVOICE");
        }
    }
}
