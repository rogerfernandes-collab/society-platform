using Society.Domain.OpeningBalances;
using Xunit;

namespace Society.Tests.OpeningBalances;

public sealed class OpeningBalancePolicyTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();

    [Fact]
    public void Balanced_entries_follow_tenant_precision()
    {
        OpeningLine[] lines = [new(A, 100.125m, 0), new(B, 0, 100.125m)];
        Assert.True(OpeningBalancePolicy.IsBalanced(lines, 4, false));
        Assert.False(OpeningBalancePolicy.IsBalanced(lines, 2, false));
    }

    [Fact]
    public void Zero_setup_requires_explicit_confirmation()
    {
        Assert.False(OpeningBalancePolicy.IsBalanced([], 2, false));
        Assert.True(OpeningBalancePolicy.IsBalanced([], 2, true));
        Assert.False(OpeningBalancePolicy.IsBalanced([new(A, 1, 0), new(B, 0, 1)], 2, true));
    }

    [Fact]
    public void Rejects_unbalanced_duplicate_and_invalid_lines()
    {
        Assert.False(OpeningBalancePolicy.IsBalanced([null!], 2, false));
        Assert.False(OpeningBalancePolicy.IsBalanced([new(A, 5, 0), new(B, 0, 4)], 2, false));
        Assert.False(OpeningBalancePolicy.IsBalanced([new(A, 5, 0), new(A, 0, 5)], 2, false));
        Assert.False(OpeningBalancePolicy.IsBalanced([new(A, 5, 5)], 2, false));
        Assert.False(OpeningBalancePolicy.IsBalanced([new(A, -1, 0), new(B, 0, 1)], 2, false));
        Assert.False(OpeningBalancePolicy.IsBalanced([new(Guid.Empty, 1, 0), new(B, 0, 1)], 2, false));
        Assert.False(OpeningBalancePolicy.IsBalanced([new(A, 100000000000000m, 0), new(B, 0, 100000000000000m)], 4, false));
    }
}
