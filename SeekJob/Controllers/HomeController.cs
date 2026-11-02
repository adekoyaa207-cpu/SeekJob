using Microsoft.AspNetCore.Mvc;
using SeekJob.Models;
using System.Diagnostics;

namespace SeekJob.Controllers
{
    public class HomeController : Controller
    {

        private int GetSeed()
        {
            if (Request.Cookies.TryGetValue("sj_seed", out var v) && int.TryParse(v, out var s) && s > 0)
                return s;

            s = Random.Shared.Next(1000, 9999);
            Response.Cookies.Append("sj_seed", s.ToString(), new CookieOptions
            {
                HttpOnly = true,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = Request.IsHttps
            });
            return s;
        }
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
