using System.Text.Json.Serialization;

namespace Society.Domain.OpeningBalances;

public sealed record OpeningLine(Guid AccountId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Debit,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Credit);

public static class OpeningBalancePolicy
{
    public const decimal MaxAmount = 99999999999999.9999m;
    public static bool IsBalanced(IReadOnlyList<OpeningLine> lines, int precision, bool zeroConfirmed)
    {
        if (precision is not (2 or 4) || lines.Count > 1000) return false;
        if (lines.Count == 0) return zeroConfirmed;
        if (zeroConfirmed || lines.Any(l => l is null) || lines.Select(l => l.AccountId).Distinct().Count() != lines.Count) return false;
        decimal debit = 0, credit = 0;
        try
        {
            foreach (var line in lines)
            {
                if (line.AccountId == Guid.Empty || line.Debit < 0 || line.Credit < 0 ||
                    line.Debit > MaxAmount || line.Credit > MaxAmount ||
                    (line.Debit > 0) == (line.Credit > 0) ||
                    decimal.Round(line.Debit, precision) != line.Debit ||
                    decimal.Round(line.Credit, precision) != line.Credit) return false;
                debit = checked(debit + line.Debit); credit = checked(credit + line.Credit);
            }
        }
        catch (OverflowException) { return false; }
        return debit > 0 && debit == credit;
    }
}
