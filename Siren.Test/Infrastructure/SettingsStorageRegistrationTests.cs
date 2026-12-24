using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Mythetech.Framework.Infrastructure.Settings;
using NSubstitute;

namespace Siren.Test.Infrastructure;

public class SettingsStorageRegistrationTests
{
    [Fact]
    public void AppServices_Resolve_SettingsStorage()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        Program.ConfigureServices(services, configuration, Substitute.For<IHostEnvironment>());
        using var provider = services.BuildServiceProvider();

        var storage = provider.GetService<ISettingsStorage>();

        storage.Should().NotBeNull();
    }

    [Fact]
    public void McpServices_Resolve_SettingsStorage()
    {
        var services = new ServiceCollection();
        Program.ConfigureMcpServices(services);
        using var provider = services.BuildServiceProvider();

        var storage = provider.GetService<ISettingsStorage>();

        storage.Should().NotBeNull();
    }
}
