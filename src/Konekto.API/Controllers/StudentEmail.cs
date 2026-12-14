using System.Text.RegularExpressions;

namespace Konekto.API.Controllers;

public static class StudentEmail
{
    public const string Message = "Aktif öğrenci kaydı için @ogr.iu.edu.tr uzantılı e-posta adresinizi kullanın.";
    public const string Pattern = @"^[a-zA-Z0-9_+%\-]+(?:\.[a-zA-Z0-9_+%\-]+)*@ogr\.iu\.edu\.tr$";

    public static bool IsValid(string? email) =>
        email != null && email.Length <= 254 &&
        Regex.IsMatch(email, Pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
}
