namespace Society.Domain.AccountingSettings;

public sealed record TenantAccountingSettings(
    Guid TenantId, int FinancialYearStartMonth, int FinancialYearStartDay,
    int AmountDecimalPlaces, DateOnly? CommencedFinancialYearStart,
    bool FinancialYearLocked, long Version);

public static class FinancialYear
{
    // A recurring start must exist every year. February 29 is excluded.
    public static bool IsValidStart(int month, int day) =>
        month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(2001, month);

    public static DateOnly StartContaining(DateOnly date, int month, int day)
    {
        if (!IsValidStart(month, day)) throw new ArgumentOutOfRangeException(nameof(day));
        var start = new DateOnly(date.Year, month, day);
        return date < start ? start.AddYears(-1) : start;
    }

    public static DateOnly EndFrom(DateOnly start) => start.AddYears(1).AddDays(-1);
    public static DateOnly TodayInIndia(TimeProvider clock) =>
        DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromMinutes(330)).DateTime);

    public static bool CanChangeStart(TenantAccountingSettings settings, int month, int day) =>
        IsValidStart(month, day) && (!settings.FinancialYearLocked ||
            (settings.FinancialYearStartMonth == month && settings.FinancialYearStartDay == day));

    public static bool IsValidPrecision(int places) => places is 2 or 4;
}
