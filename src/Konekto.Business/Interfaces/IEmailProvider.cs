namespace Konekto.Business.Interfaces;

public interface IEmailProvider
{
    Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken = default);
}

