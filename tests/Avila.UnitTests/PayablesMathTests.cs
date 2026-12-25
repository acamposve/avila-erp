using Avila.Modules.Purchasing;
using Avila.SharedKernel;

namespace Avila.UnitTests;

public sealed class PayablesMathTests
{
    [Fact]
    public void Payment_and_allocation_invariants_are_enforced()
    {
        PayablesMath.EnsurePaymentIsFullyAllocated(120m, 120m);
        PayablesMath.EnsureNotOverpaid(100m, 100m);
        Assert.Throws<DomainException>(() =>
            PayablesMath.EnsurePaymentIsFullyAllocated(120m, 119.9999m));
        Assert.Throws<DomainException>(() =>
            PayablesMath.EnsureNotOverpaid(100m, 100.0001m));
        Assert.Throws<DomainException>(() => PayablesMath.NormalizePaymentAmount(0m));
        Assert.Throws<DomainException>(() => PayablesMath.NormalizeAllocationAmount(-1m));
        Assert.Throws<DomainException>(() => PayablesMath.NormalizeSignedAmount(0m));
        Assert.Equal("VES", PayablesMath.NormalizeCurrency(" ves "));
        Assert.Throws<DomainException>(() => PayablesMath.NormalizeCurrency("ABC"));
    }

    [Fact]
    public void Status_and_aging_buckets_are_deterministic()
    {
        Assert.Equal("open", PayablesMath.StatusFor(100m, 100m));
        Assert.Equal("partial", PayablesMath.StatusFor(100m, 50m));
        Assert.Equal("settled", PayablesMath.StatusFor(100m, 0m));
        Assert.Equal("settled", PayablesMath.StatusFor(-30m, 0m));
        var document = new DateOnly(2026, 1, 1);
        var due = new DateOnly(2026, 2, 1);
        Assert.Equal("current", PayablesMath.AgingBucket(document, due, new DateOnly(2026, 2, 1)));
        Assert.Equal("1-30", PayablesMath.AgingBucket(document, due, new DateOnly(2026, 3, 3)));
        Assert.Equal("31-60", PayablesMath.AgingBucket(document, due, new DateOnly(2026, 4, 2)));
        Assert.Equal("61-90", PayablesMath.AgingBucket(document, due, new DateOnly(2026, 5, 1)));
        Assert.Equal("over90", PayablesMath.AgingBucket(document, due, new DateOnly(2026, 6, 1)));
    }
}
