using Microsoft.AspNetCore.Mvc;

namespace SeekJob.Controllers;

public class StatusController : Controller
{
    [HttpGet("status/{code:int}")]
    public IActionResult Index(int code)
    {
        ViewBag.Code = code;
        return View();
    }
}