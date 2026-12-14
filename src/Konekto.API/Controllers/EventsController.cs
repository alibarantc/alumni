using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using Konekto.DataAccess.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Konekto.API.Controllers;

public class EventForm {
    [Required(ErrorMessage="Etkinlik adını gir."),StringLength(120,ErrorMessage="En fazla 120 karakter kullan.")]
    public string Title {get;set;}="";
    [Required(ErrorMessage="Tarih ve saat seç.")]
    public string Starts {get;set;}="";
    [Required(ErrorMessage="Mekân veya çevrim içi platform belirt."),StringLength(180,ErrorMessage="En fazla 180 karakter kullan.")]
    public string Place {get;set;}="";
    [Required(ErrorMessage="Etkinliği kısaca tanıt."),StringLength(1200,ErrorMessage="En fazla 1200 karakter kullan.")]
    public string Details {get;set;}="";
    public string? Club {get;set;}
}
public class CampusEvent {
    public string EventKey {get;set;}="";
    public int OwnerId {get;set;}
    public string Title {get;set;}="";
    public string Starts {get;set;}="";
    public string Place {get;set;}="";
    public string Details {get;set;}="";
    public string Club {get;set;}="";
}
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public class EventsController(KonektoDbContext db,IWebHostEnvironment env):Controller {
    static string Now => DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-ddTHH:mm",System.Globalization.CultureInfo.InvariantCulture);
    int Viewer => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var id)?id:0;
    Dictionary<string,string> Clubs() => JsonSerializer.Deserialize<string[][]>(System.IO.File.ReadAllText(Path.Combine(env.WebRootPath,"club-list.json")))!
        .ToDictionary(x=>x[0],x=>x[1]+(x[2].Length>0?" · "+x[2]:""));
    public static async Task Initialize(KonektoDbContext db){
        const string schema="CampusEvents (EventKey varchar(36) NOT NULL PRIMARY KEY,OwnerId int NOT NULL,Title nvarchar(120) NOT NULL,Starts varchar(16) NOT NULL,Place nvarchar(180) NOT NULL,Details nvarchar(1200) NOT NULL,Club nvarchar(500) NOT NULL,HiddenFlag int NOT NULL DEFAULT 0)";
        if(db.Database.IsSqlServer()) await db.Database.ExecuteSqlRawAsync("IF OBJECT_ID('CampusEvents','U') IS NULL CREATE TABLE "+schema);
        else await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS "+schema);
    }
    public async Task<IActionResult> Index(){
        ViewBag.Viewer=Viewer;
        var items=await db.Database.SqlQuery<CampusEvent>($"SELECT EventKey,OwnerId,Title,Starts,Place,Details,Club FROM CampusEvents WHERE HiddenFlag=0 AND Starts>={Now} ORDER BY Starts").ToListAsync();
        return View(items);
    }
    [Authorize,HttpGet]
    public IActionResult Create(string? club=null){
        ViewBag.Clubs=Clubs();ViewBag.Now=Now;
        return View(new EventForm{Club=club});
    }
    [Authorize,HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(EventForm form){
        var id=Viewer;
        if(id<=0||!await db.Users.AnyAsync(u=>u.Id==id&&u.IsActive))return StatusCode(403);
        var clubs=Clubs();
        if(!string.IsNullOrEmpty(form.Club)&&!clubs.ContainsKey(form.Club))ModelState.AddModelError("Club","Listeden bir kulüp seç.");
        if(!DateTime.TryParseExact(form.Starts,"yyyy-MM-ddTHH:mm",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var time)||time<=DateTime.UtcNow.AddHours(3))
            ModelState.AddModelError("Starts","Gelecekte bir tarih ve saat seç.");
        if(!ModelState.IsValid){ViewBag.Clubs=clubs;ViewBag.Now=Now;return View(form);}
        string club=clubs.GetValueOrDefault(form.Club??"")??"";
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO CampusEvents (EventKey,OwnerId,Title,Starts,Place,Details,Club) VALUES ({Guid.NewGuid().ToString()},{id},{form.Title.Trim()},{form.Starts},{form.Place.Trim()},{form.Details.Trim()},{club})");
        TempData["EventNotice"]="Etkinliğin yayımlandı.";
        return RedirectToAction(nameof(Index));
    }
    [Authorize,HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(string key){
        var id=Viewer;
        var role=await db.Users.Where(u=>u.Id==id&&u.IsActive).Select(u=>u.Role).FirstOrDefaultAsync();
        if(role==null)return StatusCode(403);
        int admin=role=="Admin"?1:0;
        var changed=await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE CampusEvents SET HiddenFlag=1 WHERE EventKey={key} AND HiddenFlag=0 AND (OwnerId={id} OR {admin}=1)");
        if(changed==0)return NotFound();
        TempData["EventNotice"]="Etkinlik yayından kaldırıldı.";
        return RedirectToAction(nameof(Index));
    }
}