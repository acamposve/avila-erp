using System.Collections.Frozen;

namespace Avila.SharedKernel;

/// <summary>
/// Central ISO 4217 currency-code validation. The catalog is generated from the
/// official SIX Group List One and documented in
/// docs/architecture/currency-catalog.md. Currency membership is validated here;
/// no exchange rate or conversion is performed.
/// </summary>
public static class CurrencyCode
{
    private static readonly FrozenSet<string> Catalog =
        Iso4217CurrencyCodes.Codes.ToFrozenSet(StringComparer.Ordinal);

    public static string SourceName => Iso4217CurrencyCodes.SourceName;

    public static string SourceUrl => Iso4217CurrencyCodes.SourceUrl;

    public static string PublishedOn => Iso4217CurrencyCodes.PublishedOn;

    public static IReadOnlySet<string> SupportedCodes => Catalog;

    public static bool IsSupported(string? currency)
        => NormalizeOrNull(currency) is not null;

    /// <summary>
    /// Normalizes to the canonical uppercase ISO 4217 code and rejects codes that
    /// are absent from the catalog. The caller supplies its public error code so
    /// module-level API contracts remain stable.
    /// </summary>
    public static string Normalize(string? currency, string errorCode = "CURRENCY_INVALID")
    {
        var normalized = NormalizeOrNull(currency);
        if (normalized is null)
        {
            throw new DomainException(errorCode);
        }

        return normalized;
    }

    private static string? NormalizeOrNull(string? currency)
    {
        var normalized = currency?.Trim().ToUpperInvariant();
        return normalized is not null && Catalog.Contains(normalized)
            ? normalized
            : null;
    }
}
