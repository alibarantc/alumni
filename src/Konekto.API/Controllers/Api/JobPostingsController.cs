using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Konekto.DataAccess.Context;
using Konekto.Domain.Entities;

namespace Konekto.API.Controllers.Api;

[ApiController]
[Route("api/job-postings")]
public class JobPostingsController : ControllerBase
{
    private readonly KonektoDbContext _context;

    public JobPostingsController(KonektoDbContext context)
    {
        _context = context;
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<IEnumerable<object>>> GetAll()
    {
        var postings = await _context.JobPostings
            .Include(j => j.Company)
            .Where(j => j.IsActive)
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

        return Ok(postings);
    }

    [AllowAnonymous]
    [HttpGet("{id}")]
    public async Task<ActionResult<object>> GetById(int id)
    {
        var posting = await _context.JobPostings
            .Include(j => j.Company)
            .Include(j => j.PostedByUser)
            .FirstOrDefaultAsync(j => j.Id == id);

        if (posting == null)
            return NotFound(new { message = $"İş ilanı bulunamadı (ID: {id})" });

        return Ok(new
        {
            posting.Id,
            posting.Title,
            posting.Description,
            posting.EmploymentType,
            posting.Location,
            posting.CreatedAt,
            posting.IsActive,
            Company = posting.Company == null ? null : new { posting.Company.Id, posting.Company.Name, posting.Company.Industry, posting.Company.Location },
            PostedBy = posting.PostedByUser == null ? null : new { posting.PostedByUser.Id, Name = $"{posting.PostedByUser.FirstName} {posting.PostedByUser.LastName}".Trim() }
        });
    }

    [Authorize(Policy = "AdminApi")]
    [HttpPost]
    public async Task<ActionResult<object>> Create([FromBody] JobPostingCreateDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Title))
            return BadRequest(new { message = "Başlık (Title) alanı zorunludur." });

        if (dto.Title.Length > 120)
            return BadRequest(new { message = "Başlık (Title) en fazla 120 karakter olabilir." });

        if (dto.CompanyId == null || dto.CompanyId <= 0)
            return BadRequest(new { message = "Şirket (CompanyId) alanı zorunludur." });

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

        _context.JobPostings.Add(posting);
        await _context.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = posting.Id }, posting);
    }

    [Authorize(Policy = "AdminApi")]
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, [FromBody] JobPostingCreateDto dto)
    {
        var posting = await _context.JobPostings.FindAsync(id);
        if (posting == null)
            return NotFound(new { message = $"İş ilanı bulunamadı (ID: {id})" });

        posting.Title = dto.Title;
        posting.Description = dto.Description;
        posting.EmploymentType = dto.EmploymentType;
        posting.Location = dto.Location;
        posting.CompanyId = dto.CompanyId;

        await _context.SaveChangesAsync();
        return Ok(new { posting.Id, posting.Title, posting.EmploymentType, posting.Location });
    }

    [Authorize(Policy = "AdminApi")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var posting = await _context.JobPostings.FindAsync(id);
        if (posting == null)
            return NotFound(new { message = $"İş ilanı bulunamadı (ID: {id})" });

        posting.IsActive = false; // Soft delete
        await _context.SaveChangesAsync();
        return NoContent();
    }

    // ==========================================
    // NESTED APPLICATION ROUTES
    // ==========================================

    [Authorize(Policy = "AdminApi")]
    [HttpGet("{jobPostingId}/applications")]
    public async Task<ActionResult<IEnumerable<object>>> GetApplications(int jobPostingId)
    {
        var exists = await _context.JobPostings.AnyAsync(j => j.Id == jobPostingId);
        if (!exists)
            return NotFound(new { message = $"İş ilanı bulunamadı (ID: {jobPostingId})" });

        var applications = await _context.Applications
            .Include(a => a.Alumni)
            .Where(a => a.JobPostingId == jobPostingId)
            .OrderByDescending(a => a.AppliedAt)
            .Select(a => new
            {
                a.Id,
                a.JobPostingId,
                a.AlumniId,
                a.CoverLetter,
                a.Status,
                a.AppliedAt,
                Applicant = a.Alumni == null ? null : new { a.Alumni.Id, a.Alumni.Name }
            })
            .ToListAsync();

        return Ok(applications);
    }

    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = "Student,Alumni")]
    [HttpPost("{jobPostingId}/applications")]
    public async Task<ActionResult<object>> CreateApplication(int jobPostingId, [FromBody] ApplicationCreateDto dto)
    {
        var posting = await _context.JobPostings.FindAsync(jobPostingId);
        if (posting == null)
            return NotFound(new { message = $"İş ilanı bulunamadı (ID: {jobPostingId})" });

        var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdValue, out var userId))
            return Unauthorized();

        var alumni = await _context.Alumni.FirstOrDefaultAsync(a => a.UserId == userId);
        if (alumni is null)
            return BadRequest(new { message = "Complete your alumni profile before applying." });

        if (dto.AlumniId != alumni.Id)
            return Forbid();

        var app = new Application
        {
            JobPostingId = jobPostingId,
            AlumniId = alumni.Id,
            CoverLetter = dto.CoverLetter,
            Status = "Pending",
            AppliedAt = DateTime.UtcNow
        };

        _context.Applications.Add(app);
        await _context.SaveChangesAsync();

        return Created($"/api/job-postings/{jobPostingId}/applications/{app.Id}", app);
    }

    [Authorize(Policy = "AdminApi")]
    [HttpGet("{jobPostingId}/applications/{id}")]
    public async Task<ActionResult<object>> GetApplication(int jobPostingId, int id)
    {
        var application = await _context.Applications
            .Include(a => a.Alumni)
            .Include(a => a.JobPosting)
            .FirstOrDefaultAsync(a => a.Id == id && a.JobPostingId == jobPostingId);

        if (application is null)
            return NotFound();

        return Ok(new
        {
            application.Id,
            application.JobPostingId,
            application.AlumniId,
            application.CoverLetter,
            application.Status,
            application.AppliedAt,
            Applicant = application.Alumni == null ? null : new { application.Alumni.Id, application.Alumni.Name },
            JobPosting = application.JobPosting == null ? null : new { application.JobPosting.Id, application.JobPosting.Title }
        });
    }

    [Authorize(Policy = "AdminApi")]
    [HttpPut("{jobPostingId}/applications/{id}")]
    public async Task<IActionResult> UpdateApplication(int jobPostingId, int id, [FromBody] ApplicationUpdateDto dto)
    {
        var application = await _context.Applications
            .FirstOrDefaultAsync(a => a.Id == id && a.JobPostingId == jobPostingId);

        if (application is null)
            return NotFound();

        if (string.IsNullOrWhiteSpace(dto.Status))
            return BadRequest(new { message = "Status is required." });

        application.Status = dto.Status;
        if (dto.CoverLetter is not null)
            application.CoverLetter = dto.CoverLetter;

        await _context.SaveChangesAsync();
        return Ok(new { application.Id, application.Status, application.CoverLetter });
    }

    [Authorize(Policy = "AdminApi")]
    [HttpDelete("{jobPostingId}/applications/{id}")]
    public async Task<IActionResult> DeleteApplication(int jobPostingId, int id)
    {
        var application = await _context.Applications
            .FirstOrDefaultAsync(a => a.Id == id && a.JobPostingId == jobPostingId);

        if (application is null)
            return NotFound();

        _context.Applications.Remove(application);
        await _context.SaveChangesAsync();
        return NoContent();
    }
}

public class ApplicationUpdateDto
{
    public string Status { get; set; } = "Pending";
    public string? CoverLetter { get; set; }
}

public class JobPostingCreateDto
{
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? EmploymentType { get; set; } = "Full-time";
    public string? Location { get; set; }
    public int? CompanyId { get; set; }
    public int? PostedByUserId { get; set; }
}

public class ApplicationCreateDto
{
    public int AlumniId { get; set; }
    public string? CoverLetter { get; set; }
}

