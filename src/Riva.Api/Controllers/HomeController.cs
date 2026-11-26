using Microsoft.AspNetCore.Mvc;

namespace Riva.Api.Controllers;

public sealed class HomeController : Controller
{
    public IActionResult Index()
    {
        return View();
    }
}
