using Society.TenantManagement.Domain.Tenants;
using Xunit;

namespace Society.TenantManagement.Tests.Directory;

public sealed class TenantDomainTests
{
    [Theory]
    [InlineData(TenantProvisioningStatus.Complete, TenantStatus.Active)]
    [InlineData(TenantProvisioningStatus.Pending, TenantStatus.Pending)]
    public void Reactivation_respects_provisioning_state(TenantProvisioningStatus provisioning, TenantStatus expected)
    {
        var tenant = Tenant.Restore(Guid.NewGuid(), TenantStatus.Disabled, provisioning, 1);
        tenant.SetDisabled(false);
        Assert.Equal(expected, tenant.Status);
    }

    [Fact]
    public void Retry_requires_failed_and_enabled_tenant()
    {
        var tenant = Tenant.Restore(Guid.NewGuid(), TenantStatus.Pending, TenantProvisioningStatus.Failed, 1);
        tenant.RetryProvisioning();
        Assert.Equal(TenantProvisioningStatus.Pending, tenant.Provisioning);
        Assert.Throws<TenantTransitionException>(tenant.RetryProvisioning);
        tenant.SetDisabled(true);
        Assert.Throws<TenantTransitionException>(() => tenant.SetDisabled(true));
    }
}
