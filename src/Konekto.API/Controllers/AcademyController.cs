using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Konekto.DataAccess.Context;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
namespace Konekto.API.Controllers;

public class AcademyEntry {
    public string EntryKey {get;set;}="";
    public int OwnerId {get;set;}
    public string SectionName {get;set;}="";
    public string Faculty {get;set;}="";
    public string Major {get;set;}="";
    public string Subject {get;set;}="";
    public string GradeLevel {get;set;}="";
    public string BodyText {get;set;}="";
    public string ResourceUrl {get;set;}="";
    public int Difficulty {get;set;}
    public int Workload {get;set;}
    public int Benefit {get;set;}
    public string Published {get;set;}="";
}
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public class AcademyController(KonektoDbContext db):Controller {
    public sealed record Curriculum(string Id,string Faculty,string Major,string Slug,string[][] Courses);
    static readonly Lazy<Curriculum[]> Catalog=new(()=>Directory.GetFiles(Path.Combine(Directory.GetCurrentDirectory(),"wwwroot","ebs2026"),"part*.json")
        .SelectMany(path=>System.Text.Json.JsonSerializer.Deserialize<Curriculum[]>(System.IO.File.ReadAllText(path))!)
        .OrderBy(x=>x.Major,StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"),true)).ToArray());
    static string ShortLabel(string text,string id,int limit)=>text.Length<=limit?text:text[..(limit-id.Length-4)]+"… #"+id;
    int Viewer=>int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var id)?id:0;
    public static async Task Initialize(KonektoDbContext db){
        const string schema="AcademyEntries (EntryKey varchar(64) NOT NULL PRIMARY KEY, OwnerId int NOT NULL, SectionName varchar(12) NOT NULL, Faculty nvarchar(100) NOT NULL, Major nvarchar(100) NOT NULL, Subject nvarchar(140) NOT NULL, GradeLevel nvarchar(30) NOT NULL, BodyText nvarchar(3000) NOT NULL, ResourceUrl nvarchar(700) NOT NULL, Difficulty int NOT NULL, Workload int NOT NULL, Benefit int NOT NULL, Published varchar(19) NOT NULL)";
        if(db.Database.IsSqlServer())await db.Database.ExecuteSqlRawAsync("IF OBJECT_ID('AcademyEntries','U') IS NULL CREATE TABLE "+schema);
        else await db.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS "+schema);
    }
    static string Clean(string? v)=>string.Join(" ",(v??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
    static bool ValidLink(string v)=>Uri.TryCreate(v,UriKind.Absolute,out var u)&&u.Scheme=="https"&&u.Host.Length>0&&u.UserInfo.Length==0&&!v.Contains('\\');
    public async Task<IActionResult> Index(string tab="notes",string? programId=null){
        if(tab is not ("notes" or "calendar" or "reviews" or "projects"))return NotFound();
        ViewBag.Tab=tab;ViewBag.Viewer=Viewer;
        if(tab=="reviews"){
            ViewBag.Programs=Catalog.Value;
            ViewBag.CurrentProgram=Catalog.Value.FirstOrDefault(x=>x.Id==programId);
        }
        var entries=tab=="calendar"?new List<AcademyEntry>():await db.Database.SqlQuery<AcademyEntry>($"SELECT * FROM AcademyEntries WHERE SectionName={tab} ORDER BY Published DESC").ToListAsync();
        return View(entries);
    }
    [HttpPost,Authorize,ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(string tab,string? faculty,string? major,string? subject,string? grade,string? body,string? link,int difficulty=0,int workload=0,int benefit=0,string? programId=null){
        int id=Viewer;
        if(id<=0||!await db.Users.AnyAsync(u=>u.Id==id&&u.IsActive))return StatusCode(403);
        if(tab is not ("notes" or "projects" or "reviews"))return BadRequest();
        var f=Clean(faculty);var m=Clean(major);var s=Clean(subject);var g=tab=="notes"?Clean(grade):"";
        var b=tab=="reviews"?"":body?.Trim()??"";var l=tab=="reviews"?"":link?.Trim()??"";
        IActionResult Error(string message){TempData["AcademyError"]=message;return RedirectToAction("Index",new {tab,programId});}
        if(tab=="reviews"){
            var program=Catalog.Value.FirstOrDefault(x=>x.Id==programId);
            if(program==null||!program.Courses.Any(x=>x[0]==s))return Error("Programdan geçerli bir ders seç.");
            f=program.Faculty;
            m=ShortLabel(program.Major,program.Id,100);
            s=ShortLabel(s,Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..10],140);
        }
        if(f.Length is 0 or >100||m.Length is 0 or >100||s.Length is 0 or >140||g.Length>30||(tab=="notes"&&g.Length==0)||b.Length>3000||l.Length>700)return Error("Alanları ve uzunluk sınırlarını kontrol et.");
        if((l!=""&&!ValidLink(l))||(tab=="projects"&&l==""))return Error("Geçerli bir https:// bağlantısı gir.");
        if(tab!="reviews"&&b.Length==0)return Error("Açıklama gerekli.");
        string key=Guid.NewGuid().ToString("N");
        if(tab=="reviews"){
            if(new[]{difficulty,workload,benefit}.Any(x=>x<1||x>5))return Error("Üç ölçütü de 1–5 arasında puanla.");
            var course=System.Text.Json.JsonSerializer.Serialize(new[]{f.ToUpperInvariant(),m.ToUpperInvariant(),s.ToUpperInvariant(),id.ToString()});
            key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(course)));
        }
        var stamp=DateTime.UtcNow.AddHours(3).ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
        try{
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO AcademyEntries (EntryKey,OwnerId,SectionName,Faculty,Major,Subject,GradeLevel,BodyText,ResourceUrl,Difficulty,Workload,Benefit,Published) VALUES ({key},{id},{tab},{f},{m},{s},{g},{b},{l},{difficulty},{workload},{benefit},{stamp})");
        } catch(MySqlConnector.MySqlException ex) when(ex.Number==1062){return Error("Bu dersi zaten puanladın. Yeni puan için önce kendi değerlendirmeni kaldır.");}
          catch(Microsoft.Data.SqlClient.SqlException ex) when(ex.Number is 2601 or 2627){return Error("Bu dersi zaten puanladın.");}
        TempData["AcademyOk"]="Paylaşımın kaydedildi.";
        return RedirectToAction("Index",new {tab,programId});
    }
    [HttpPost,Authorize,ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(string key,string tab){
        int id=Viewer;
        var role=await db.Users.Where(u=>u.Id==id&&u.IsActive).Select(u=>u.Role).FirstOrDefaultAsync();
        if(role==null)return StatusCode(403);
        int admin=role=="Admin"?1:0;
        if(await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM AcademyEntries WHERE EntryKey={key} AND SectionName={tab} AND (OwnerId={id} OR {admin}=1)")==0)return NotFound();
        return RedirectToAction("Index",new{tab});
    }
}