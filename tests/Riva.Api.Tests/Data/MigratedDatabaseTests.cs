using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Riva.Api.Data;
using Riva.Api.Models;
using Xunit;

namespace Riva.Api.Tests.Data;

/// <summary>
/// Keeps the <c>InitialCreate</c> guarantees RIVA-3 landed, now asserted against the fixture's migrated
/// temp-file database instead of a per-test copy of it: the seed lives in the migration, re-applying it
/// never duplicates the rooms, and the migrated database — not just the model — carries the constraints
/// and indexes. Schema comparisons have to tolerate <c>__EFMigrationsLock</c>, which
/// <c>Database.Migrate()</c> creates at runtime even though no migration SQL declares it.
/// </summary>
public sealed class MigratedDatabaseTests : IClassFixture<RivaApiFixture>
{
    private readonly RivaApiFixture _database;

    public MigratedDatabaseTests(RivaApiFixture database)
    {
        _database = database;
    }

    [Fact]
    public async Task Rooms_come_from_HasData_and_no_booking_is_seeded()
    {
        await using var context = _database.CreateDbContext();
        var designTimeModel = context.GetService<IDesignTimeModel>().Model;

        // The seed lives in the model, which is where migrations read it from.
        var roomSeed = designTimeModel
            .FindEntityType(typeof(Room))!
            .GetSeedData()
            .Cast<IReadOnlyDictionary<string, object?>>()
            .Select(seed => $"{seed["Id"]}:{seed["Name"]}");
        Assert.Equal(new[] { "1:Room A", "2:Room B", "3:Room C" }, roomSeed);

        Assert.Empty(designTimeModel.FindEntityType(typeof(Booking))!.GetSeedData());
    }

    [Fact]
    public async Task Reapplying_migrations_does_not_duplicate_the_seeded_rooms()
    {
        await using var context = _database.CreateDbContext();

        await context.Database.MigrateAsync();
        await context.Database.MigrateAsync();

        var seeded = new[] { "Room A", "Room B", "Room C" };
        var rooms = await context.Rooms
            .Where(room => seeded.Contains(room.Name))
            .OrderBy(room => room.Id)
            .Select(room => room.Id + ":" + room.Name)
            .ToListAsync();

        // One row per seeded room (a duplicate would appear twice) with the identities HasData fixed.
        Assert.Equal(new[] { "1:Room A", "2:Room B", "3:Room C" }, rooms);
        Assert.Single(await context.Database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task Restarting_the_application_does_not_duplicate_the_seeded_rooms()
    {
        // A second host over the same file is what a restart — or a second instance — does.
        await using var restarted = CreateApplicationOver(_database.ConnectionString);
        using var client = restarted.CreateClient();

        await using var context = _database.CreateDbContext();
        Assert.Equal(
            new[] { "1:Room A", "2:Room B", "3:Room C" },
            await context.Rooms.OrderBy(room => room.Id).Select(room => room.Id + ":" + room.Name).ToListAsync());
        Assert.Single(await context.Database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task Generated_migration_script_contains_the_schema_constraints_and_indexes()
    {
        await using var context = _database.CreateDbContext();

        var script = context.Database.GetService<IMigrator>().GenerateScript();

        Assert.Contains(
            """CONSTRAINT "CK_Bookings_EndAt_After_StartAt" CHECK ("EndAt" > "StartAt")""",
            script,
            StringComparison.Ordinal);
        Assert.Contains("CK_Bookings_BookerName_NotBlank", script, StringComparison.Ordinal);
        Assert.Contains("char(9, 10, 11, 12, 13, 32, 133, 160, 5760", script, StringComparison.Ordinal);
        Assert.Contains("CK_Bookings_BookerName_MaxLength", script, StringComparison.Ordinal);
        Assert.Contains(
            """CONSTRAINT "FK_Bookings_Rooms_RoomId" FOREIGN KEY ("RoomId") REFERENCES "Rooms" ("Id") ON DELETE RESTRICT""",
            script,
            StringComparison.Ordinal);
        Assert.Contains(
            """CREATE UNIQUE INDEX "IX_Rooms_Name" ON "Rooms" ("Name")""",
            script,
            StringComparison.Ordinal);
        Assert.Contains(
            """CREATE UNIQUE INDEX "IX_Bookings_RoomId_StartAt_Active" ON "Bookings" ("RoomId", "StartAt") WHERE "CancelledAt" IS NULL""",
            script,
            StringComparison.Ordinal);

        // The seed is part of the generated SQL; the demo bookings that are not sample data are not.
        Assert.Contains("""INSERT INTO "Rooms" ("Id", "Name")""", script, StringComparison.Ordinal);
        Assert.Contains("'Room A'", script, StringComparison.Ordinal);
        Assert.Contains("'Room B'", script, StringComparison.Ordinal);
        Assert.Contains("'Room C'", script, StringComparison.Ordinal);
        Assert.DoesNotContain("INSERT INTO \"Bookings\"", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Migrated_database_declares_the_checks_and_the_partial_unique_index()
    {
        var schema = await ReadSchemaAsync();

        var bookings = Assert.Contains("Bookings", schema);
        Assert.Contains("CK_Bookings_EndAt_After_StartAt", bookings, StringComparison.Ordinal);
        Assert.Contains("""CHECK ("EndAt" > "StartAt")""", bookings, StringComparison.Ordinal);
        Assert.Contains("CK_Bookings_BookerName_NotBlank", bookings, StringComparison.Ordinal);
        Assert.Contains("CK_Bookings_BookerName_MaxLength", bookings, StringComparison.Ordinal);
        Assert.Contains("ON DELETE RESTRICT", bookings, StringComparison.Ordinal);

        Assert.Contains("UNIQUE INDEX", Assert.Contains("IX_Rooms_Name", schema), StringComparison.Ordinal);

        var activeBookingIndex = Assert.Contains("IX_Bookings_RoomId_StartAt_Active", schema);
        Assert.Contains("UNIQUE INDEX", activeBookingIndex, StringComparison.Ordinal);
        Assert.Contains("""WHERE "CancelledAt" IS NULL""", activeBookingIndex, StringComparison.Ordinal);
    }

    /// <summary>
    /// Another application over the given database file. It has to override the connection string the same
    /// way the fixture does, because the shipped configuration points at the development database.
    /// </summary>
    private static WebApplicationFactory<Program> CreateApplicationOver(string connectionString)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    [$"ConnectionStrings:{DatabaseConfiguration.ConnectionStringName}"] = connectionString,
                })));
    }

    private async Task<Dictionary<string, string>> ReadSchemaAsync()
    {
        await using var connection = new SqliteConnection(_database.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """SELECT "name", "sql" FROM sqlite_master WHERE "sql" IS NOT NULL;""";

        var schema = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            schema[reader.GetString(0)] = reader.GetString(1);
        }

        return schema;
    }
}
