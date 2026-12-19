using Avila.Modules.Billing;
using Avila.SharedKernel;

namespace Avila.UnitTests;

public sealed class FiscalBillingMathTests
{
    [Fact]
    public void Proportional_credit_and_remaining_protection_are_explicit()
    {
        Assert.Equal(50m, FiscalBillingMath.ProportionalCredit(100m, 2m, 1m));
        Assert.Equal(8m, FiscalBillingMath.ProportionalCredit(16m, 2m, 1m));
        Assert.Equal(1.234567m, FiscalBillingMath.NormalizeCreditQuantity(1.2345674m));
        FiscalBillingMath.EnsureCreditDoesNotExceedRemaining(1m, 1m);
        Assert.Throws<DomainException>(() => FiscalBillingMath.EnsureCreditDoesNotExceedRemaining(1.0001m, 1m));
        Assert.Throws<DomainException>(() => FiscalBillingMath.NormalizeCreditQuantity(0m));
        Assert.Throws<DomainException>(() => FiscalBillingMath.NormalizeNoteQuantity(-1m));
    }
}
