using Avila.SharedKernel;

namespace Avila.Modules.Ledger;

public static class LedgerMath
{
    public const int MoneyScale = 4;

    public static decimal NormalizeAmount(decimal amount)
    {
        var normalized = Money.Round(amount, MoneyScale);
        if (normalized < 0m)
        {
            throw new DomainException("LEDGER_AMOUNT_INVALID");
        }

        return normalized;
    }

    public static (decimal Debit, decimal Credit) NormalizeLine(decimal debit, decimal credit)
    {
        var normalizedDebit = NormalizeAmount(debit);
        var normalizedCredit = NormalizeAmount(credit);
        if ((normalizedDebit == 0m && normalizedCredit == 0m)
            || (normalizedDebit > 0m && normalizedCredit > 0m))
        {
            throw new DomainException("LEDGER_LINE_SIDES_INVALID");
        }

        return (normalizedDebit, normalizedCredit);
    }

    public static void EnsureBalanced(decimal totalDebit, decimal totalCredit)
    {
        var debit = Money.Round(totalDebit, MoneyScale);
        var credit = Money.Round(totalCredit, MoneyScale);
        if (debit <= 0m || debit != credit)
        {
            throw new DomainException("LEDGER_ENTRY_UNBALANCED");
        }
    }

    public static string NormalizeCurrency(string? currency)
    {
        var normalized = currency?.Trim().ToUpperInvariant();
        if (normalized is null
            || normalized.Length != 3
            || normalized.Any(character => character is < 'A' or > 'Z'))
        {
            throw new DomainException("LEDGER_CURRENCY_INVALID");
        }

        return normalized;
    }
}
