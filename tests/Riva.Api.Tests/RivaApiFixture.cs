using System.Globalization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Riva.Api.Data;
using Xunit;

namespace Riva.Api.Tests;

/// <summary>
/// Hosts the real application against a SQLite file that belongs to a single test class. The class owns
/// the file's directory, the application creates the schema by applying the production migrations while
/// starting, and every connection the fixture hands out points at that same file, so a test can assert on
/// exactly the rows its HTTP request persisted. Distinct test classes run in parallel by default, so a
/// file per class is what keeps their row counts from leaking into each other.
/// </summary>
public sealed class RivaApiFixture : IAsyncLifetime
{
    private readonly string _directory;
    private readonly WebApplicationFactory<Program> _application;

    public RivaApiFixture()
    {
        _directory = Path.Combine(Path.GetTempPath(), "riva-api-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        DatabasePath = Path.Combine(_directory, "bookings.db");

        // Pooling stays on: Microsoft.Data.Sqlite keeps pooled connections — and therefore the file and
        // its -wal/-shm sidecars — alive after the host shuts down, so disposal clears the pools before it
        // deletes anything. That is what makes the delete succeed where an open file cannot be removed;
        // disabling pooling here would hide the requirement instead of meeting it.
        ConnectionString = new SqliteConnectionStringBuilder { DataSource = DatabasePath }.ConnectionString;

        _application = CreateApplication(new Dictionary<string, string?>());
    }

    /// <summary>Absolute path of this fixture's database file.</summary>
    public string DatabasePath { get; }

    /// <summary>The connection string that points the application and every test at <see cref="DatabasePath"/>.</summary>
    public string ConnectionString { get; }

    /// <summary>The running application's container, the same one its requests resolve services from.</summary>
    public IServiceProvider Services => _application.Services;

    /// <summary>
    /// Hosts this fixture's database with extra configuration overrides, for a test that has to change a
    /// database setting rather than the file. The overrides win over the fixture's own values, and the
    /// caller owns the returned host: <see cref="CreateClient()" /> is the shared one this fixture disposes.
    /// </summary>
    public WebApplicationFactory<Program> CreateApplication(IReadOnlyDictionary<string, string?> settings)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                MergeSettings(settings))));
    }

    /// <summary>Reads the connection settings of a fresh connection to this fixture's file.</summary>
    public async Task<ConnectionSettings> ReadConnectionSettingsAsync()
    {
        await using var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync();

        return new ConnectionSettings(
            await ReadPragmaAsync(connection, "journal_mode"),
            Convert.ToInt64(await ReadPragmaAsync(connection, "foreign_keys"), CultureInfo.InvariantCulture));
    }

    public HttpClient CreateClient()
    {
        return _application.CreateClient();
    }

    /// <summary>A <see cref="BookingDbContext" /> over the fixture's file, for asserting on persisted rows.</summary>
    public BookingDbContext CreateDbContext()
    {
        return new BookingDbContext(
            new DbContextOptionsBuilder<BookingDbContext>().UseSqlite(ConnectionString).Options);
    }

    /// <summary>
    /// Starts the application, which applies the production migrations to a file that does not exist yet,
    /// and refuses to run a class whose database is not in the mode the tests assume.
    /// </summary>
    public async Task InitializeAsync()
    {
        using var client = CreateClient();

        if (!File.Exists(DatabasePath))
        {
            throw new InvalidOperationException(
                $"Starting the application did not create its database at '{DatabasePath}'. Startup "
                + "migrations are the only thing that gives the tests a schema, so they must run.");
        }

        var settings = await ReadConnectionSettingsAsync();
        if (!string.Equals(settings.JournalMode, "wal", StringComparison.OrdinalIgnoreCase)
            || settings.ForeignKeys != 1)
        {
            throw new InvalidOperationException(
                $"The fixture database at '{DatabasePath}' is not usable: journal_mode is "
                + $"'{settings.JournalMode}' and foreign_keys is {settings.ForeignKeys}. The tests assume "
                + "write-ahead logging and enforced foreign keys.");
        }
    }

    public async Task DisposeAsync()
    {
        await _application.DisposeAsync();

        // Only this fixture's pool: ClearAllPools is process-wide, and the other test classes run in
        // parallel against their own files — closing their idle handles would checkpoint their WAL away
        // while their own tests are watching for it.
        using (var poolKey = new SqliteConnection(ConnectionString))
        {
            SqliteConnection.ClearPool(poolKey);
        }

        // The file and both sidecars are deleted explicitly; the directory removal below is not recursive,
        // so anything this loop missed fails the teardown instead of disappearing silently.
        foreach (var path in SidecarPaths())
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        if (Directory.Exists(_directory))
        {
            // Not recursive on purpose: anything still in here (a sidecar the deletion above missed)
            // fails loudly instead of being swept away, which would hide a file the fixture left locked.
            Directory.Delete(_directory);
        }
    }

    /// <summary>
    /// The configuration every host this fixture builds starts from — its own database file — with the
    /// caller's overrides layered on top.
    /// </summary>
    private Dictionary<string, string?> MergeSettings(IReadOnlyDictionary<string, string?> settings)
    {
        var values = new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{DatabaseConfiguration.ConnectionStringName}"] = ConnectionString,
        };

        foreach (var (key, value) in settings)
        {
            values[key] = value;
        }

        return values;
    }

    private IEnumerable<string> SidecarPaths()
    {
        yield return DatabasePath;

        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            yield return $"{DatabasePath}{suffix}";
        }
    }

    private static async Task<string> ReadPragmaAsync(SqliteConnection connection, string pragma)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA {pragma};";

        return Convert.ToString(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? string.Empty;
    }

    /// <summary>What <c>PRAGMA journal_mode</c> and <c>PRAGMA foreign_keys</c> report on a connection.</summary>
    public sealed record ConnectionSettings(string JournalMode, long ForeignKeys);
}
