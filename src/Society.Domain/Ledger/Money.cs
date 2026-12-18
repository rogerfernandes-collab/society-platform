namespace Society.Domain.Ledger;

public sealed class LedgerRuleException(string message) : Exception(message);

// V1 books use INR. Amounts are exact decimals, with no implicit rounding.
public sealed record Money
{
    public decimal Amount { get; }
    public string Currency => "INR";

    private Money(decimal amount) => Amount = amount;

    public static Money Create(decimal amount, int precision)
    {
        if (precision is not (2 or 4) || amount <= 0 || amount > 99999999999999.9999m
            || decimal.Round(amount, precision) != amount)
            throw new LedgerRuleException("Amount must be positive and fit the tenant's precision.");
        return new Money(amount);
    }
}
