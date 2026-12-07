using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetClinic.Web.Models.Entities;

namespace VetClinic.Web.Controllers.Admin;

[Authorize(Roles = AppRoles.Admin)]
[Route("Admin/RestApiDemo")]
public sealed class RestApiDemoController : Controller
{
    [HttpGet("")]
    public IActionResult Index()
    {
        ViewData["Title"] = "REST API ve LINQ Gösterimi";
        return View();
    }
}
