using Avila.SharedKernel;

namespace Avila.Modules.Inventory;

/// <summary>
/// Deterministic inventory valuation primitives. Quantities and unit costs use
/// 6 decimals; movement totals and inventory values use the ADR-010 money
/// scale of 4 decimals with half-away-from-zero rounding.
/// </summary>
public static class StockValuation
{
    public const int QuantityScale = 6;
    public const int UnitCostScale = 6;
    public const int AmountScale = 4;

    public static decimal NormalizeQuantity(decimal value)
    {
        var normalized = Money.Round(value, QuantityScale);
        if (normalized <= 0m)
        {
            throw new DomainException("INVENTORY_QUANTITY_INVALID");
        }

        return normalized;
    }

    public static decimal NormalizeUnitCost(decimal value)
    {
        if (value < 0m)
        {
            throw new DomainException("INVENTORY_COST_INVALID");
        }

        return Money.Round(value, UnitCostScale);
    }

    public static string NormalizeCurrency(string? currency)
    {
        var normalized = currency?.Trim().ToUpperInvariant();
        if (normalized is null
            || normalized.Length != 3
            || normalized.Any(character => character is < 'A' or > 'Z'))
        {
            throw new DomainException("INVENTORY_CURRENCY_INVALID");
        }

        return normalized;
    }

    /// <summary>
    /// Weighted average after a receipt. A zero or negative previous quantity
    /// is replaced by the incoming unit cost, as required by the inventory
    /// domain rules for negative-stock regularisation.
    /// </summary>
    public static decimal WeightedAverage(
        decimal existingQuantity,
        decimal existingAverageCost,
        decimal incomingQuantity,
        decimal incomingUnitCost)
    {
        var quantity = NormalizeQuantity(incomingQuantity);
        var unitCost = NormalizeUnitCost(incomingUnitCost);
        if (existingQuantity <= 0m || existingQuantity + quantity <= 0m)
        {
            return unitCost;
        }

        var newQuantity = existingQuantity + quantity;
        var newValue = (existingQuantity * existingAverageCost) + (quantity * unitCost);
        return Money.Round(newValue / newQuantity, UnitCostScale);
    }

    public static decimal MovementTotalCost(decimal signedQuantity, decimal unitCost)
        => Money.Round(signedQuantity * NormalizeUnitCost(unitCost), AmountScale);

    public static decimal InventoryValue(decimal quantity, decimal averageCost)
        => Money.Round(quantity * averageCost, AmountScale);
}
