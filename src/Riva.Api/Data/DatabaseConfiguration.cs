using System.Globalization;

namespace Riva.Api.Data;

/// <summary>
/// Resolves the SQLite connection string from configuration, falling back to a local file that
/// <c>.gitignore</c> excludes through its <c>*.db</c> rule, and the write-lock wait applied to every
/// connection.
/// </summary>
public static class DatabaseConfiguration
{
    public const string ConnectionStringName = "Bookings";

    public const string DefaultConnectionString = "Data Source=riva.db";

    /// <summary>Configuration key for <see cref="ResolveBusyTimeoutMilliseconds" />.</summary>
    public const string BusyTimeoutMillisecondsKey = "Database:BusyTimeoutMilliseconds";

    /// <summary>
    /// Five seconds is several orders of magnitude more than a booking request holds SQLite's write lock, so a
    /// queued request waits out the writer ahead of it inside SQLite instead of bouncing off the lock. It is
    /// the per-attempt wait, not the only bound on one: Microsoft.Data.Sqlite also retries a busy statement
    /// until the connection's command timeout.
    /// </summary>
    public const int DefaultBusyTimeoutMilliseconds = 5_000;

    public static string ResolveConnectionString(IConfiguration configuration)
    {
        var configured = configuration.GetConnectionString(ConnectionStringName);

        return string.IsNullOrWhiteSpace(configured) ? DefaultConnectionString : configured;
    }

    /// <summary>
    /// How long a connection waits for SQLite's single write lock before the statement fails. A missing or
    /// unusable value falls back to <see cref="DefaultBusyTimeoutMilliseconds" /> rather than disabling the
    /// wait: a typo in configuration must not turn contention into a failed request. Zero is honoured
    /// because it is SQLite's own default (no wait).
    /// </summary>
    public static int ResolveBusyTimeoutMilliseconds(IConfiguration configuration)
    {
        var configured = configuration[BusyTimeoutMillisecondsKey];

        return int.TryParse(configured, NumberStyles.Integer, CultureInfo.InvariantCulture, out var milliseconds)
            && milliseconds >= 0
            ? milliseconds
            : DefaultBusyTimeoutMilliseconds;
    }
}
