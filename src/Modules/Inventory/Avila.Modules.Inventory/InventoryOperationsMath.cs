using Avila.SharedKernel;

namespace Avila.Modules.Inventory;

public static class InventoryOperationsMath
{
    public static decimal ConvertQuantity(decimal quantity, decimal factor, bool reverse = false)
    {
        if (quantity <= 0m || factor <= 0m)
        {
            throw new DomainException("INVENTORY_UOM_CONVERSION_INVALID");
        }

        var converted = reverse ? quantity / factor : quantity * factor;
        return Money.Round(converted, StockValuation.QuantityScale);
    }

    public static decimal SuggestedReorderQuantity(
        decimal onHand,
        decimal minimumQuantity,
        decimal maximumQuantity)
    {
        if (minimumQuantity < 0m
            || maximumQuantity < minimumQuantity
            || maximumQuantity < onHand)
        {
            throw new DomainException("INVENTORY_REORDER_LIMITS_INVALID");
        }

        return onHand >= minimumQuantity
            ? 0m
            : Money.Round(maximumQuantity - onHand, StockValuation.QuantityScale);
    }
}
