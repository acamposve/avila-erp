using Avila.Modules.Billing;
using Avila.SharedKernel;

namespace Avila.UnitTests;

public sealed class TaxCalculationTests
{
    [Fact]
    public void Line_base_and_tax_use_explicit_decimal_scale_and_half_away_rounding()
    {
        Assert.Equal(30.0000m, TaxCalculationMath.CalculateLineBase(3m, 10m, 0m));
        Assert.Equal(290.0000m, TaxCalculationMath.CalculateLineBase(30m, 10m, 10m));
        Assert.Equal(0.5000m, TaxCalculationMath.CalculateLineBase(1.5m, 0.3333m, 0m));
        Assert.Equal(4.8000m, TaxCalculationMath.CalculateTaxAmount(30m, 0.16m, false));
        Assert.Equal(0m, TaxCalculationMath.CalculateTaxAmount(30m, 0m, true));
    }

    [Fact]
    public void Invalid_base_rate_or_exemption_combination_is_rejected()
    {
        Assert.Throws<DomainException>(() => TaxCalculationMath.CalculateLineBase(0m, 10m, 0m));
        Assert.Throws<DomainException>(() => TaxCalculationMath.CalculateLineBase(1m, 10m, 11m));
        Assert.Throws<DomainException>(() => TaxCalculationMath.CalculateTaxAmount(10m, -0.1m, false));
        Assert.Throws<DomainException>(() => TaxCalculationMath.CalculateTaxAmount(10m, 0.1m, true));
        Assert.Throws<DomainException>(() => TaxCalculationMath.NormalizeCurrency("US1"));
        Assert.Throws<DomainException>(() => TaxCalculationMath.NormalizeCurrency("ABC"));
    }
}
