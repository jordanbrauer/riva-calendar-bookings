namespace Riva.Api.Data;

/// <summary>
/// Resolves the SQLite connection string from configuration, falling back to a local file that
/// <c>.gitignore</c> excludes through its <c>*.db</c> rule.
/// </summary>
public static class DatabaseConfiguration
{
    public const string ConnectionStringName = "Bookings";

    public const string DefaultConnectionString = "Data Source=riva.db";

    /// <summary>
    /// Configuration key that decides whether startup applies pending migrations. It exists so a test
    /// host can opt out of touching a database file; normal runs leave it unset and migrate.
    /// </summary>
    public const string ApplyMigrationsOnStartupKey = "Database:ApplyMigrationsOnStartup";

    public static string ResolveConnectionString(IConfiguration configuration)
    {
        var configured = configuration.GetConnectionString(ConnectionStringName);

        return string.IsNullOrWhiteSpace(configured) ? DefaultConnectionString : configured;
    }

    /// <summary>
    /// Whether the application should apply pending migrations while starting. Defaults to
    /// <see langword="true" /> so a fresh checkout runs against an empty database with no manual step.
    /// </summary>
    public static bool ApplyMigrationsOnStartup(IConfiguration configuration)
    {
        return !bool.TryParse(configuration[ApplyMigrationsOnStartupKey], out var configured) || configured;
    }
}
