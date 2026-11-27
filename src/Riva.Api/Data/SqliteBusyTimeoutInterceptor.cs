using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Riva.Api.Data;

/// <summary>
/// Sets SQLite's write-lock wait on every connection the application opens. SQLite has one writer per
/// database, and Microsoft.Data.Sqlite opens every connection with <c>busy_timeout</c> at 0 — the
/// <c>Default Timeout</c> connection-string keyword maps to the command timeout instead — so SQLite reports
/// the lock to the statement at once rather than waiting for the writer ahead of it to commit. The driver
/// retries that statement until the command timeout, which turns the default into a poll loop punctuated by
/// short waits; giving SQLite the wait to perform itself is what this interceptor is for. The timeout is per
/// connection, and neither the connection string nor <c>SqliteDbContextOptionsBuilder</c> can set it, which is
/// why it is applied here, on <see cref="DbConnectionInterceptor.ConnectionOpened" />.
/// </summary>
/// <param name="busyTimeoutMilliseconds">
/// How long a statement waits for a lock before failing; 0 fails immediately, which is SQLite's default.
/// </param>
public sealed class SqliteBusyTimeoutInterceptor(int busyTimeoutMilliseconds) : DbConnectionInterceptor
{
    /// <inheritdoc />
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(connection);

        Apply(connection);
    }

    /// <inheritdoc />
    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);

        await ApplyAsync(connection, cancellationToken);
    }

    private void Apply(DbConnection connection)
    {
        using var command = CreateCommand(connection);
        command.ExecuteNonQuery();
    }

    private async Task ApplyAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// <c>PRAGMA</c> statements take no parameters, so the value is formatted from an integer rather than
    /// concatenated from configuration text. It is resolved once, when the connection is opened, and is
    /// idempotent, so reapplying it to a pooled connection that is reopened costs one statement.
    /// </summary>
    private DbCommand CreateCommand(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = string.Create(
            CultureInfo.InvariantCulture,
            $"PRAGMA busy_timeout = {busyTimeoutMilliseconds};");

        return command;
    }
}
