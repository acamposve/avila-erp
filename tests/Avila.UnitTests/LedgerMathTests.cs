using Avila.Modules.Ledger;
using Avila.SharedKernel;

namespace Avila.UnitTests;

public sealed class LedgerMathTests
{
    [Fact]
    public void Journal_lines_require_one_positive_side_and_balanced_totals()
    {
        Assert.Equal((100m, 0m), LedgerMath.NormalizeLine(100m, 0m));
        Assert.Equal((0m, 50m), LedgerMath.NormalizeLine(0m, 50m));
        LedgerMath.EnsureBalanced(150m, 150m);
        Assert.Throws<DomainException>(() => LedgerMath.NormalizeLine(100m, 100m));
        Assert.Throws<DomainException>(() => LedgerMath.NormalizeLine(0m, 0m));
        Assert.Throws<DomainException>(() => LedgerMath.EnsureBalanced(100m, 99.9999m));
        Assert.Throws<DomainException>(() => LedgerMath.NormalizeAmount(-0.01m));
    }

    [Fact]
    public void Currency_normalization_is_explicit()
    {
        Assert.Equal("VES", LedgerMath.NormalizeCurrency(" ves "));
        Assert.Throws<DomainException>(() => LedgerMath.NormalizeCurrency("US"));
        Assert.Throws<DomainException>(() => LedgerMath.NormalizeCurrency("ABC"));
    }
}
