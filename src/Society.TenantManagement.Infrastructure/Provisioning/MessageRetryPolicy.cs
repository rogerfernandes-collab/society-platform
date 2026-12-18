namespace Society.TenantManagement.Infrastructure.Provisioning;

public static class MessageRetryPolicy
{
    public const int MaxAttempts = 5;

    public static TimeSpan DelayAfter(int attempt) =>
        TimeSpan.FromSeconds(Math.Min(300, 5 * Math.Pow(2, Math.Clamp(attempt - 1, 0, 6))));

    public static bool Exhausted(int attempt) => attempt >= MaxAttempts;

}
