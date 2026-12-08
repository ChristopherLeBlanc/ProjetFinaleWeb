using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProjetFinalWeb.Models;
using System.Diagnostics;

namespace ProjetFinalWeb.Controllers
{
    public class HomeController : Controller
    {
        public IActionResult Index()
        {
            return RedirectToAction("Index", "Films");
        }

        [AllowAnonymous]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        [HttpGet]
        public IActionResult AccesRefuse()
        {
            TempData["Erreur"] = "Vous n'avez pas le droit d'effectuer cette opération.";
            return RedirectToAction("Index", "Films");
        }
    }
}