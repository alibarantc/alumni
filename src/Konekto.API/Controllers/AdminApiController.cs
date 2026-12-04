using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Konekto.API.Models;
using Konekto.Domain.Interfaces;

namespace Konekto.API.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Roles = "Admin")]
public class AdminApiController : ControllerBase
{
    private readonly IUserRepository _userRepository;

    public AdminApiController(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    // GET: /api/admin/users
    [HttpGet("users")]
    public async Task<IActionResult> GetUsers()
    {
        var users = await _userRepository.GetAllAsync();
        return Ok(users.Select(u => new
        {
            u.Id,
            u.Email,
            u.FirstName,
            u.LastName,
            u.Role,
            u.IsActive,
            u.CreatedAt
        }));
    }

    // PUT: /api/admin/users/{id}/role
    [HttpPut("users/{id}/role")]
    public async Task<IActionResult> UpdateUserRole(int id, [FromBody] ChangeUserRoleRequest request)
    {
        var validRoles = new[] { "Admin", "Alumni", "Student" };
        if (!validRoles.Contains(request.NewRole))
            return BadRequest(new { error = "Invalid role. Allowed values: Admin, Alumni, Student." });

        var user = await _userRepository.GetByIdAsync(id);
        if (user == null)
            return NotFound(new { error = "User not found." });

        var oldRole = user.Role;
        user.Role = request.NewRole;
        await _userRepository.UpdateAsync(user);

        return Ok(new
        {
            message = $"User role updated from '{oldRole}' to '{request.NewRole}'.",
            user = new { user.Id, user.Email, user.Role }
        });
    }
}
