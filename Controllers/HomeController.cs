using Microsoft.AspNetCore.Mvc;

namespace MailFlows.Controllers;

public class HomeController : Controller
{
    public IActionResult Index()
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Dashboard");
        return View();
    }

    [Route("/features")] public IActionResult Features() => View();
    [Route("/integrations")] public IActionResult Integrations() => View();
    [Route("/customers")] public IActionResult Customers() => View();
    [Route("/pricing")] public IActionResult Pricing() => View();
    [Route("/guides")] public IActionResult Guides() => View();
    [Route("/guides/{slug}")] public IActionResult Guide(string slug)
    {
        var g = MailFlows.Models.GuideLibrary.Find(slug);
        if (g == null) return NotFound();
        ViewBag.Guide = g;
        return View();
    }
    [Route("/docs")] public IActionResult Docs() => View();

    [Route("/{slug:regex(^(marketing-email|product-email|transactional-email|agents|workflows|deliverability|goals|email-editor|email-api|segmentation|signup-forms)$)}")]
    public IActionResult Product(string slug)
    {
        var p = MailFlows.Models.ProductPages.Find(slug);
        if (p == null) return NotFound();
        ViewBag.Page = p;
        return View();
    }
    [Route("/docs/{slug}")] public IActionResult Doc(string slug)
    {
        var d = MailFlows.Models.DocLibrary.Find(slug);
        if (d == null) return NotFound();
        ViewBag.Doc = d;
        return View();
    }

    public IActionResult Error() => View();
}
