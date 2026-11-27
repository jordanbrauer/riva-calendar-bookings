namespace Riva.Api.Data;

/// <summary>
/// Resolves the SQLite connection string from configuration, falling back to a local file that
/// <c>.gitignore</c> excludes through its <c>*.db</c> rule.
/// </summary>
public static class DatabaseConfiguration
{
    public const string ConnectionStringName = "Bookings";

    public const string DefaultConnectionString = "Data Source=riva.db";

    public static string ResolveConnectionString(IConfiguration configuration)
    {
        var configured = configuration.GetConnectionString(ConnectionStringName);

        return string.IsNullOrWhiteSpace(configured) ? DefaultConnectionString : configured;
    }
}
