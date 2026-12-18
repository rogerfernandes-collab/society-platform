using Society.Domain.AccountingSettings;
using Society.Domain.Profiles;
using Xunit;

namespace Society.Tests.Profiles;

public sealed class AggregateEncapsulationTests
{
    [Theory]
    [InlineData(typeof(TenantProfile))]
    [InlineData(typeof(TenantAccountingSettings))]
    public void Properties_PublicAccess_PreventExternalMutation(Type aggregate)
    {
        var properties = aggregate.GetProperties();
        Assert.NotEmpty(properties);
        Assert.All(properties, property => Assert.Null(property.GetSetMethod(nonPublic: false)));
    }

    [Fact]
    public void Revise_LockedYear_PreservesLockAndRejectsDateChanges()
    {
        var settings = TenantAccountingSettings.Restore(Guid.NewGuid(), 4, 1, 2, null, true, 3);

        var revised = settings.Revise(4, 1, 4, null, false);
        Assert.True(revised.FinancialYearLocked);
        Assert.Equal(4, revised.Version);
        Assert.Equal(2, settings.AmountDecimalPlaces);
        Assert.Throws<AccountingSettingsException>(() => settings.Revise(1, 1, 2, null, false));
        Assert.Throws<AccountingSettingsException>(() => settings.Revise(4, 1, 3, null, false));
    }

    [Fact]
    public void Update_ProfileCollections_AreReadOnlyAndValuesHaveEquality()
    {
        var registration = new ProfileRegistration("maharashtra-public-trust", "123", "Authority", new DateOnly(2025, 1, 1));
        var profile = TenantProfile.Update(Guid.NewGuid(), "Trust", "trust", [], [], [registration], 1);

        Assert.Equal(registration, new ProfileRegistration("maharashtra-public-trust", "123", "Authority", new DateOnly(2025, 1, 1)));
        var list = Assert.IsAssignableFrom<IList<ProfileRegistration>>(profile.Registrations);
        Assert.Throws<NotSupportedException>(() => list.Add(registration));
        Assert.Throws<ProfileValidationException>(() => TenantProfile.Update(Guid.Empty, "Trust", "trust", [], [], [registration], 1));
    }
}
