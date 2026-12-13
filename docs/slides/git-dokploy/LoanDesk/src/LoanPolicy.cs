namespace LoanDesk;

public static class LoanPolicy
{
    public static bool CanBorrow(int activeLoans) => activeLoans < 3;
}
