namespace Konekto.Business.Interfaces;

public interface IPasswordResetTokenProvider
{
    string Create(int userId, string passwordHash);
    (int UserId, string PasswordHash)? Read(string token);
}

