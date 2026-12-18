namespace Society.TenantManagement.Domain.Tenants;

public enum TenantStatus : short { Pending = 1, Active = 2, Disabled = 3 }
public enum TenantProvisioningStatus : short { Pending = 1, Complete = 2, Failed = 3 }
public sealed class TenantTransitionException(string message) : Exception(message);

public sealed class Tenant
{
    public Guid Id { get; private set; }
    public TenantStatus Status { get; private set; }
    public TenantProvisioningStatus Provisioning { get; private set; }
    public uint Version { get; private set; }

    private Tenant() { }

    public static Tenant Restore(Guid id, TenantStatus status, TenantProvisioningStatus provisioning, uint version)
    {
        if (id == Guid.Empty || !Enum.IsDefined(status) || !Enum.IsDefined(provisioning) || version == 0)
            throw new TenantTransitionException("Invalid tenant state.");
        return new Tenant { Id = id, Status = status, Provisioning = provisioning, Version = version };
    }

    public void SetDisabled(bool disabled)
    {
        if (disabled && Status is TenantStatus.Pending or TenantStatus.Active)
            Status = TenantStatus.Disabled;
        else if (!disabled && Status == TenantStatus.Disabled)
            Status = Provisioning == TenantProvisioningStatus.Complete ? TenantStatus.Active : TenantStatus.Pending;
        else throw new TenantTransitionException("Tenant cannot transition to the requested status.");
    }

    public void RetryProvisioning()
    {
        if (Status == TenantStatus.Disabled || Provisioning != TenantProvisioningStatus.Failed)
            throw new TenantTransitionException("Tenant provisioning cannot be retried.");
        Provisioning = TenantProvisioningStatus.Pending;
    }
}
