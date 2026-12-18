using Society.Application.AccountingSettings;
using Society.Application.Profiles;
using Society.Domain.AccountingSettings;
using Xunit;

namespace Society.Tests.AccountingSettings;

public sealed class AccountingSettingsTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly TimeProvider Clock = new FixedClock(new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero));
    private static readonly TenantAccountingSettings Initial = TenantAccountingSettings.Restore(Tenant, 4, 1, 2, null, false, 1);
    private static readonly AccountingSettingsUpdate Update = new(4, 1, 2, false, false, 1);

    [Theory]
    [InlineData("2026-03-31", 4, 1, "2025-04-01")]
    [InlineData("2026-04-01", 4, 1, "2026-04-01")]
    [InlineData("2026-12-31", 1, 1, "2026-01-01")]
    [InlineData("2026-01-01", 7, 15, "2025-07-15")]
    public void Finds_year_containing_date(string date, int month, int day, string expected)
    {
        Assert.Equal(DateOnly.Parse(expected), FinancialYear.StartContaining(DateOnly.Parse(date), month, day));
    }

    [Theory]
    [InlineData(2, 29)]
    [InlineData(4, 31)]
    [InlineData(0, 1)]
    [InlineData(13, 1)]
    [InlineData(1, 0)]
    public void Rejects_invalid_recurring_dates(int month, int day) => Assert.False(FinancialYear.IsValidStart(month, day));

    [Fact]
    public void India_date_rolls_over_before_utc()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 3, 31, 19, 0, 0, TimeSpan.Zero));
        Assert.Equal(new DateOnly(2026, 4, 1), FinancialYear.TodayInIndia(clock));
        Assert.Equal(new DateOnly(2027, 3, 31), FinancialYear.EndFrom(new DateOnly(2026, 4, 1)));
    }

    [Fact]
    public async Task Read_requires_membership()
    {
        var store = new Store();
        var result = await new AccountingSettingsService(new Access(null), store, Clock, global::Society.Tests.TestUnitOfWork.Instance).GetAsync(Tenant, "token", default);
        Assert.Equal(SettingsResult.Forbidden, result.Result);
        Assert.Equal(0, store.Reads);
    }

    [Fact]
    public async Task Only_admin_can_save()
    {
        var store = new Store();
        var result = await new AccountingSettingsService(new Access(new(false)), store, Clock, global::Society.Tests.TestUnitOfWork.Instance).SaveAsync(Tenant, "token", Update, default);
        Assert.Equal(SettingsResult.Forbidden, result.Result);
        Assert.Equal(0, store.Reads);
    }

    [Theory]
    [InlineData(3, 1, 3)]
    [InlineData(2, 29, 2)]
    public async Task Invalid_values_do_not_save(int month, int day, int precision)
    {
        var store = new Store();
        var result = await new AccountingSettingsService(new Access(new(true)), store, Clock, global::Society.Tests.TestUnitOfWork.Instance)
            .SaveAsync(Tenant, "token", Update with { FinancialYearStartMonth = month, FinancialYearStartDay = day, AmountDecimalPlaces = precision }, default);
        Assert.Equal(SettingsResult.Invalid, result.Result);
        Assert.Equal(0, store.Saves);
    }

    [Fact]
    public async Task Save_can_lock_and_marks_commencement_for_current_year()
    {
        var store = new Store();
        var result = await new AccountingSettingsService(new Access(new(true)), store, Clock, global::Society.Tests.TestUnitOfWork.Instance)
            .SaveAsync(Tenant, "token", Update with { AmountDecimalPlaces = 4, CommencedThisFinancialYear = true, LockFinancialYear = true }, default);
        Assert.Equal(SettingsResult.Success, result.Result);
        Assert.True(result.Settings!.FinancialYearLocked);
        Assert.True(result.Settings.CommencedThisFinancialYear);
        Assert.Equal(new DateOnly(2026, 4, 1), store.Current.CommencedFinancialYearStart);
        Assert.Equal(2, result.Settings.Version);
        Assert.Equal(4, result.Settings.AmountDecimalPlaces);
    }

    [Fact]
    public async Task Locked_start_cannot_change_or_be_unlocked()
    {
        var store = new Store { Current = TenantAccountingSettings.Restore(Tenant, 4, 1, 2, null, true, 1) };
        var service = new AccountingSettingsService(new Access(new(true)), store, Clock, global::Society.Tests.TestUnitOfWork.Instance);
        Assert.Equal(SettingsResult.Locked, (await service.SaveAsync(Tenant, "token", Update with { FinancialYearStartMonth = 1 }, default)).Result);
        var result = await service.SaveAsync(Tenant, "token", Update with { AmountDecimalPlaces = 4 }, default);
        Assert.True(result.Settings!.FinancialYearLocked);
    }

    [Fact]
    public async Task Stale_or_racing_edits_conflict()
    {
        var store = new Store { Race = true };
        var service = new AccountingSettingsService(new Access(new(true)), store, Clock, global::Society.Tests.TestUnitOfWork.Instance);
        Assert.Equal(SettingsResult.Conflict, (await service.SaveAsync(Tenant, "token", Update with { Version = 2 }, default)).Result);
        Assert.Equal(SettingsResult.Conflict, (await service.SaveAsync(Tenant, "token", Update, default)).Result);
    }

    [Fact]
    public async Task Commencement_does_not_repeat_in_later_years()
    {
        var store = new Store { Current = TenantAccountingSettings.Restore(Tenant, 4, 1, 2, new DateOnly(2025, 4, 1), false, 1) };
        var result = await new AccountingSettingsService(new Access(new(false)), store, Clock, global::Society.Tests.TestUnitOfWork.Instance).GetAsync(Tenant, "token", default);
        Assert.False(result.Settings!.CommencedThisFinancialYear);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
    private sealed class Access(TenantPermission? permission) : ITenantAccessVerifier
    {
        public Task<TenantPermission?> VerifyAsync(Guid tenantId, string authorization, CancellationToken ct) => Task.FromResult(permission);
    }
    private sealed class Store : IAccountingSettingsStore
    {
        public TenantAccountingSettings Current { get; set; } = Initial;
        public bool Race { get; init; }
        public int Reads { get; private set; }
        public int Saves { get; private set; }
        public Task<TenantAccountingSettings?> GetAsync(Guid tenantId, CancellationToken ct)
        {
            Reads++;
            return Task.FromResult<TenantAccountingSettings?>(Current);
        }
        public Task<bool> TrySaveAsync(TenantAccountingSettings settings, long expectedVersion, CancellationToken ct)
        {
            Saves++;
            if (Race || Current.Version != expectedVersion) return Task.FromResult(false);
            Current = settings;
            return Task.FromResult(true);
        }
    }
}
