namespace Society.Domain.AccountingSettings;

public sealed class AccountingSettingsException(string message) : Exception(message);

public sealed class TenantAccountingSettings
{
    public Guid TenantId { get; private set; }
    public int FinancialYearStartMonth { get; private set; }
    public int FinancialYearStartDay { get; private set; }
    public int AmountDecimalPlaces { get; private set; }
    public DateOnly? CommencedFinancialYearStart { get; private set; }
    public bool FinancialYearLocked { get; private set; }
    public long Version { get; private set; }

    private TenantAccountingSettings() { }

    public static TenantAccountingSettings Restore(Guid tenantId, int month, int day, int precision,
        DateOnly? commenced, bool locked, long version)
    {
        if (tenantId == Guid.Empty || !FinancialYear.IsValidStart(month, day) || !FinancialYear.IsValidPrecision(precision) || version < 1)
            throw new AccountingSettingsException("Invalid accounting settings.");
        return new TenantAccountingSettings { TenantId = tenantId, FinancialYearStartMonth = month,
            FinancialYearStartDay = day, AmountDecimalPlaces = precision, CommencedFinancialYearStart = commenced,
            FinancialYearLocked = locked, Version = version };
    }

    public TenantAccountingSettings Revise(int month, int day, int precision, DateOnly? commenced, bool lockYear)
    {
        if (!FinancialYear.CanChangeStart(this, month, day) || !FinancialYear.IsValidPrecision(precision))
            throw new AccountingSettingsException("Invalid or locked financial year settings.");
        return Restore(TenantId, month, day, precision, commenced, FinancialYearLocked || lockYear, checked(Version + 1));
    }
}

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
