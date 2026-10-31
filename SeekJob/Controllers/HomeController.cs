using Microsoft.AspNetCore.Mvc;
using SeekJob.Models;
using System.Diagnostics;

namespace SeekJob.Controllers
{
    public class HomeController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }

        public IActionResult Privacy()  
        {
            return View();
        }
        [HttpGet("about")]
        public IActionResult About() => View();

        [HttpGet("contact")]
        public IActionResult Contact() => View();

        [HttpGet("terms")]
        public IActionResult Terms() => View();

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
