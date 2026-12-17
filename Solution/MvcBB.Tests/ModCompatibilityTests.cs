using MvcBB.API.Mods;
using MvcBB.ModKit;

namespace MvcBB.Tests;

public class ModCompatibilityTests
{
    private static readonly Version Kit = new(1, 4, 0, 0);
    private static readonly Version Host = new(1, 6, 3, 0);

    [Theory]
    [InlineData("1.3.0", null, null, true)]
    [InlineData("1.3.0", null, "1.6.3", true)]
    [InlineData("1.5.0", null, null, false)]      // ModKit too old
    [InlineData("1.3.0", "1.3.9", null, false)]   // ModKit above the mod's max
    [InlineData("1.3.0", null, "1.6.4", false)]   // host too old
    [InlineData("1.3.0", null, "", true)]
    public void BothRequirementsMustPass(string min, string? max, string? minHost, bool ok) =>
        Assert.Equal(ok, ModLoader.GetIncompatibility(min, max, minHost, Kit, Host) == null);

    [Fact]
    public void Message_SaysWhichRequirementFailed()
    {
        Assert.Contains("ModKit", ModLoader.GetIncompatibility("1.5.0", null, null, Kit, Host));
        Assert.Contains("MvcBB 1.7.0", ModLoader.GetIncompatibility("1.3.0", null, "1.7.0", Kit, Host));
    }

    [Fact]
    public void ModKitAndHostVersions_AreDifferentSources()
    {
        var host = typeof(ModInstallContext).Assembly.GetName().Version!;
        var kit = typeof(IApiMod).Assembly.GetName().Version!;
        Assert.True(host >= new Version(1, 6, 3));
        Assert.NotEqual(host, kit);
    }
}
