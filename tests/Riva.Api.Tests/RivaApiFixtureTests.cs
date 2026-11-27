using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Riva.Api.Data;
using Riva.Api.Models;
using Xunit;

namespace Riva.Api.Tests;

/// <summary>
/// Pins the guarantees of <see cref="RivaApiFixture" /> itself: it creates a private migrated database,
/// points the application at it, refuses a database without WAL and foreign keys, and deletes the file
/// and its sidecars when it is disposed. Every test builds the fixtures it needs, so none of them depends
/// on data another test wrote.
/// </summary>
public sealed class RivaApiFixtureTests
{
    [Fact]
    public async Task Starting_a_fixture_creates_and_migrates_a_database_file_of_its_own()
    {
        await using var database = new RivaApiFixture();
        Assert.False(File.Exists(database.DatabasePath));

        await database.InitializeAsync();

        Assert.True(File.Exists(database.DatabasePath));

        await using var context = database.CreateDbContext();
        var applied = await context.Database.GetAppliedMigrationsAsync();
        Assert.EndsWith("_InitialCreate", Assert.Single(applied), StringComparison.Ordinal);

        var rooms = await context.Rooms.OrderBy(room => room.Id).Select(room => room.Id + ":" + room.Name).ToListAsync();
        Assert.Equal(new[] { "1:Room A", "2:Room B", "3:Room C" }, rooms);
        Assert.Equal(0, await context.Bookings.CountAsync());
    }

    [Fact]
    public async Task The_application_contexts_point_at_the_fixture_database()
    {
        await using var database = new RivaApiFixture();
        await database.InitializeAsync();

        using var scope = database.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        var connectionString = Assert.IsType<string>(context.Database.GetConnectionString());

        // The connection string override beats the shipped appsettings value, which is what keeps the
        // suite away from the development database.
        Assert.Equal(database.ConnectionString, connectionString);
        Assert.Equal(database.DatabasePath, new SqliteConnectionStringBuilder(connectionString).DataSource);
    }

    [Fact]
    public async Task Every_fixture_owns_a_distinct_database_file()
    {
        await using var first = new RivaApiFixture();
        await using var second = new RivaApiFixture();

        await first.InitializeAsync();
        await second.InitializeAsync();

        Assert.NotEqual(first.DatabasePath, second.DatabasePath);
        Assert.NotEqual(first.ConnectionString, second.ConnectionString);
        Assert.True(File.Exists(first.DatabasePath));
        Assert.True(File.Exists(second.DatabasePath));
    }

    [Fact]
    public async Task Disposing_a_fixture_deletes_the_database_file_and_its_sidecars()
    {
        var database = new RivaApiFixture();
        await database.InitializeAsync();

        // A write returns its connection to the pool, which is what leaves the -wal/-shm sidecars on
        // disk; disposal has to clear the pools before it can delete them.
        await using (var context = database.CreateDbContext())
        {
            context.Rooms.Add(new Room { Name = "Sidecar Probe" });
            await context.SaveChangesAsync();
        }

        Assert.True(File.Exists(database.DatabasePath));
        Assert.True(File.Exists($"{database.DatabasePath}-wal"));
        Assert.True(File.Exists($"{database.DatabasePath}-shm"));

        await database.DisposeAsync();

        Assert.False(File.Exists(database.DatabasePath));
        Assert.False(File.Exists($"{database.DatabasePath}-wal"));
        Assert.False(File.Exists($"{database.DatabasePath}-shm"));
    }

    [Fact]
    public async Task Fixture_connections_run_in_wal_mode_with_foreign_keys_enabled()
    {
        await using var database = new RivaApiFixture();
        await database.InitializeAsync();

        var settings = await database.ReadConnectionSettingsAsync();

        Assert.Equal("wal", settings.JournalMode);
        Assert.Equal(1L, settings.ForeignKeys);
    }
}
