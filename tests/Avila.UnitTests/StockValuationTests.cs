using Avila.Modules.Inventory;
using Avila.SharedKernel;

namespace Avila.UnitTests;

public sealed class StockValuationTests
{
    [Fact]
    public void Weighted_average_matches_the_domain_golden_example()
    {
        var firstReceiptAverage = StockValuation.WeightedAverage(0m, 0m, 10m, 10m);
        var secondReceiptAverage = StockValuation.WeightedAverage(10m, firstReceiptAverage, 10m, 20m);

        Assert.Equal(10m, firstReceiptAverage);
        Assert.Equal(15m, secondReceiptAverage);
        Assert.Equal(300m, StockValuation.InventoryValue(20m, secondReceiptAverage));
        Assert.Equal(-75m, StockValuation.MovementTotalCost(-5m, secondReceiptAverage));
        Assert.Equal(225m, StockValuation.InventoryValue(15m, secondReceiptAverage));
    }

    [Fact]
    public void Receipt_after_zero_or_negative_quantity_uses_the_incoming_cost()
    {
        Assert.Equal(7.5m, StockValuation.WeightedAverage(0m, 99m, 4m, 7.5m));
        Assert.Equal(3m, StockValuation.WeightedAverage(-3m, 99m, 5m, 3m));
    }

    [Fact]
    public void Invalid_quantity_cost_and_currency_are_rejected()
    {
        Assert.Throws<DomainException>(() => StockValuation.NormalizeQuantity(0m));
        Assert.Throws<DomainException>(() => StockValuation.NormalizeQuantity(-1m));
        Assert.Throws<DomainException>(() => StockValuation.NormalizeUnitCost(-0.01m));
        Assert.Throws<DomainException>(() => StockValuation.NormalizeCurrency("US1"));
        Assert.Throws<DomainException>(() => StockValuation.NormalizeCurrency("USDX"));
        Assert.Throws<DomainException>(() => StockValuation.NormalizeCurrency("ABC"));
        Assert.Equal("VES", StockValuation.NormalizeCurrency(" ves "));
    }

    [Fact]
    public void Money_rounding_is_half_away_from_zero_and_explicitly_scaled()
    {
        Assert.Equal(1.0001m, StockValuation.MovementTotalCost(3m, 0.33335m));
        Assert.Equal(2.500000m, StockValuation.NormalizeQuantity(2.5m));
        Assert.Equal(15.123457m, StockValuation.WeightedAverage(0m, 0m, 1m, 15.1234567m));
    }

    [Fact]
    public void Uom_conversion_and_reorder_suggestion_are_deterministic()
    {
        Assert.Equal(24m, InventoryOperationsMath.ConvertQuantity(2m, 12m));
        Assert.Equal(0.166667m, InventoryOperationsMath.ConvertQuantity(2m, 12m, reverse: true));
        Assert.Equal(0m, InventoryOperationsMath.SuggestedReorderQuantity(10m, 5m, 20m));
        Assert.Equal(15m, InventoryOperationsMath.SuggestedReorderQuantity(5m, 10m, 20m));
        Assert.Throws<DomainException>(() =>
            InventoryOperationsMath.ConvertQuantity(1m, 0m));
        Assert.Throws<DomainException>(() =>
            InventoryOperationsMath.SuggestedReorderQuantity(1m, 5m, 4m));
    }
}
