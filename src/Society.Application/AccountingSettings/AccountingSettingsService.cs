using Society.Application.Profiles;
using Society.Domain.AccountingSettings;

namespace Society.Application.AccountingSettings;

public sealed record AccountingSettingsUpdate(int FinancialYearStartMonth, int FinancialYearStartDay,
    int AmountDecimalPlaces, bool CommencedThisFinancialYear, bool LockFinancialYear, long Version);

public sealed record AccountingSettingsView(int FinancialYearStartMonth, int FinancialYearStartDay,
    int AmountDecimalPlaces, bool CommencedThisFinancialYear, bool FinancialYearLocked, long Version,
    DateOnly CurrentFinancialYearStart, DateOnly CurrentFinancialYearEnd, string Currency, string Basis);

public enum SettingsResult { Success, Forbidden, NotFound, Invalid, Locked, Conflict }

public interface IAccountingSettingsStore
{
    Task<TenantAccountingSettings?> GetAsync(Guid tenantId, CancellationToken ct);
    Task<bool> TrySaveAsync(TenantAccountingSettings settings, long expectedVersion, CancellationToken ct);
}

public sealed class AccountingSettingsService(ITenantAccessVerifier access, IAccountingSettingsStore store, TimeProvider clock)
{
    public async Task<(SettingsResult Result, AccountingSettingsView? Settings)> GetAsync(Guid tenantId, string authorization, CancellationToken ct)
    {
        if (await access.VerifyAsync(tenantId, authorization, ct) is null) return (SettingsResult.Forbidden, null);
        var settings = await store.GetAsync(tenantId, ct);
        return settings is null ? (SettingsResult.NotFound, null) : (SettingsResult.Success, View(settings));
    }

    public async Task<(SettingsResult Result, AccountingSettingsView? Settings)> SaveAsync(
        Guid tenantId, string authorization, AccountingSettingsUpdate input, CancellationToken ct)
    {
        if (await access.VerifyAsync(tenantId, authorization, ct) is not { IsTenantAdmin: true })
            return (SettingsResult.Forbidden, null);
        if (!FinancialYear.IsValidStart(input.FinancialYearStartMonth, input.FinancialYearStartDay) ||
            !FinancialYear.IsValidPrecision(input.AmountDecimalPlaces) || input.Version < 1)
            return (SettingsResult.Invalid, null);
        var current = await store.GetAsync(tenantId, ct);
        if (current is null) return (SettingsResult.NotFound, null);
        if (current.Version != input.Version) return (SettingsResult.Conflict, null);
        if (!FinancialYear.CanChangeStart(current, input.FinancialYearStartMonth, input.FinancialYearStartDay))
            return (SettingsResult.Locked, null);

        var today = FinancialYear.TodayInIndia(clock);
        var start = FinancialYear.StartContaining(today, input.FinancialYearStartMonth, input.FinancialYearStartDay);
        var updated = current with
        {
            FinancialYearStartMonth = input.FinancialYearStartMonth,
            FinancialYearStartDay = input.FinancialYearStartDay,
            AmountDecimalPlaces = input.AmountDecimalPlaces,
            CommencedFinancialYearStart = input.CommencedThisFinancialYear ? start :
                current.CommencedFinancialYearStart is { } previous && previous < start ? previous : null,
            FinancialYearLocked = current.FinancialYearLocked || input.LockFinancialYear,
            Version = current.Version + 1
        };
        if (!await store.TrySaveAsync(updated, input.Version, ct)) return (SettingsResult.Conflict, null);
        return (SettingsResult.Success, View(updated));
    }

    private AccountingSettingsView View(TenantAccountingSettings settings)
    {
        var start = FinancialYear.StartContaining(FinancialYear.TodayInIndia(clock), settings.FinancialYearStartMonth, settings.FinancialYearStartDay);
        return new(settings.FinancialYearStartMonth, settings.FinancialYearStartDay, settings.AmountDecimalPlaces,
            settings.CommencedFinancialYearStart == start, settings.FinancialYearLocked, settings.Version,
            start, FinancialYear.EndFrom(start), "INR", "cash");
    }
}
