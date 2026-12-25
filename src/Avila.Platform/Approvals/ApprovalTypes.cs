using Avila.SharedKernel;

namespace Avila.Platform.Approvals;

/// <summary>
/// Supported approval-rule types. Type keys are part of the rule identity and
/// are shared by the owning modules and the central Administration surface.
/// </summary>
public static class ApprovalTypes
{
    public const string SalesQuoteDiscount = "sales.quote.discount";
    public const string PurchasingPurchaseOrder = "purchasing.purchase_order";
    public const string InventoryAdjustment = "inventory.adjustment";

    private static readonly HashSet<string> SupportedSet =
        new(StringComparer.Ordinal)
        {
            SalesQuoteDiscount,
            PurchasingPurchaseOrder,
            InventoryAdjustment
        };

    public static IReadOnlyList<string> Supported { get; } =
    [
        SalesQuoteDiscount,
        PurchasingPurchaseOrder,
        InventoryAdjustment
    ];

    public static bool IsSupported(string? type)
        => TryNormalize(type) is not null;

    public static string Normalize(string? type)
        => TryNormalize(type)
           ?? throw new DomainException("APPROVAL_TYPE_INVALID");

    private static string? TryNormalize(string? type)
    {
        var normalized = type?.Trim().ToLowerInvariant();
        return normalized is not null && SupportedSet.Contains(normalized)
            ? normalized
            : null;
    }
}
