using System.Security.Claims;
using Konekto.DataAccess.Context;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Konekto.API.Controllers;

public record Stop(int Id, string Name, string Badge, int Xp, string Question, string[] Choices, int Answer, string Fact);
public record Team(int Id, string Name, string Icon);
public class ScoreRow {
    public int ClubId { get; set; }
    public decimal Points { get; set; }
    public decimal Players { get; set; }
}
public class EntryRow {
    public int ClubId { get; set; }
    public int Mission { get; set; }
    public int Points { get; set; }
}
public record LeaguePage(DateTime Monday, int Day, Team[] Teams, Stop[] Stops, int Club, HashSet<int> Done, int Points, List<ScoreRow> Scores, bool Student, int Selected);

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LeagueController(KonektoDbContext db) : Controller
{
    public static async Task Initialize(KonektoDbContext context)
    {
        const string schema = "CampusLeague (WeekKey int NOT NULL, PlayerId int NOT NULL, Mission int NOT NULL, ClubId int NOT NULL, Points int NOT NULL, PRIMARY KEY (WeekKey,PlayerId,Mission))";
        if (context.Database.IsSqlServer())
            await context.Database.ExecuteSqlRawAsync("IF OBJECT_ID('CampusLeague','U') IS NULL CREATE TABLE " + schema);
        else
            await context.Database.ExecuteSqlRawAsync("CREATE TABLE IF NOT EXISTS " + schema);
    }

    private static readonly Team[] Teams = {
        new(1,"İktisat Spor","basketball"), new(2,"YBS","laptop-code"), new(3,"İktisat","chart-line")
    };
    private static readonly Stop[] Route = {
        new(1,"Beyazıt Meydanı","İlk Adım",50,"İstanbul Üniversitesinin tarihî merkez yerleşkesi hangi semtte?",["Beyazıt","Bebek","Kadıköy"],0,"Beyazıt Meydanı, merkez yerleşkenin önündeki buluşma noktasıdır."),
        new(2,"Beyazıt Kulesi","Kule Gözcüsü",75,"Kuledeki gözcüler İstanbul’u hangi tehlikeye karşı izlerdi?",["Sel","Yangın","Deprem"],1,"Gözcüler dumanı fark edip yangının yerini bildirmek için şehri yüksekten izlerdi."),
        new(3,"Merkez Kütüphanesi","Kitap Kurdu",50,"Benim Adım Kırmızı romanını yazan İstanbul Üniversitesi mezunu kim?",["Haldun Taner","Mina Urgan","Orhan Pamuk"],2,"Gazetecilik eğitimi alan Orhan Pamuk, 2006 Nobel Edebiyat Ödülü’nü kazandı."),
        new(4,"Kampüs Bahçesi","Şifre Ustası",40,"Bahçedeki notu çöz. Kule, Orman, Nilüfer, Elma, Kitap, Taş ve Ot sözcüklerinin ilk harfleri ne yazıyor?",["KONEKTO","KONUKTO","KONTEKO"],0,"Yedi sözcüğün baş harfleri sırayla K, O, N, E, K, T ve O."),
        new(5,"İktisat Fakültesi","İktisat Tarihçisi",60,"İktisat Fakültesi hangi yıl kuruldu?",["1924","1936","1968"],1,"Fakültenin kuruluş tarihi 14 Aralık 1936’dır."),
        new(6,"Hukuk Fakültesi","Hukuk Meraklısı",60,"Osmanlı-Türk Anayasal Gelişmeleri kitabının yazarı olan hukuk mezunu kim?",["Kemal Karpat","Feza Gürsey","Bülent Tanör"],2,"Bülent Tanör bu eserinde Osmanlı ve Cumhuriyet dönemlerindeki anayasal değişimleri inceler.")
    };
    private static readonly (string Q,string[] A,int Correct,string Fact)[] Bonus = {
        ("DNA onarımı çalışmalarıyla Nobel alan mezunumuz kim?",["Aziz Sancar","Feza Gürsey","Fuat Sezgin"],0,"Aziz Sancar 2015 Nobel Kimya Ödülü’nü paylaştı."),
        ("NASA’da Güneş’in evrimini araştıran mezunumuz kim?",["Türkan Saylan","Dilhan Eryurt","Mina Urgan"],1,"Dilhan Eryurt matematik ve astronomi eğitimi aldı."),
        ("YBS’nin açılımı nedir?",["Yer Bilimleri Sistemi","Yeni Bilim Sanatı","Yönetim Bilişim Sistemleri"],2,"YBS, işletme ve teknolojiyi buluşturur."),
        ("Keşanlı Ali Destanı’nı kim yazdı?",["Haldun Taner","Yavuz Turgul","Murat Belge"],0,"Haldun Taner Alman Dili ve Edebiyatı mezunudur."),
        ("İÜ İktisat Kulübü hangi yıl kuruldu?",["1936","1992","2010"],1,"Kulüp, Ekonomi Zirvesi etkinliğiyle de tanınır."),
        ("Dostlar Tiyatrosunun kuruluşuna öncülük eden mezunumuz kim?",["Engin Hepileri","Fırat Tanış","Genco Erkal"],2,"Genco Erkal İstanbul Üniversitesinde psikoloji okudu."),
        ("Bülent Ortaçgil hangi alanda üniversite eğitimi aldı?",["Kimya","Gazetecilik","Tarih"],0,"Müzisyen Bülent Ortaçgil Kimya Fakültesinden mezun oldu.")
    };
    private static DateTime Today => DateTime.UtcNow.AddHours(3).Date;
    private static DateTime Start(DateTime date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
    private static int Key(DateTime date) => date.Year*10000+date.Month*100+date.Day;
    private static Stop[] Tasks(int day) {
        var b = Bonus[day];
        return Route.Append(new Stop(10+day,"Günün sorusu","Günlük Yıldız",25,b.Q,b.A,b.Correct,b.Fact)).ToArray();
    }
    private async Task<int> Player() {
        if (!User.IsInRole("Student") || !int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var id) || id<=0) return 0;
        return await db.Users.AnyAsync(u=>u.Id==id && u.IsActive && u.Role=="Student") ? id : 0;
    }
    private HashSet<int> Practice(int week) =>
        (Request.Cookies["Konekto.Practice."+week] ?? "").Split(',')
            .Select(v=>int.TryParse(v,out var n)?n:0).Where(n=>n is >=1 and <=6 or >=10 and <=16).ToHashSet();

    public async Task<IActionResult> Index(int stop=0)
    {
        var date=Today; var start=Start(date); var week=Key(start); var day=(date-start).Days;
        var id=await Player();
        var scores=await db.Database.SqlQuery<ScoreRow>($"SELECT ClubId, CAST(SUM(Points) AS DECIMAL(15,0)) AS Points, CAST(COUNT(DISTINCT PlayerId) AS DECIMAL(15,0)) AS Players FROM CampusLeague WHERE WeekKey={week} AND Mission>0 GROUP BY ClubId").ToListAsync();
        var rows=await db.Database.SqlQuery<EntryRow>($"SELECT ClubId,Mission,Points FROM CampusLeague WHERE WeekKey={week} AND PlayerId={id}").ToListAsync();
        var done=id==0?Practice(week):rows.Where(x=>x.Mission>0).Select(x=>x.Mission).ToHashSet();
        int points=id==0?Route.Where(x=>done.Contains(x.Id)).Sum(x=>x.Xp)+25*done.Count(x=>x>=10):rows.Sum(x=>x.Points);
        return View(new LeaguePage(start,day,Teams,Tasks(day),rows.FirstOrDefault(x=>x.Mission==0)?.ClubId??0,done,points,scores,id>0,stop));
    }
    private IActionResult Feedback(string message,int stop=0,bool won=false) {
        TempData["LeagueMessage"]=message;
        TempData["LeagueWon"]=won;
        return RedirectToAction("Index","League",new {stop}, "gorev");
    }
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Play(int week,int mission,int choice=-1,int team=0,bool practice=false)
    {
        var date=Today; var start=Start(date); var id=await Player();
        if(week!=Key(start) || practice!=(id==0)) return Feedback("Oturum veya hafta değişti. Lütfen yeniden seç.");
        if(mission==0) {
            if(id==0 || !Teams.Any(t=>t.Id==team)) return BadRequest();
            return await Save(week,id,0,team,0)?Feedback("Kulübün seçildi. İlk durağı haritadan seç."):Feedback("Bu hafta için kulübünü zaten seçtin.");
        }
        var task=Tasks((date-start).Days).FirstOrDefault(t=>t.Id==mission);
        if(task==null) return Feedback("Bu görev artık açık değil. Güncel görevleri incele.");
        if(choice!=task.Answer) return Feedback("Bu cevap doğru değil. Bir kez daha dene.",mission);
        if(id==0) {
            var done=Practice(week);
            if(!done.Add(mission)) return Feedback("Bu görevi zaten tamamladın.",mission);
            Response.Cookies.Append("Konekto.Practice."+week,string.Join(",",done),
                new CookieOptions { HttpOnly=true, Secure=Request.IsHttps || Request.Host.Host.EndsWith(".onrender.com"), SameSite=SameSiteMode.Lax, MaxAge=TimeSpan.FromDays(7), IsEssential=true });
        } else {
            var membership=await db.Database.SqlQuery<EntryRow>($"SELECT ClubId,Mission,Points FROM CampusLeague WHERE WeekKey={week} AND PlayerId={id} AND Mission=0").ToListAsync();
            if(membership.Count==0) return Feedback("Önce destekleyeceğin kulübü seç.");
            if(!await Save(week,id,mission,membership[0].ClubId,task.Xp)) return Feedback("Bu görev için puanını zaten aldın.",mission);
        }
        return Feedback($"+{task.Xp} XP · {task.Badge} rozetini kazandın!",mission,true);
    }
    private async Task<bool> Save(int week,int id,int mission,int club,int xp) {
        try {
            return await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO CampusLeague (WeekKey,PlayerId,Mission,ClubId,Points) VALUES ({week},{id},{mission},{club},{xp})")==1;
        } catch(MySqlConnector.MySqlException e) when(e.Number==1062) {return false;}
          catch(Microsoft.Data.SqlClient.SqlException e) when(e.Number is 2601 or 2627) {return false;}
    }
}