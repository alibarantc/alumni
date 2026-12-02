using Konekto.Business.Interfaces;

namespace Konekto.Business.Services;

public sealed class EmailService(IEmailProvider provider)
{
    public async Task<bool> SendWelcomeAsync(string email, string firstName, CancellationToken ct = default)
    {
        // Registration must remain successful even if the external mail service is unavailable.
        try
        {
            await provider.SendAsync(email, "Konekto'ya hoş geldiniz!",
                $"Merhaba {firstName},\n\nKonekto üniversite ve mezun ağına kaydınız tamamlandı.\nİyi günler!", ct);
            return true;
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return false; }
    }

    public Task SendPasswordResetAsync(string email, string link, CancellationToken ct = default) =>
        provider.SendAsync(email, "Konekto şifre sıfırlama",
            $"Şifrenizi sıfırlamak için 30 dakika içinde şu bağlantıyı açın:\n{link}\n\nBu isteği siz yapmadıysanız e-postayı yok sayabilirsiniz.", ct);

    public Task SendTestAsync(string email, CancellationToken ct = default) =>
        provider.SendAsync(email, "Konekto Mailtrap test",
            "Bu mesaj yönetici panelinden gönderildi. SMTP entegrasyonu çalışıyor.", ct);
}

