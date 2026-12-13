using Xunit;

namespace LoanDesk.Tests;

public class LoanPolicyTests
{
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void CanBorrow_RespectsLoanLimit(int activeLoans, bool expected)
    {
        Assert.Equal(expected, LoanPolicy.CanBorrow(activeLoans));
    }
}
