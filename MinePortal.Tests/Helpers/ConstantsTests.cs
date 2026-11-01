using MinePortal.Helpers;

namespace MinePortal.Tests.Helpers;

public sealed class ConstantsTests : IDisposable
{
    public ConstantsTests()
    {
        Environment.SetEnvironmentVariable(Constants.MsalClientIdEnvironmentVariable, null);
        Environment.SetEnvironmentVariable(Constants.MicrosoftClientIdEnvironmentVariable, null);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(Constants.MsalClientIdEnvironmentVariable, null);
        Environment.SetEnvironmentVariable(Constants.MicrosoftClientIdEnvironmentVariable, null);
    }

    [Fact]
    public void ResolveMicrosoftClientId_UsesProductionWhenEnvUnset()
    {
        Assert.Equal(Constants.ProductionMicrosoftClientId, Constants.ResolveMicrosoftClientId());
    }

    [Fact]
    public void ResolveMicrosoftClientId_PrefersMsalEnvOverride()
    {
        Environment.SetEnvironmentVariable(Constants.MsalClientIdEnvironmentVariable, "msal-override-client-id");
        Assert.Equal("msal-override-client-id", Constants.ResolveMicrosoftClientId());
    }

    [Fact]
    public void ResolveMicrosoftClientId_FallsBackToLegacyEnvOverride()
    {
        Environment.SetEnvironmentVariable(Constants.MicrosoftClientIdEnvironmentVariable, "legacy-override-client-id");
        Assert.Equal("legacy-override-client-id", Constants.ResolveMicrosoftClientId());
    }
}
