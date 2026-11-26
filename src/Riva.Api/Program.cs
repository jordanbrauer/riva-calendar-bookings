var builder = WebApplication.CreateBuilder(args);

// AddControllersWithViews also registers API controllers.
builder.Services.AddControllersWithViews();

var app = builder.Build();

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
