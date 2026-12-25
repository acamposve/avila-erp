using Avila.SharedKernel;

namespace Avila.UnitTests;

public sealed class CurrencyCodeTests
{
    [Theory]
    [InlineData("VES", "VES")]
    [InlineData("usd", "USD")]
    [InlineData(" Eur ", "EUR")]
    [InlineData("VED", "VED")]
    public void Valid_iso_4217_codes_are_normalized(string input, string expected)
    {
        Assert.Equal(expected, CurrencyCode.Normalize(input));
        Assert.True(CurrencyCode.IsSupported(input));
    }

    [Theory]
    [InlineData("ABC")]
    [InlineData("ZZZ")]
    [InlineData("XXX")]
    [InlineData("XTS")]
    [InlineData("US1")]
    [InlineData("US")]
    [InlineData("")]
    [InlineData(null)]
    public void Unknown_or_non_operational_codes_are_rejected(string? input)
    {
        Assert.False(CurrencyCode.IsSupported(input));
        var exception = Assert.Throws<DomainException>(
            () => CurrencyCode.Normalize(input, "SAMPLE_CURRENCY_INVALID"));
        Assert.Equal("SAMPLE_CURRENCY_INVALID", exception.Message);
    }

    [Fact]
    public void Catalog_has_a_documented_iso_source()
    {
        Assert.Contains("ISO 4217", CurrencyCode.SourceName);
        Assert.StartsWith("https://", CurrencyCode.SourceUrl);
        Assert.False(string.IsNullOrWhiteSpace(CurrencyCode.PublishedOn));
        Assert.Contains("VES", CurrencyCode.SupportedCodes);
        Assert.Contains("USD", CurrencyCode.SupportedCodes);
        Assert.Contains("EUR", CurrencyCode.SupportedCodes);
        Assert.DoesNotContain("XXX", CurrencyCode.SupportedCodes);
        Assert.DoesNotContain("XTS", CurrencyCode.SupportedCodes);
    }
}
