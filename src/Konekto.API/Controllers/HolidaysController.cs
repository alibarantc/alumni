using Konekto.Business.Interfaces;
using Konekto.Business.Services;
using Microsoft.AspNetCore.Mvc;

namespace Konekto.API.Controllers;

public sealed class HolidaysController(HolidayService holidays, ILogger<HolidaysController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int? year, CancellationToken ct)
    {
        int selected = year ?? DateTime.UtcNow.Year;
        if (selected < 2000 || selected > 2100) return BadRequest("Geçersiz yıl.");
        ViewBag.Year = selected;
        try { return View(await holidays.GetAsync(selected, ct)); }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Holiday provider unavailable: {ErrorType}", ex.GetType().Name);
            ViewBag.ProviderError = "Tatil servisine şu anda ulaşılamıyor. Daha sonra tekrar deneyin.";
            return View(Array.Empty<PublicHoliday>());
        }
    }
}

