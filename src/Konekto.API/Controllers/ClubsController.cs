using Microsoft.AspNetCore.Mvc;

namespace Konekto.API.Controllers;

public class ClubsController : Controller
{
    public IActionResult Index() => View();
}
