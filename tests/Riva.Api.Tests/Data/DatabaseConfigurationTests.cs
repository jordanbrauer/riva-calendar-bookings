using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Riva.Api.Data;
using Xunit;

namespace Riva.Api.Tests.Data;

public sealed class DatabaseConfigurationTests
{
    [Fact]
    public async Task Default_configuration_comes_from_appsettings_and_points_at_the_gitignored_file()
    {
        await using var factory = new TestApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        // The shipped appsettings.json configures the value; the code fallback is only for a missing key.
        Assert.Equal(
            DatabaseConfiguration.DefaultConnectionString,
            configuration.GetConnectionString(DatabaseConfiguration.ConnectionStringName));

        var connectionString = Assert.IsType<string>(context.Database.GetConnectionString());
        var dataSource = new SqliteConnectionStringBuilder(connectionString).DataSource;

        Assert.Equal("riva.db", dataSource);
    }

    [Fact]
    public async Task Connection_string_override_from_configuration_is_used()
    {
        const string overrideConnectionString = "Data Source=/tmp/riva-override.db";

        await using var factory = new TestApplicationFactory()
            .WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [$"ConnectionStrings:{DatabaseConfiguration.ConnectionStringName}"] = overrideConnectionString,
                })));

        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BookingDbContext>();

        Assert.Equal(overrideConnectionString, context.Database.GetConnectionString());
    }

    [Fact]
    public void Missing_configuration_falls_back_to_the_default_database_file()
    {
        var configuration = new ConfigurationBuilder().Build();

        Assert.Equal(
            DatabaseConfiguration.DefaultConnectionString,
            DatabaseConfiguration.ResolveConnectionString(configuration));
    }

    [Fact]
    public void Blank_configuration_falls_back_to_the_default_database_file()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{DatabaseConfiguration.ConnectionStringName}"] = "   ",
            })
            .Build();

        Assert.Equal(
            DatabaseConfiguration.DefaultConnectionString,
            DatabaseConfiguration.ResolveConnectionString(configuration));
    }

    [Fact]
    public void Configured_value_wins_over_the_default()
    {
        const string configured = "Data Source=/tmp/configured.db";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{DatabaseConfiguration.ConnectionStringName}"] = configured,
            })
            .Build();

        Assert.Equal(configured, DatabaseConfiguration.ResolveConnectionString(configuration));
    }

    [Fact]
    public void Startup_migrations_are_enabled_when_configuration_says_nothing()
    {
        var configuration = new ConfigurationBuilder().Build();

        Assert.True(DatabaseConfiguration.ApplyMigrationsOnStartup(configuration));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void Startup_migrations_follow_configuration(string configured, bool expected)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [DatabaseConfiguration.ApplyMigrationsOnStartupKey] = configured,
            })
            .Build();

        Assert.Equal(expected, DatabaseConfiguration.ApplyMigrationsOnStartup(configuration));
    }
}
