using Avila.Modules.Purchasing;
using Avila.SharedKernel;

namespace Avila.UnitTests;

public sealed class PurchasingMathTests
{
    [Fact]
    public void Purchase_line_conversion_and_base_cost_are_deterministic()
    {
        Assert.Equal(200.0000m, PurchasingMath.LineTotal(2m, 100m));
        Assert.Equal(24.000000m, PurchasingMath.BaseQuantity(2m, 12m));
        Assert.Equal(8.333333m, PurchasingMath.BaseUnitCost(200m, 24m));
        Assert.Equal("VES", PurchasingMath.NormalizeCurrency(" ves "));
    }

    [Fact]
    public void Invalid_quantity_factor_or_cost_is_rejected()
    {
        Assert.Throws<DomainException>(() => PurchasingMath.NormalizeQuantity(0m));
        Assert.Throws<DomainException>(() => PurchasingMath.BaseQuantity(1m, 0m));
        Assert.Throws<DomainException>(() => PurchasingMath.BaseUnitCost(10m, 0m));
        Assert.Throws<DomainException>(() => PurchasingMath.NormalizeCurrency("US1"));
        Assert.Throws<DomainException>(() => PurchasingMath.NormalizeCurrency("ABC"));
    }
}
