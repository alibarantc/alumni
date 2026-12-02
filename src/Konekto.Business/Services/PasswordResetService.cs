using Microsoft.EntityFrameworkCore;
using Konekto.Business.Interfaces;
using Konekto.Business.Security;
using Konekto.DataAccess.Context;
using Konekto.Domain.Interfaces;

namespace Konekto.Business.Services;

public sealed record PasswordResetOptions(string PublicBaseUrl);

public sealed class PasswordResetService(
    IUserRepository users, KonektoDbContext db, IPasswordResetTokenProvider tokens,
    EmailService email, PasswordResetOptions options)
{
    public async Task RequestAsync(string address, CancellationToken ct = default)
    {
        var user = await users.GetByEmailAsync(address);
        if (user is null || !user.IsActive) return;
        if (!Uri.TryCreate(options.PublicBaseUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != "https" && !(baseUri.Scheme == "http" && baseUri.IsLoopback)))
            throw new InvalidOperationException("Configure a trusted HTTPS App:PublicBaseUrl (HTTP localhost for development).");

        var token = tokens.Create(user.Id, user.PasswordHash);
        var link = options.PublicBaseUrl.TrimEnd('/') + "/Account/ResetPassword?token=" + Uri.EscapeDataString(token);
        try { await email.SendPasswordResetAsync(user.Email, link, ct); }
        catch (Exception) when (!ct.IsCancellationRequested) { /* Provider logs sanitized failure; response stays generic. */ }
    }

    public async Task<bool> ResetAsync(string token, string password, CancellationToken ct = default)
    {
        if (password.Length < 8 || password.Length > 128) return false;
        var data = tokens.Read(token);
        if (data is null) return false;
        var (id, oldHash) = data.Value;
        var newHash = PasswordHasher.HashPassword(password);
        // Compare-and-swap: the password hash changes atomically, invalidating every old reset link.
        return await db.Users.Where(u => u.Id == id && u.IsActive && u.PasswordHash == oldHash)
            .ExecuteUpdateAsync(update => update.SetProperty(u => u.PasswordHash, newHash), ct) == 1;
    }
}

