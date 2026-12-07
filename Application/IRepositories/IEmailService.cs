// Application/Interfaces/IEmailService.cs
namespace Application.IRepositories;

public interface IEmailRepository
{
    Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default);
}
