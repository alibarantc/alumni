using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Konekto.Business.Interfaces;

namespace Konekto.API.Providers;

public sealed class PasswordResetTokenProvider(IDataProtectionProvider provider) : IPasswordResetTokenProvider
{
    private readonly ITimeLimitedDataProtector protector =
        provider.CreateProtector("Konekto.PasswordReset.v1").ToTimeLimitedDataProtector();

    private sealed record Payload(int UserId, string PasswordHash);

    public string Create(int userId, string passwordHash) =>
        protector.Protect(JsonSerializer.Serialize(new Payload(userId, passwordHash)), TimeSpan.FromMinutes(30));

    public (int UserId, string PasswordHash)? Read(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 4096) return null;
        try
        {
            var data = JsonSerializer.Deserialize<Payload>(protector.Unprotect(token));
            return data is null ? null : (data.UserId, data.PasswordHash);
        }
        catch (CryptographicException) { return null; }
        catch (JsonException) { return null; }
        catch (FormatException) { return null; }
    }
}

