using Avila.Modules.Billing;
using Avila.SharedKernel;

namespace Avila.UnitTests;

public sealed class ReceivablesMathTests
{
    [Fact]
    public void Collection_and_allocation_invariants_are_enforced()
    {
        ReceivablesMath.EnsureCollectionIsFullyAllocated(120m, 120m);
        ReceivablesMath.EnsureNotOverpaid(100m, 100m);
        Assert.Throws<DomainException>(() => ReceivablesMath.EnsureCollectionIsFullyAllocated(120m, 119.9999m));
        Assert.Throws<DomainException>(() => ReceivablesMath.EnsureNotOverpaid(100m, 100.0001m));
        Assert.Throws<DomainException>(() => ReceivablesMath.NormalizeCollectionAmount(0m));
        Assert.Throws<DomainException>(() => ReceivablesMath.NormalizeAllocationAmount(-1m));
        Assert.Equal("VES", ReceivablesMath.NormalizeCurrency(" ves "));
        Assert.Throws<DomainException>(() => ReceivablesMath.NormalizeCurrency("ABC"));
    }

    [Fact]
    public void Status_and_aging_are_deterministic()
    {
        Assert.Equal("open", ReceivablesMath.StatusFor(100m, 100m));
        Assert.Equal("partial", ReceivablesMath.StatusFor(100m, 50m));
        Assert.Equal("settled", ReceivablesMath.StatusFor(100m, 0m));
        Assert.Equal("settled", ReceivablesMath.StatusFor(-30m, 0m));
        var document = new DateOnly(2026, 1, 1);
        var due = new DateOnly(2026, 2, 1);
        Assert.Equal("current", ReceivablesMath.AgingBucket(document, due, new DateOnly(2026, 2, 1)));
        Assert.Equal("1-30", ReceivablesMath.AgingBucket(document, due, new DateOnly(2026, 3, 3)));
        Assert.Equal("31-60", ReceivablesMath.AgingBucket(document, due, new DateOnly(2026, 4, 2)));
        Assert.Equal("61-90", ReceivablesMath.AgingBucket(document, due, new DateOnly(2026, 5, 1)));
        Assert.Equal("over90", ReceivablesMath.AgingBucket(document, due, new DateOnly(2026, 6, 1)));
    }
}
