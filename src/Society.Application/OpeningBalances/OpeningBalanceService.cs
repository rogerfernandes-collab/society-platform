using Society.Application.AccountingSettings;
using Society.Application.ChartOfAccounts;
using Society.Application.Profiles;
using Society.Domain.AccountingSettings;
using Society.Domain.OpeningBalances;

namespace Society.Application.OpeningBalances;

public sealed record OpeningRequest(DateOnly FinancialYearStart, IReadOnlyList<OpeningLine>? Lines, bool ConfirmZeroBalances);
public sealed record OpeningJournal(Guid JournalId, DateOnly FinancialYearStart, DateTimeOffset PostedAt,
    IReadOnlyList<OpeningLine> Lines, bool ZeroBalances);
public sealed record OpeningView(DateOnly FinancialYearStart, int Precision, OpeningJournal? Journal);
public enum OpeningResult { Success, Forbidden, NotFound, Invalid, Conflict }

public interface IOpeningBalanceStore
{
    Task<OpeningJournal?> GetAsync(Guid tenant, DateOnly start, CancellationToken ct);
    Task<(OpeningResult Result, OpeningJournal? Journal)> PostAsync(Guid tenant, OpeningRequest input,
        DateOnly expectedStart, CancellationToken ct);
}

public sealed class OpeningBalanceService(ITenantAccessVerifier access, IAccountingSettingsStore settings,
    IChartStore chart, IOpeningBalanceStore store, TimeProvider clock, IUnitOfWork work)
{
    public async Task<(OpeningResult Result, OpeningView? View)> GetAsync(Guid tenant, string auth, CancellationToken ct)
    {
        if (await access.VerifyAsync(tenant, auth, ct) is null) return (OpeningResult.Forbidden, null);
        var config = await settings.GetAsync(tenant, ct);
        if (config is null) return (OpeningResult.NotFound, null);
        var start = Start(config);
        return (OpeningResult.Success, new(start, config.AmountDecimalPlaces, await store.GetAsync(tenant, start, ct)));
    }

    public async Task<(OpeningResult Result, OpeningJournal? Journal)> PostAsync(Guid tenant, string auth, OpeningRequest input, CancellationToken ct)
    {
        if (await access.VerifyAsync(tenant, auth, ct) is not { IsTenantAdmin: true }) return (OpeningResult.Forbidden, null);
        var config = await settings.GetAsync(tenant, ct);
        if (config is null) return (OpeningResult.NotFound, null);
        var start = Start(config);
        if (input.FinancialYearStart != start) return (OpeningResult.Conflict, null);
        if (input.Lines is null || !OpeningBalancePolicy.IsBalanced(input.Lines, config.AmountDecimalPlaces, input.ConfirmZeroBalances))
            return (OpeningResult.Invalid, null);
        // Initialize the tenant chart before the atomic posting transaction.
        return await work.ExecuteAsync(async token =>
        {
            await chart.GetAsync(tenant, token);
            return await store.PostAsync(tenant, input, start, token);
        }, result => result.Result == OpeningResult.Success, ct);
    }

    private DateOnly Start(TenantAccountingSettings s) => FinancialYear.StartContaining(
        FinancialYear.TodayInIndia(clock), s.FinancialYearStartMonth, s.FinancialYearStartDay);
}
