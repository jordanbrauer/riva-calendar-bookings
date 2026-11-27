using Microsoft.EntityFrameworkCore;
using Riva.Api.Data;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// AddControllersWithViews also registers API controllers.
builder.Services.AddControllersWithViews();

// The OpenAPI document is generated from the controllers at request time, so it describes the code that
// actually runs instead of a hand-written copy that drifts. No separate API explorer is needed: MVC
// controllers are the only source, and Microsoft.AspNetCore.OpenApi resolves their attributes and DTOs.
builder.Services.AddOpenApi();

// Every connection waits for SQLite's single writer instead of failing the statement that found the
// database locked. The value is per connection, so it is applied by an interceptor on open. journal_mode
// needs nothing here: EF Core creates and migrates the file in WAL, and the test fixture refuses to run
// unless it is (see RivaApiFixture.InitializeAsync).
builder.Services.AddDbContext<BookingDbContext>(options =>
    options
        .UseSqlite(DatabaseConfiguration.ResolveConnectionString(builder.Configuration))
        .AddInterceptors(new SqliteBusyTimeoutInterceptor(
            DatabaseConfiguration.ResolveBusyTimeoutMilliseconds(builder.Configuration))));

var app = builder.Build();

// Migrations are the schema source of truth, so startup applies them (and the room seed data they
// carry): a fresh checkout runs against an empty database with no manual step. Applying migrations
// while starting is a deliberate single-instance tradeoff — two instances could race.
using (var scope = app.Services.CreateScope())
{
    var database = scope.ServiceProvider.GetRequiredService<BookingDbContext>().Database;

    var pendingMigrationCount = database.GetPendingMigrations().Count();
    database.Migrate();
    app.Logger.LogInformation(
        "Applied {PendingMigrationCount} pending database migration(s).",
        pendingMigrationCount);
}

app.UseStaticFiles();

// Both the document and the reference are public on purpose: the API this assessment exposes has no
// authentication, so describing it reveals nothing a caller could not read from the endpoints themselves.
// A product with authenticated endpoints would map these inside an environment or authorization check.
app.MapOpenApi();
app.MapScalarApiReference();

app.MapControllers();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

// Integration tests host this app with WebApplicationFactory.
public partial class Program
{
}
