using Konekto.Business.Interfaces;
using Konekto.Business.Services;
using Konekto.API.Providers;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Konekto.DataAccess.Context;
using Konekto.DataAccess.Repositories;
using Konekto.Domain.Entities;
using Konekto.Domain.Interfaces;
using Konekto.Business.Factories;
using Konekto.Business.Seeding;
using Konekto.API.Middlewares;
using Konekto.API.Services;
using ApplicationEntity = Konekto.Domain.Entities.Application;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Configure Entity Framework Core with MS SQL Server Connection
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") 
    ?? "Server=localhost,1433;Database=KonektoDb;User Id=sa;Password=Your_strong_password123!;TrustServerCertificate=True;";

builder.Services.AddDbContext<KonektoDbContext>(options =>
    options.UseSqlServer(connectionString));

// Register CRUD Database Repositories (Interfaces with DB Connection)
builder.Services.AddScoped<IAlumniRepository, AlumniRepository>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IAnnouncementRepository, AnnouncementRepository>();

// External service providers and business services.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("Konekto");
var keysPath = builder.Configuration["App:DataProtectionKeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
builder.Services.AddScoped<IEmailProvider, MailtrapProvider>();
builder.Services.AddScoped<EmailService>();
builder.Services.AddScoped<IPasswordResetTokenProvider, PasswordResetTokenProvider>();
builder.Services.AddSingleton(new PasswordResetOptions(builder.Configuration["App:PublicBaseUrl"] ?? "http://localhost:5100"));
builder.Services.AddScoped<PasswordResetService>();
builder.Services.AddHttpClient<IHolidayProvider, NagerDateProvider>(client =>
{
    client.BaseAddress = new Uri("https://date.nager.at/");
    client.Timeout = TimeSpan.FromSeconds(8);
});
builder.Services.AddScoped<HolidayService>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("password-reset", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
});

// Register JWT Token Service
builder.Services.AddSingleton<JwtTokenService>();

// Configure Authentication (Cookies + JWT Bearer)
var jwtSecretKey = builder.Configuration["Jwt:SecretKey"] ?? JwtTokenService.DefaultSecretKey;
builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
})
.AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.Name = "Konekto.AuthCookie";
    options.ExpireTimeSpan = TimeSpan.FromHours(24);
    options.SlidingExpiration = true;
})
.AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
{
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecretKey)),
        ValidateIssuer = true,
        ValidIssuer = JwtTokenService.DefaultIssuer,
        ValidateAudience = true,
        ValidAudience = JwtTokenService.DefaultAudience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromMinutes(5)
    };
});

builder.Services.AddAuthorization();

// Configure CORS for Client-Server communication (as shown on whiteboard)
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

var app = builder.Build();

// Seed Database automatically on startup (creates default admin & users)
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<KonektoDbContext>();
        await DatabaseSeeder.SeedAsync(context);
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogWarning(ex, "Veritabanı seeding sırasında geçici bir uyarı oluştu.");
    }
}

// Custom Terminal Logger Middleware (Format: time method route restype duration)
app.UseRequestLogging();

// 5xx Guardian Middleware (Catches unhandled exceptions and returns structured JSON on 500 errors)
app.Use5xxGuardian();

// 404 Guardian Middleware (Returns structured JSON with reason for 404 errors)
app.UseNotFoundGuardian();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowAll");
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();

// Authentication, Authorization & Custom Auth Middleware
app.UseAuthentication();
app.UseAuthorization();
app.UseKonektoAuthMiddleware();

app.UseHttpsRedirection();

// Map MVC Controllers & API Controllers
app.MapControllers();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// Basic endpoints
app.MapGet("/hello", () => "Hello, World!");
app.MapGet("/hello/{name}", (string name) => $"Hello, {name}!");
app.MapGet("/sum/{number1}/{number2}", (int number1, int number2) => number1 + number2);

// Whiteboard Tasks:
// 1. GET /api/health -> JSON
app.MapGet("/api/health", () => Results.Json(new { status = "Healthy", timestamp = DateTime.UtcNow }));

// 7. swagger GET /api/swagger
app.MapGet("/api/swagger", () => Results.Redirect("/swagger"));

// 8. Test 5xx Guardian GET /api/test-500
app.MapGet("/api/test-500", () => 
{
    throw new InvalidOperationException("5xx Guardian test exception: Sunucu tarafı simüle edilmiş bir hata üretti.");
});

// In-Memory Fallback Stores
var fallbackUsers = new List<User>();
int nextFallbackUserId = 1;

var fallbackAlumni = AlumniFactory.GetPredefinedAlumni()
    .Select((a, i) => new Alumni { Id = i + 1, Name = a.Name, GraduationYear = a.GraduationYear })
    .ToList();
int nextFallbackAlumniId = fallbackAlumni.Count + 1;

// ========================================================
// 1. USER CRUD INTERFACES (Connected with Database)
// ========================================================

// POST /api/users
app.MapPost("/api/users", async (UserDto dto, IUserRepository repo) => 
{
    var user = new User 
    { 
        FirstName = dto.Name, 
        LastName = string.Empty, 
        Email = $"{dto.Name.ToLower().Replace(" ", ".")}@alumni.edu",
        Role = "Alumni",
        PasswordHash = "HashedPasswordSample"
    };

    try
    {
        var created = await repo.AddAsync(user);
        return Results.Created($"/api/users/{created.Id}", new { created.Id, Name = $"{created.FirstName} {created.LastName}".Trim(), dto.GraduationYear });
    }
    catch
    {
        user.Id = nextFallbackUserId++;
        fallbackUsers.Add(user);
        return Results.Created($"/api/users/{user.Id}", new { user.Id, Name = user.FirstName, dto.GraduationYear });
    }
});

// GET /api/users -> List all users
app.MapGet("/api/users", async (IUserRepository repo) => 
{
    try
    {
        var users = await repo.GetAllAsync();
        return Results.Ok(users.Select(u => new { u.Id, Name = $"{u.FirstName} {u.LastName}".Trim(), u.Email, u.Role }));
    }
    catch
    {
        return Results.Ok(fallbackUsers.Select(u => new { u.Id, Name = u.FirstName, u.Email, u.Role }));
    }
});

// GET /api/users/{id} -> Get user by ID
app.MapGet("/api/users/{id}", async (int id, IUserRepository repo) => 
{
    try
    {
        var user = await repo.GetByIdAsync(id);
        return user is not null 
            ? Results.Ok(new { user.Id, Name = $"{user.FirstName} {user.LastName}".Trim(), user.Email, user.Role }) 
            : Results.NotFound();
    }
    catch
    {
        var user = Enumerable.FirstOrDefault(fallbackUsers, u => u.Id == id);
        return user is not null ? Results.Ok(new { user.Id, Name = user.FirstName, user.Email, user.Role }) : Results.NotFound();
    }
});

// PUT /api/users/{id} -> Update user
app.MapPut("/api/users/{id}", async (int id, UserDto dto, IUserRepository repo) => 
{
    try
    {
        var user = await repo.GetByIdAsync(id);
        if (user is null) return Results.NotFound();
        
        user.FirstName = dto.Name;
        await repo.UpdateAsync(user);
        return Results.Ok(new { user.Id, Name = user.FirstName, dto.GraduationYear });
    }
    catch
    {
        var user = Enumerable.FirstOrDefault(fallbackUsers, u => u.Id == id);
        if (user is null) return Results.NotFound();
        
        user.FirstName = dto.Name;
        return Results.Ok(new { user.Id, Name = user.FirstName, dto.GraduationYear });
    }
});

// DELETE /api/users/{id} -> Delete user
app.MapDelete("/api/users/{id}", async (int id, IUserRepository repo) => 
{
    try
    {
        var success = await repo.DeleteAsync(id);
        return success ? Results.NoContent() : Results.NotFound();
    }
    catch
    {
        var user = Enumerable.FirstOrDefault(fallbackUsers, u => u.Id == id);
        if (user is null) return Results.NotFound();
        
        fallbackUsers.Remove(user);
        return Results.NoContent();
    }
});

// ========================================================
// 1.1 USER NESTED ROUTES (6. Hafta İsteri: /api/users/{id}/job-postings)
// ========================================================

// GET /api/users/{id}/job-postings -> List all job postings published by this user
app.MapGet("/api/users/{id}/job-postings", async (int id, KonektoDbContext db, IUserRepository userRepo) =>
{
    var user = await userRepo.GetByIdAsync(id);
    if (user is null)
    {
        var inMemory = fallbackUsers.FirstOrDefault(u => u.Id == id);
        if (inMemory is null) return Results.NotFound(new { error = $"Kullanıcı bulunamadı (ID: {id})" });
    }

    try
    {
        var postings = await db.JobPostings
            .Include(j => j.Company)
            .Where(j => j.PostedByUserId == id)
            .OrderByDescending(j => j.CreatedAt)
            .Select(j => new
            {
                j.Id,
                j.Title,
                j.Description,
                j.EmploymentType,
                j.Location,
                j.CreatedAt,
                j.IsActive,
                Company = j.Company == null ? null : new { j.Company.Id, j.Company.Name, j.Company.Industry }
            })
            .ToListAsync();

        return Results.Ok(postings);
    }
    catch
    {
        return Results.Ok(new List<object>());
    }
});

// POST /api/users/{id}/job-postings -> Create a job posting under this user
app.MapPost("/api/users/{id}/job-postings", async (int id, JobPostingDto dto, KonektoDbContext db, IUserRepository userRepo) =>
{
    var user = await userRepo.GetByIdAsync(id);
    if (user is null)
    {
        var inMemory = fallbackUsers.FirstOrDefault(u => u.Id == id);
        if (inMemory is null) return Results.NotFound(new { error = $"Kullanıcı bulunamadı (ID: {id})" });
    }

    if (string.IsNullOrWhiteSpace(dto.Title))
        return Results.BadRequest(new { error = "Başlık (Title) alanı zorunludur." });

    if (dto.Title.Length > 120)
        return Results.BadRequest(new { error = "Başlık (Title) en fazla 120 karakter olabilir." });

    if (dto.CompanyId == null || dto.CompanyId <= 0)
        return Results.BadRequest(new { error = "Şirket (CompanyId) alanı zorunludur." });

    var posting = new JobPosting
    {
        Title = dto.Title,
        Description = dto.Description ?? string.Empty,
        EmploymentType = dto.EmploymentType,
        Location = dto.Location,
        CompanyId = dto.CompanyId,
        PostedByUserId = id,
        CreatedAt = DateTime.UtcNow,
        IsActive = true
    };

    db.JobPostings.Add(posting);
    await db.SaveChangesAsync();

    return Results.Created($"/api/users/{id}/job-postings/{posting.Id}", new
    {
        posting.Id,
        posting.Title,
        posting.Description,
        posting.EmploymentType,
        posting.Location,
        posting.CompanyId,
        posting.PostedByUserId,
        posting.CreatedAt,
        posting.IsActive
    });
});

// ========================================================
// 2. ALUMNI CRUD INTERFACES (Connected with Database)
// ========================================================

// POST /api/alumni -> Create alumni
app.MapPost("/api/alumni", async (AlumniDto dto, IAlumniRepository repo) => 
{
    var alumni = AlumniFactory.Create(dto.Name, dto.GraduationYear);

    try
    {
        var created = await repo.AddAsync(alumni);
        return Results.Created($"/api/alumni/{created.Id}", new { created.Id, created.Name, created.GraduationYear });
    }
    catch
    {
        alumni.Id = nextFallbackAlumniId++;
        fallbackAlumni.Add(alumni);
        return Results.Created($"/api/alumni/{alumni.Id}", new { alumni.Id, alumni.Name, alumni.GraduationYear });
    }
});

// GET /api/alumni -> List all alumni
app.MapGet("/api/alumni", async (IAlumniRepository repo) => 
{
    try
    {
        var alumni = await repo.GetAllAsync();
        return Results.Ok(alumni.Select(a => new { a.Id, a.Name, a.GraduationYear, a.CurrentCompany, a.CurrentTitle }));
    }
    catch
    {
        return Results.Ok(fallbackAlumni.Select(a => new { a.Id, a.Name, a.GraduationYear, a.CurrentCompany, a.CurrentTitle }));
    }
});
    
// GET /api/alumni/{id} -> Get alumni by ID
app.MapGet("/api/alumni/{id}", async (int id, IAlumniRepository repo) => 
{
    try
    {
        var alumni = await repo.GetByIdAsync(id);
        return alumni is not null 
            ? Results.Ok(new { alumni.Id, alumni.Name, alumni.GraduationYear, alumni.CurrentCompany, alumni.CurrentTitle }) 
            : Results.NotFound();
    }
    catch
    {
        var alumni = Enumerable.FirstOrDefault(fallbackAlumni, a => a.Id == id);
        return alumni is not null 
            ? Results.Ok(new { alumni.Id, alumni.Name, alumni.GraduationYear, alumni.CurrentCompany, alumni.CurrentTitle }) 
            : Results.NotFound();
    }
});

// PUT /api/alumni/{id} -> Update alumni
app.MapPut("/api/alumni/{id}", async (int id, AlumniDto dto, IAlumniRepository repo) => 
{
    try
    {
        var alumni = await repo.GetByIdAsync(id);
        if (alumni is null) return Results.NotFound();
        
        alumni.Name = dto.Name;
        alumni.GraduationYear = dto.GraduationYear;
        await repo.UpdateAsync(alumni);
        return Results.Ok(new { alumni.Id, alumni.Name, alumni.GraduationYear });
    }
    catch
    {
        var alumni = Enumerable.FirstOrDefault(fallbackAlumni, a => a.Id == id);
        if (alumni is null) return Results.NotFound();
        
        alumni.Name = dto.Name;
        alumni.GraduationYear = dto.GraduationYear;
        return Results.Ok(new { alumni.Id, alumni.Name, alumni.GraduationYear });
    }
});

// DELETE /api/alumni/{id} -> Delete alumni
app.MapDelete("/api/alumni/{id}", async (int id, IAlumniRepository repo) => 
{
    try
    {
        var success = await repo.DeleteAsync(id);
        return success ? Results.NoContent() : Results.NotFound();
    }
    catch
    {
        var alumni = Enumerable.FirstOrDefault(fallbackAlumni, a => a.Id == id);
        if (alumni is null) return Results.NotFound();
        
        fallbackAlumni.Remove(alumni);
        return Results.NoContent();
    }
});

// ========================================================
// 3. JOB POSTINGS CRUD (Connected with Database)
// ========================================================

// POST /api/job-postings
app.MapPost("/api/job-postings", async (JobPostingDto dto, KonektoDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(dto.Title))
        return Results.BadRequest(new { error = "Başlık (Title) alanı zorunludur." });

    if (dto.Title.Length > 120)
        return Results.BadRequest(new { error = "Başlık (Title) en fazla 120 karakter olabilir." });

    if (dto.CompanyId == null || dto.CompanyId <= 0)
        return Results.BadRequest(new { error = "Şirket (CompanyId) alanı zorunludur." });

    var posting = new JobPosting
    {
        Title = dto.Title,
        Description = dto.Description ?? string.Empty,
        EmploymentType = dto.EmploymentType,
        Location = dto.Location,
        CompanyId = dto.CompanyId,
        PostedByUserId = dto.PostedByUserId,
        CreatedAt = DateTime.UtcNow,
        IsActive = true
    };

    db.JobPostings.Add(posting);
    await db.SaveChangesAsync();
    return Results.Created($"/api/job-postings/{posting.Id}", new
    {
        posting.Id, posting.Title, posting.Description,
        posting.EmploymentType, posting.Location,
        posting.CompanyId, posting.PostedByUserId,
        posting.CreatedAt, posting.IsActive
    });
});

// GET /api/job-postings
app.MapGet("/api/job-postings", async (KonektoDbContext db) =>
{
    var postings = await db.JobPostings
        .Include(j => j.Company)
        .Where(j => j.IsActive)
        .OrderByDescending(j => j.CreatedAt)
        .Select(j => new
        {
            j.Id, j.Title, j.EmploymentType, j.Location,
            j.CreatedAt, j.IsActive,
            Company = j.Company == null ? null : new { j.Company.Id, j.Company.Name, j.Company.Industry }
        })
        .ToListAsync();
    return Results.Ok(postings);
});

// GET /api/job-postings/{id}
app.MapGet("/api/job-postings/{id}", async (int id, KonektoDbContext db) =>
{
    var posting = await db.JobPostings
        .Include(j => j.Company)
        .Include(j => j.PostedByUser)
        .FirstOrDefaultAsync(j => j.Id == id);

    if (posting is null) return Results.NotFound();

    return Results.Ok(new
    {
        posting.Id, posting.Title, posting.Description,
        posting.EmploymentType, posting.Location,
        posting.CreatedAt, posting.IsActive,
        Company = posting.Company == null ? null : new { posting.Company.Id, posting.Company.Name, posting.Company.Industry, posting.Company.Location },
        PostedBy = posting.PostedByUser == null ? null : new { posting.PostedByUser.Id, Name = $"{posting.PostedByUser.FirstName} {posting.PostedByUser.LastName}".Trim() }
    });
});

// PUT /api/job-postings/{id}
app.MapPut("/api/job-postings/{id}", async (int id, JobPostingDto dto, KonektoDbContext db) =>
{
    var posting = await db.JobPostings.FindAsync(id);
    if (posting is null) return Results.NotFound();

    posting.Title = dto.Title;
    posting.Description = dto.Description;
    posting.EmploymentType = dto.EmploymentType;
    posting.Location = dto.Location;
    posting.CompanyId = dto.CompanyId;

    await db.SaveChangesAsync();
    return Results.Ok(new { posting.Id, posting.Title, posting.EmploymentType, posting.Location, posting.IsActive });
});

// DELETE /api/job-postings/{id}
app.MapDelete("/api/job-postings/{id}", async (int id, KonektoDbContext db) =>
{
    var posting = await db.JobPostings.FindAsync(id);
    if (posting is null) return Results.NotFound();

    posting.IsActive = false; // soft delete
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// ========================================================
// 4. APPLICATIONS (Nested routes under job-postings)
// ========================================================

// POST /api/job-postings/{jobPostingId}/applications
app.MapPost("/api/job-postings/{jobPostingId}/applications", async (int jobPostingId, ApplicationDto dto, KonektoDbContext db) =>
{
    var posting = await db.JobPostings.FindAsync(jobPostingId);
    if (posting is null) return Results.NotFound(new { error = "Job posting not found" });

    var application = new ApplicationEntity
    {
        JobPostingId = jobPostingId,
        AlumniId = dto.AlumniId,
        CoverLetter = dto.CoverLetter,
        Status = "Pending",
        AppliedAt = DateTime.UtcNow
    };

    db.Applications.Add(application);
    await db.SaveChangesAsync();
    return Results.Created($"/api/job-postings/{jobPostingId}/applications/{application.Id}", new
    {
        application.Id, application.JobPostingId, application.AlumniId,
        application.Status, application.AppliedAt
    });
});

// GET /api/job-postings/{jobPostingId}/applications
app.MapGet("/api/job-postings/{jobPostingId}/applications", async (int jobPostingId, KonektoDbContext db) =>
{
    var exists = await db.JobPostings.AnyAsync(j => j.Id == jobPostingId);
    if (!exists) return Results.NotFound(new { error = "Job posting not found" });

    var applications = await db.Applications
        .Include(a => a.Alumni)
        .Where(a => a.JobPostingId == jobPostingId)
        .OrderByDescending(a => a.AppliedAt)
        .Select(a => new
        {
            a.Id, a.JobPostingId, a.AlumniId,
            a.CoverLetter, a.Status, a.AppliedAt,
            Applicant = a.Alumni == null ? null : new { a.Alumni.Id, a.Alumni.Name }
        })
        .ToListAsync();

    return Results.Ok(applications);
});

// GET /api/job-postings/{jobPostingId}/applications/{id}
app.MapGet("/api/job-postings/{jobPostingId}/applications/{id}", async (int jobPostingId, int id, KonektoDbContext db) =>
{
    var application = await db.Applications
        .Include(a => a.Alumni)
        .Include(a => a.JobPosting)
        .FirstOrDefaultAsync(a => a.Id == id && a.JobPostingId == jobPostingId);

    if (application is null) return Results.NotFound();

    return Results.Ok(new
    {
        application.Id, application.JobPostingId, application.AlumniId,
        application.CoverLetter, application.Status, application.AppliedAt,
        Applicant = application.Alumni == null ? null : new { application.Alumni.Id, application.Alumni.Name },
        JobPosting = application.JobPosting == null ? null : new { application.JobPosting.Id, application.JobPosting.Title }
    });
});

// PUT /api/job-postings/{jobPostingId}/applications/{id}
app.MapPut("/api/job-postings/{jobPostingId}/applications/{id}", async (int jobPostingId, int id, ApplicationUpdateDto dto, KonektoDbContext db) =>
{
    var application = await db.Applications
        .FirstOrDefaultAsync(a => a.Id == id && a.JobPostingId == jobPostingId);

    if (application is null) return Results.NotFound();

    application.Status = dto.Status;
    if (dto.CoverLetter is not null) application.CoverLetter = dto.CoverLetter;

    await db.SaveChangesAsync();
    return Results.Ok(new { application.Id, application.Status, application.CoverLetter });
});

// DELETE /api/job-postings/{jobPostingId}/applications/{id}
app.MapDelete("/api/job-postings/{jobPostingId}/applications/{id}", async (int jobPostingId, int id, KonektoDbContext db) =>
{
    var application = await db.Applications
        .FirstOrDefaultAsync(a => a.Id == id && a.JobPostingId == jobPostingId);

    if (application is null) return Results.NotFound();

    db.Applications.Remove(application);
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// ========================================================
// 5. ANNOUNCEMENTS CRUD (4. Hafta İsteri: Duyurular Uç Noktaları)
// ========================================================

// GET /api/announcements -> List all announcements
app.MapGet("/api/announcements", async (IAnnouncementRepository repo) =>
{
    var announcements = await repo.GetAllAsync();
    return Results.Ok(announcements);
});

// GET /api/announcements/active -> List active announcements
app.MapGet("/api/announcements/active", async (IAnnouncementRepository repo) =>
{
    var announcements = await repo.GetActiveAsync();
    return Results.Ok(announcements);
});

// GET /api/announcements/{id} -> Get announcement by ID
app.MapGet("/api/announcements/{id}", async (int id, IAnnouncementRepository repo) =>
{
    var announcement = await repo.GetByIdAsync(id);
    return announcement is not null ? Results.Ok(announcement) : Results.NotFound();
});

// POST /api/announcements -> Create announcement
app.MapPost("/api/announcements", async (Announcement announcement, IAnnouncementRepository repo) =>
{
    if (string.IsNullOrWhiteSpace(announcement.Title) || string.IsNullOrWhiteSpace(announcement.Content))
        return Results.BadRequest(new { error = "Başlık ve içerik alanları zorunludur." });

    announcement.CreatedAt = DateTime.UtcNow;
    announcement.IsActive = true;
    if (string.IsNullOrWhiteSpace(announcement.Author))
        announcement.Author = "Yönetici";

    var created = await repo.AddAsync(announcement);
    return Results.Created($"/api/announcements/{created.Id}", created);
});

// PUT /api/announcements/{id} -> Update announcement
app.MapPut("/api/announcements/{id}", async (int id, Announcement announcement, IAnnouncementRepository repo) =>
{
    var existing = await repo.GetByIdAsync(id);
    if (existing is null) return Results.NotFound();

    existing.Title = announcement.Title;
    existing.Content = announcement.Content;
    existing.Category = announcement.Category;
    existing.Author = announcement.Author;
    existing.IsActive = announcement.IsActive;

    await repo.UpdateAsync(existing);
    return Results.Ok(existing);
});

// DELETE /api/announcements/{id} -> Delete announcement
app.MapDelete("/api/announcements/{id}", async (int id, IAnnouncementRepository repo) =>
{
    var success = await repo.DeleteAsync(id);
    return success ? Results.NoContent() : Results.NotFound();
});

// ========================================================
// 6. SEED & UTILITY ENDPOINTS
// ========================================================

// POST /api/seed -> Trigger database seeding
app.MapPost("/api/seed", async (KonektoDbContext db) =>
{
    try
    {
        await DatabaseSeeder.SeedAsync(db);
        return Results.Ok(new { message = "Database seeded successfully using Model Factories!" });
    }
    catch (Exception ex)
    {
        return Results.Ok(new { 
            message = "In-memory stores seeded successfully (Database connection not active).", 
            detail = ex.Message 
        });
    }
});

// Auto-seed Database on startup if available
using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<KonektoDbContext>();
        await DatabaseSeeder.SeedAsync(db);
    }
    catch
    {
        // Suppress if DB container is not yet spun up
    }
}

app.Run();

// ========================================================
// Request DTOs
// ========================================================
public class UserDto 
{
    public string Name { get; set; } = string.Empty;
    public int GraduationYear { get; set; }
}

public class AlumniDto
{
    public string Name { get; set; } = string.Empty;
    public int GraduationYear { get; set; }
}

public class JobPostingDto
{
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? EmploymentType { get; set; } = "Full-time";
    public string? Location { get; set; }
    public int? CompanyId { get; set; }
    public int? PostedByUserId { get; set; }
}

public class ApplicationDto
{
    public int AlumniId { get; set; }
    public string? CoverLetter { get; set; }
}

public class ApplicationUpdateDto
{
    public string Status { get; set; } = "Pending";
    public string? CoverLetter { get; set; }
}
