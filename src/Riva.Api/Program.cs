using Microsoft.EntityFrameworkCore;
using Riva.Api.Data;

var builder = WebApplication.CreateBuilder(args);

// AddControllersWithViews also registers API controllers.
builder.Services.AddControllersWithViews();
builder.Services.AddDbContext<BookingDbContext>(options =>
    options.UseSqlite(DatabaseConfiguration.ResolveConnectionString(builder.Configuration)));

var app = builder.Build();

// Migrations are the schema source of truth, so startup applies them (and the room seed data they
// carry): a fresh checkout runs against an empty database with no manual step. Applying migrations
// while starting is a deliberate single-instance tradeoff — two instances could race — and
// Database:ApplyMigrationsOnStartup exists so a test host can opt out of touching a database file.
if (DatabaseConfiguration.ApplyMigrationsOnStartup(app.Configuration))
{
    using var scope = app.Services.CreateScope();
    var database = scope.ServiceProvider.GetRequiredService<BookingDbContext>().Database;

    var pendingMigrationCount = database.GetPendingMigrations().Count();
    database.Migrate();
    app.Logger.LogInformation(
        "Applied {PendingMigrationCount} pending database migration(s).",
        pendingMigrationCount);
}

app.UseStaticFiles();

app.MapControllers();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

// Integration tests host this app with WebApplicationFactory.
public partial class Program
{
}
