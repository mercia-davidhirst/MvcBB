using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MvcBB.App.Extensions;

namespace MvcBB.Tests;

public sealed class DataProtectionTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("mvcbb-keys-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static IConfiguration Configuration(string? keysPath = null) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [DataProtectionExtensions.KeysPathSetting] = keysPath })
            .Build();

    // One call is one run of the App.
    private (ServiceProvider Services, IDataProtector Protector) Start(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        Assert.Null(services.AddPersistentDataProtection(configuration, _root));
        var provider = services.BuildServiceProvider();
        return (provider, provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("cookie"));
    }

    [Fact]
    public void WhatOneRunProtects_TheNextRunCanRead()
    {
        var first = Start(Configuration());
        string protectedValue;
        using (first.Services)
        {
            protectedValue = first.Protector.Protect("signed in");
        }

        var second = Start(Configuration());
        using (second.Services)
        {
            Assert.Equal("signed in", second.Protector.Unprotect(protectedValue));
        }

        Assert.NotEmpty(Directory.GetFiles(Path.Combine(_root, "App_Data", "DataProtection-Keys"), "*.xml"));
    }

    [Theory]
    [InlineData("elsewhere")]
    [InlineData("  elsewhere  ")]
    public void KeysPath_MovesTheKeys(string setting)
    {
        var run = Start(Configuration(setting));
        using (run.Services)
        {
            run.Protector.Protect("signed in");
        }

        Assert.NotEmpty(Directory.GetFiles(Path.Combine(_root, "elsewhere"), "*.xml"));
        Assert.False(Directory.Exists(Path.Combine(_root, "App_Data")));
    }

    [Fact]
    public void AnUnusableFolder_WarnsAndLeavesTheDefaultsAlone()
    {
        // A file where the folder should be can't be written into.
        File.WriteAllText(Path.Combine(_root, "taken"), "");
        var services = new ServiceCollection();

        var warning = services.AddPersistentDataProtection(Configuration("taken"), _root);

        Assert.Contains(DataProtectionExtensions.KeysPathSetting, warning);
        Assert.Empty(services);
    }
}
