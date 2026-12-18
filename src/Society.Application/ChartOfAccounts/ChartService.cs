using Society.Application.Profiles;
using Society.Domain.ChartOfAccounts;

namespace Society.Application.ChartOfAccounts;

public sealed record AccountView(Guid AccountId, string Code, string Name, string AccountType,
    string Classification, string ReportGroup, bool IsPostable, bool IsActive, bool IsDeleted, bool IsSystemControlled, long Version, string NormalSide);
public sealed record AccountInput(string? Code, string? Name, string? Classification, string? ReportGroup,
    bool IsPostable, bool IsActive, long Version);
public sealed record ChartOption(string Code, string Name, string AccountType);
public sealed record TransactionDefault(string TransactionType, string Role, Guid AccountId);
public sealed record ChartView(IReadOnlyList<AccountView> Accounts, IReadOnlyList<ChartOption> Classifications,
    IReadOnlyList<ChartOption> ReportGroups, IReadOnlyList<string> TransactionTypes, IReadOnlyList<TransactionDefault> Defaults);
public enum ChartResult { Success, Forbidden, Invalid, NotFound, Conflict }

public interface IChartStore
{
    Task<ChartView> GetAsync(Guid tenant, CancellationToken ct);
    Task<(ChartResult Result, AccountView? Account)> SaveAsync(Guid tenant, Guid? accountId, AccountInput input, CancellationToken ct);
    Task<ChartResult> DeleteAsync(Guid tenant, Guid accountId, long version, CancellationToken ct);
    Task<ChartResult> SaveDefaultAsync(Guid tenant, string type, string role, Guid? accountId, CancellationToken ct);
}

public sealed class ChartService(ITenantAccessVerifier access, IChartStore store, IUnitOfWork work)
{
    public async Task<(ChartResult Result, ChartView? Chart)> GetAsync(Guid tenant, string auth, CancellationToken ct)
    {
        if (await access.VerifyAsync(tenant, auth, ct) is null) return (ChartResult.Forbidden, null);
        return (ChartResult.Success, await store.GetAsync(tenant, ct));
    }

    public async Task<(ChartResult Result, AccountView? Account)> SaveAsync(Guid tenant, Guid? id, string auth, AccountInput input, CancellationToken ct)
    {
        if (await access.VerifyAsync(tenant, auth, ct) is not { IsTenantAdmin: true }) return (ChartResult.Forbidden, null);
        var code = input.Code?.Trim().ToUpperInvariant();
        var name = input.Name?.Trim();
        if (!ChartPolicy.ValidCode(code) || !ChartPolicy.ValidName(name) || string.IsNullOrWhiteSpace(input.Classification)
            || string.IsNullOrWhiteSpace(input.ReportGroup) || (id.HasValue && input.Version < 1) || (!input.IsActive && input.IsPostable))
            return (ChartResult.Invalid, null);
        return await work.ExecuteAsync(token => store.SaveAsync(tenant, id, input with { Code = code, Name = name }, token), result => result.Result == ChartResult.Success, ct);
    }

    public async Task<ChartResult> DeleteAsync(Guid tenant, Guid id, string auth, long version, CancellationToken ct) =>
        await access.VerifyAsync(tenant, auth, ct) is not { IsTenantAdmin: true } ? ChartResult.Forbidden :
        version < 1 ? ChartResult.Invalid : await work.ExecuteAsync(token => store.DeleteAsync(tenant, id, version, token), result => result == ChartResult.Success, ct);

    public async Task<ChartResult> SaveDefaultAsync(Guid tenant, string type, string role, string auth, Guid? accountId, CancellationToken ct)
    {
        if (await access.VerifyAsync(tenant, auth, ct) is not { IsTenantAdmin: true }) return ChartResult.Forbidden;
        type = type.Trim().ToUpperInvariant(); role = role.Trim().ToLowerInvariant();
        if (type is not ("INCOME" or "EXPENSE" or "TRANSFER") || role is not ("settlement" or "allocation" or "destination")
            || (type == "TRANSFER" && role == "allocation") || (type != "TRANSFER" && role == "destination"))
            return ChartResult.Invalid;
        return await work.ExecuteAsync(token => store.SaveDefaultAsync(tenant, type, role, accountId, token), result => result == ChartResult.Success, ct);
    }
}
