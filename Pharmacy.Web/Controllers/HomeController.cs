using Pharmacy.DAL.Enums;
using Microsoft.AspNetCore.Mvc;
using Pharmacy.Web.Models;
using System.Diagnostics;

namespace Pharmacy.Web.Controllers
{
    public class HomeController(Pharmacy.Web.Services.IPharmacyUiService service) : Controller
    {
        public IActionResult Index()
        {
            return View(service.State.Products.Where(p => p.IsActive).Take(4).ToList());
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
