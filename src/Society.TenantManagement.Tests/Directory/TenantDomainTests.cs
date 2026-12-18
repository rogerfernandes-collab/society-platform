using Society.TenantManagement.Domain.Tenants;
using Xunit;

namespace Society.TenantManagement.Tests.Directory;

public sealed class TenantDomainTests
{
    [Fact]
    public void Restore_InvalidIdentityOrState_RejectsAggregate()
    {
        Assert.Throws<TenantTransitionException>(() => Tenant.Restore(Guid.Empty, TenantStatus.Active, TenantProvisioningStatus.Complete, 1));
        Assert.Throws<TenantTransitionException>(() => Tenant.Restore(Guid.NewGuid(), (TenantStatus)99, TenantProvisioningStatus.Complete, 1));
        Assert.Throws<TenantTransitionException>(() => Tenant.Restore(Guid.NewGuid(), TenantStatus.Active, TenantProvisioningStatus.Complete, 0));
    }

    [Fact]
    public void SetDisabled_ActiveTenant_RequiresValidTransition()
    {
        var tenant = Tenant.Restore(Guid.NewGuid(), TenantStatus.Active, TenantProvisioningStatus.Complete, 1);
        Assert.Null(typeof(Tenant).GetProperty(nameof(Tenant.Status))!.GetSetMethod());
        Assert.Throws<TenantTransitionException>(() => tenant.SetDisabled(false));
        tenant.SetDisabled(true);
        Assert.Equal(TenantStatus.Disabled, tenant.Status);
        Assert.Throws<TenantTransitionException>(tenant.RetryProvisioning);
    }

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
