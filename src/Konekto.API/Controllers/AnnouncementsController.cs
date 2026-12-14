using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Konekto.Domain.Entities;
using Konekto.Domain.Interfaces;

namespace Konekto.API.Controllers;

public class AnnouncementsController : Controller
{
    private readonly IAnnouncementRepository _repository;

    public AnnouncementsController(IAnnouncementRepository repository)
    {
        _repository = repository;
    }

    // GET: /Announcements
    public async Task<IActionResult> Index(string? category)
    {
        var announcements = FacultyFeed.Merge(await _repository.GetAllAsync());

        if (!string.IsNullOrWhiteSpace(category) && category != "Tümü")
        {
            announcements = announcements.Where(a => a.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
        }

        ViewBag.SelectedCategory = category ?? "Tümü";
        return View(announcements);
    }

    // GET: /Announcements/Details/5
    public async Task<IActionResult> Details(int id)
    {
        var announcement = await _repository.GetByIdAsync(id);
        if (announcement == null)
            return NotFound();

        return View(announcement);
    }

    // GET: /Announcements/Create
    [Authorize(Roles = "Admin,Alumni")]
    [HttpGet]
    public IActionResult Create()
    {
        return View(new Announcement());
    }

    // POST: /Announcements/Create
    [Authorize(Roles = "Admin,Alumni")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Announcement announcement)
    {
        if (string.IsNullOrWhiteSpace(announcement.Title) || string.IsNullOrWhiteSpace(announcement.Content))
        {
            ModelState.AddModelError("", "Başlık ve içerik alanları zorunludur.");
            return View(announcement);
        }

        announcement.CreatedAt = DateTime.UtcNow;
        announcement.IsActive = true;
        if (string.IsNullOrWhiteSpace(announcement.Author))
            announcement.Author = User.Identity?.Name ?? "Yönetici";

        await _repository.AddAsync(announcement);
        return RedirectToAction(nameof(Index));
    }

    // GET: /Announcements/Delete/5
    [Authorize(Roles = "Admin,Alumni")]
    public async Task<IActionResult> Delete(int id)
    {
        var announcement = await _repository.GetByIdAsync(id);
        if (announcement == null)
            return NotFound();

        await _repository.DeleteAsync(id);
        return RedirectToAction(nameof(Index));
    }
}


internal static class FacultyFeed
{
    private static readonly (Announcement Item, string Url)[] Items =
    {
        (new Announcement { Id = -1, Title = "Sınavlar Başlıyor", Category = "Akademik", CreatedAt = new DateTime(2026, 12, 14), Content = "Güz dönemi finalleri için bölümünüzün sınav tarihlerini ve saatlerini fakültenin 2026–2027 final takviminden kontrol edin.", Author = "Konekto" }, "https://iktisat.istanbul.edu.tr/tr/content/sinav-takvimi/2026-2027-guz-donemi-final-sinav-takvimi"),
        (new Announcement { Id = -2, Title = "II. İktisat Öğrenci Sempozyumu için ek başvuru süresi", Category = "Etkinlik", CreatedAt = new DateTime(2026, 6, 24), Content = "Lisans öğrencilerinin bitirme projelerini sunduğu sempozyum için başvuru süresi 25 Haziran 2026’ya kadar uzatılmıştı.", Author = "İÜ İktisat" }, "https://iktisat.istanbul.edu.tr/tr/duyuru/ii-iktisat-ogrenci-sempozyumu-basvuru-suresi-uzatildi-57005A0037004F004F0053006B005A00790052004C0039007900700046006200610041004F003200370077003200"),
        (new Announcement { Id = -3, Title = "Kamu Görevlilerinin Etik Davranış İlkeleri", Category = "Genel", CreatedAt = new DateTime(2026, 5, 22), Content = "Kamu hizmetinde uyulması gereken etik ilkelerle ilgili bilgilendirme materyallerini inceleyin.", Author = "İÜ İktisat" }, "https://iktisat.istanbul.edu.tr/tr/duyuru/kamu-gorevlilerinin-etik-davranis-ilkeleri-510073005F004B0052004D0054004B00500054005F0039007900700046006200610041004F003200370077003200"),
        (new Announcement { Id = -4, Title = "İstanbul Üniversitesi Politikaları", Category = "Genel", CreatedAt = new DateTime(2026, 3, 23), Content = "Üniversitenin kurumsal politikalarına Kalite Koordinatörlüğü üzerinden ulaşabilirsiniz.", Author = "İÜ İktisat" }, "https://iktisat.istanbul.edu.tr/tr/duyuru/istanbul-universitesi-politikalari-48007A0043005A007600550052003300570052006A0039007900700046006200610041004F003200370077003200"),
        (new Announcement { Id = -5, Title = "Gastronomi ve Mutfak Sanatları araştırma görevlisi sonuçları", Category = "Kariyer", CreatedAt = new DateTime(2026, 2, 3), Content = "Fakülte, araştırma görevlisi kadrosu için nihai değerlendirme formunu ve başvuru işlemlerini yayımladı.", Author = "İÜ İktisat" }, "https://iktisat.istanbul.edu.tr/tr/duyuru/turizm-ve-gastronomi-yonetimi-programlari-bolumu-gastronomi-ve-mutfak-sanatlari-anabilim-dali-nihai-degerlendirme-sonuclari-440062004C006F00560063004E003800770050006A0039007900700046006200610041004F003200370077003200"),
    };

    public static string? Link(int id) => Items.FirstOrDefault(x => x.Item.Id == id).Url;
    public static IEnumerable<Announcement> Merge(IEnumerable<Announcement> local) =>
        Items.Select(x => x.Item).Concat(local);
}
