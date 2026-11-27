using System.Globalization;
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
/// Exercises the <c>InitialCreate</c> migration the way production uses it: the application applies it
/// while starting, against a database file that does not exist yet. Every test owns a throwaway
/// directory, so it can neither read another test's rows nor touch the development database. RIVA-4
/// replaces this per-test temp file with a shared migrated fixture.
/// </summary>
public sealed class InitialCreateMigrationTests
{
    [Fact]
    public async Task Startup_migrates_a_database_file_that_does_not_exist_yet()
    {
        using var database = new TemporaryDatabase();
        Assert.False(File.Exists(database.FilePath));

        await StartAndStopApplicationAsync(database.ConnectionString);

        Assert.True(File.Exists(database.FilePath));

        var applied = await database.ReadAppliedMigrationsAsync();
        Assert.EndsWith("_InitialCreate", Assert.Single(applied), StringComparison.Ordinal);

        var schema = await database.ReadSchemaAsync();
        Assert.Contains("Rooms", schema.Keys);
        Assert.Contains("Bookings", schema.Keys);
    }

    [Fact]
    public async Task Startup_seeds_exactly_the_three_rooms_with_stable_identities()
    {
        using var database = new TemporaryDatabase();

        await StartAndStopApplicationAsync(database.ConnectionString);

        Assert.Equal(new[] { "1:Room A", "2:Room B", "3:Room C" }, await database.ReadRoomLabelsAsync());
    }

    [Fact]
    public async Task Rooms_come_from_HasData_and_no_booking_is_seeded()
    {
        using var database = new TemporaryDatabase();
        await using var context = CreateContext(database.ConnectionString);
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
    public async Task Restarting_the_application_does_not_duplicate_rooms()
    {
        using var database = new TemporaryDatabase();

        await StartAndStopApplicationAsync(database.ConnectionString);
        await StartAndStopApplicationAsync(database.ConnectionString);

        Assert.Equal(new[] { "1:Room A", "2:Room B", "3:Room C" }, await database.ReadRoomLabelsAsync());
        Assert.Single(await database.ReadAppliedMigrationsAsync());
    }

    [Fact]
    public async Task Reapplying_migrations_does_not_duplicate_rooms()
    {
        using var database = new TemporaryDatabase();
        await StartAndStopApplicationAsync(database.ConnectionString);

        await using var context = CreateContext(database.ConnectionString);
        await context.Database.MigrateAsync();
        await context.Database.MigrateAsync();

        Assert.Equal(new[] { "1:Room A", "2:Room B", "3:Room C" }, await database.ReadRoomLabelsAsync());
        Assert.Single(await database.ReadAppliedMigrationsAsync());
    }

    [Fact]
    public async Task Startup_seeds_no_bookings()
    {
        using var database = new TemporaryDatabase();

        await StartAndStopApplicationAsync(database.ConnectionString);

        Assert.Equal(0L, await database.CountBookingsAsync());
    }

    [Fact]
    public async Task Generated_migration_script_contains_the_schema_constraints_and_indexes()
    {
        using var database = new TemporaryDatabase();
        await using var context = CreateContext(database.ConnectionString);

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
        using var database = new TemporaryDatabase();

        await StartAndStopApplicationAsync(database.ConnectionString);

        var schema = await database.ReadSchemaAsync();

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

    private static BookingDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<BookingDbContext>()
            .UseSqlite(connectionString)
            .Options;

        return new BookingDbContext(options);
    }

    private static WebApplicationFactory<Program> StartApplication(string connectionString)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    [$"ConnectionStrings:{DatabaseConfiguration.ConnectionStringName}"] = connectionString,
                })));
    }

    private static async Task StartAndStopApplicationAsync(string connectionString)
    {
        await using var application = StartApplication(connectionString);
        using var client = application.CreateClient();
    }

    /// <summary>A SQLite file in its own temporary directory, thrown away when the test ends.</summary>
    private sealed class TemporaryDatabase : IDisposable
    {
        private readonly string _directory;

        public TemporaryDatabase()
        {
            _directory = Path.Combine(Path.GetTempPath(), "riva-api-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            FilePath = Path.Combine(_directory, "bookings.db");
            ConnectionString = new SqliteConnectionStringBuilder
            {
                DataSource = FilePath,
                Pooling = false,
            }.ConnectionString;
        }

        public string FilePath { get; }

        public string ConnectionString { get; }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(_directory, recursive: true);
        }

        public async Task<List<string>> ReadAppliedMigrationsAsync()
        {
            await using var connection = await OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText =
                """SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId";""";

            var migrations = new List<string>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                migrations.Add(reader.GetString(0));
            }

            return migrations;
        }

        public async Task<List<string>> ReadRoomLabelsAsync()
        {
            await using var connection = await OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = """SELECT "Id", "Name" FROM "Rooms" ORDER BY "Id";""";

            var rooms = new List<string>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                rooms.Add($"{reader.GetInt32(0)}:{reader.GetString(1)}");
            }

            return rooms;
        }

        public async Task<long> CountBookingsAsync()
        {
            await using var connection = await OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = """SELECT COUNT(*) FROM "Bookings";""";

            return Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        }

        public async Task<Dictionary<string, string>> ReadSchemaAsync()
        {
            await using var connection = await OpenAsync();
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

        private async Task<SqliteConnection> OpenAsync()
        {
            var connection = new SqliteConnection(ConnectionString);
            await connection.OpenAsync();

            return connection;
        }
    }
}
