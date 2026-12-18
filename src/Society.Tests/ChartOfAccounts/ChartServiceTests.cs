using Society.Application.ChartOfAccounts;
using Society.Application.Profiles;
using Society.Domain.ChartOfAccounts;
using Xunit;

namespace Society.Tests.ChartOfAccounts;

public sealed class ChartServiceTests
{
    private sealed class Access(bool? admin) : ITenantAccessVerifier
    {
        public Task<TenantPermission?> VerifyAsync(Guid tenantId, string authorization, CancellationToken ct) =>
            Task.FromResult(admin.HasValue ? new TenantPermission(admin.Value) : null);
    }
    private sealed class Store : IChartStore
    {
        public int Writes { get; private set; }
        public Task<ChartView> GetAsync(Guid tenant, CancellationToken ct) =>
            Task.FromResult(new ChartView([], [], [], [], []));
        public Task<(ChartResult Result, AccountView? Account)> SaveAsync(Guid tenant, Guid? id, AccountInput input, CancellationToken ct)
        { Writes++; return Task.FromResult<(ChartResult, AccountView?)>((ChartResult.Success, null)); }
        public Task<ChartResult> DeleteAsync(Guid tenant, Guid id, long version, CancellationToken ct)
        { Writes++; return Task.FromResult(ChartResult.Success); }
        public Task<ChartResult> SaveDefaultAsync(Guid tenant, string type, string role, Guid? id, CancellationToken ct)
        { Writes++; return Task.FromResult(ChartResult.Success); }
    }
    private static readonly AccountInput Valid = new("1211", "Bank two", "bank", "bank", true, true, 0);

    [Theory]
    [InlineData("1211", true)]
    [InlineData("BANK-2", true)]
    [InlineData("", false)]
    [InlineData("bad code", false)]
    [InlineData("123456789012345678901", false)]
    public void Codes_are_bounded(string code, bool valid) => Assert.Equal(valid, ChartPolicy.ValidCode(code));

    [Fact]
    public async Task Write_users_can_read_but_cannot_manage_chart()
    {
        var store = new Store(); var service = new ChartService(new Access(false), store, global::Society.Tests.TestUnitOfWork.Instance);
        var tenant = Guid.NewGuid();
        Assert.Equal(ChartResult.Success, (await service.GetAsync(tenant, "", default)).Result);
        Assert.Equal(ChartResult.Forbidden, (await service.SaveAsync(tenant, null, "", Valid, default)).Result);
        Assert.Equal(ChartResult.Forbidden, await service.DeleteAsync(tenant, Guid.NewGuid(), "", 1, default));
        Assert.Equal(ChartResult.Forbidden, await service.SaveDefaultAsync(tenant, "INCOME", "settlement", "", null, default));
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task Rejects_unauthorized_and_invalid_changes()
    {
        var store = new Store();
        Assert.Equal(ChartResult.Forbidden, (await new ChartService(new Access(null), store, global::Society.Tests.TestUnitOfWork.Instance).GetAsync(Guid.NewGuid(), "", default)).Result);
        var service = new ChartService(new Access(true), store, global::Society.Tests.TestUnitOfWork.Instance);
        Assert.Equal(ChartResult.Invalid, (await service.SaveAsync(Guid.NewGuid(), null, "", Valid with { IsActive = false }, default)).Result);
        Assert.Equal(ChartResult.Invalid, await service.SaveDefaultAsync(Guid.NewGuid(), "TRANSFER", "allocation", "", null, default));
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task Admin_can_save_a_valid_account_and_default()
    {
        var store = new Store(); var service = new ChartService(new Access(true), store, global::Society.Tests.TestUnitOfWork.Instance);
        Assert.Equal(ChartResult.Success, (await service.SaveAsync(Guid.NewGuid(), null, "", Valid, default)).Result);
        Assert.Equal(ChartResult.Success, await service.SaveDefaultAsync(Guid.NewGuid(), "income", "settlement", "", Guid.NewGuid(), default));
        Assert.Equal(2, store.Writes);
    }
}
