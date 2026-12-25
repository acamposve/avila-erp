using Avila.Modules.Sales;
using Avila.SharedKernel;

namespace Avila.UnitTests;

public sealed class SalesMathTests
{
    [Fact]
    public void Quantities_prices_discounts_and_currency_are_normalized()
    {
        Assert.Equal(2.123457m, SalesMath.NormalizeQuantity(2.1234567m));
        Assert.Equal(100.1235m, SalesMath.NormalizeUnitPrice(100.12345m));
        Assert.Equal(5m, SalesMath.NormalizeDiscount(5m));
        Assert.Equal("ves", SalesMath.NormalizeCurrency(" vEs ").ToLowerInvariant());
        Assert.Throws<DomainException>(() => SalesMath.NormalizeQuantity(0m));
        Assert.Throws<DomainException>(() => SalesMath.NormalizeUnitPrice(-0.01m));
        Assert.Throws<DomainException>(() => SalesMath.NormalizeDiscount(-1m));
        Assert.Throws<DomainException>(() => SalesMath.NormalizeCurrency("US"));
        Assert.Throws<DomainException>(() => SalesMath.NormalizeCurrency("ABC"));
    }

    [Fact]
    public void Credit_limit_is_checked_against_existing_exposure_and_new_order()
    {
        SalesMath.EnsureCreditLimit(0m, 232m, 232m);
        SalesMath.EnsureCreditLimit(120m, 112m, 232m);
        Assert.Throws<DomainException>(() => SalesMath.EnsureCreditLimit(120m, 112.0001m, 232m));
        Assert.Throws<DomainException>(() => SalesMath.NormalizeCreditLimit(-0.0001m));
    }
}
