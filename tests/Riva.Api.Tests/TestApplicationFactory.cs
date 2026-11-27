using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Riva.Api.Data;

namespace Riva.Api.Tests;

/// <summary>
/// Hosts the real application with startup migrations switched off, so running the test suite never
/// creates, migrates or seeds a database file. RIVA-4 replaces this seam with a per-class fixture that
/// runs against its own migrated temp-file database.
/// </summary>
public sealed class TestApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                [DatabaseConfiguration.ApplyMigrationsOnStartupKey] = "false",
            }));
    }
}
