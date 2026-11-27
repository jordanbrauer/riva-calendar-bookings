using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Riva.Api.Data;
using Xunit;

namespace Riva.Api.Tests.Data;

/// <summary>
/// Covers how the connection string is resolved. The value the shipped configuration points at is asserted
/// against the deployed <c>appsettings.json</c> rather than a running host: every host a test builds must
/// override the connection string, otherwise it would create and migrate the development database.
/// <see cref="RivaApiFixtureTests" /> covers that override reaching the application's <c>DbContext</c>.
/// </summary>
public sealed class DatabaseConfigurationTests
{
    [Fact]
    public void Shipped_configuration_points_at_the_gitignored_database_file()
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
            .Build();

        var connectionString = configuration.GetConnectionString(DatabaseConfiguration.ConnectionStringName);

        Assert.Equal(DatabaseConfiguration.DefaultConnectionString, connectionString);
        Assert.Equal(
            "riva.db",
            new SqliteConnectionStringBuilder(connectionString).DataSource);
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
    public void Missing_busy_timeout_falls_back_to_the_default()
    {
        var configuration = new ConfigurationBuilder().Build();

        Assert.Equal(
            DatabaseConfiguration.DefaultBusyTimeoutMilliseconds,
            DatabaseConfiguration.ResolveBusyTimeoutMilliseconds(configuration));
    }

    [Theory]
    [InlineData("2500", 2500)]
    [InlineData("0", 0)] // zero is SQLite's own default: no wait
    [InlineData("-1", DatabaseConfiguration.DefaultBusyTimeoutMilliseconds)]
    [InlineData("soon", DatabaseConfiguration.DefaultBusyTimeoutMilliseconds)]
    [InlineData("", DatabaseConfiguration.DefaultBusyTimeoutMilliseconds)]
    public void Busy_timeout_is_read_or_falls_back_to_the_default(string configured, int expected)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [DatabaseConfiguration.BusyTimeoutMillisecondsKey] = configured,
            })
            .Build();

        Assert.Equal(expected, DatabaseConfiguration.ResolveBusyTimeoutMilliseconds(configuration));
    }
}
