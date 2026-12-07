// Infrastructure/Email/SmtpEmailService.cs
using Application.IRepositories;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Infrastructure.Settings.Email;
using MimeKit;

namespace Infrastructure.Email;

public class SmtpEmailService : IEmailRepository
{
    private readonly EmailSettings _settings;
    private readonly ILogger<SmtpEmailService> _logger;

    public SmtpEmailService(IOptions<EmailSettings> options, ILogger<SmtpEmailService> logger)
    {
        _settings = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_settings.FromName, _settings.FromAddress));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        using var client = new SmtpClient
        {
            Timeout = _settings.Timeout
        };

        try
        {
            var secure = ResolveSecureSocketOptions();

            await client.ConnectAsync(_settings.Host, _settings.Port, secure, ct);

            if (!string.IsNullOrWhiteSpace(_settings.Username))
                await client.AuthenticateAsync(_settings.Username, _settings.Password, ct);

            await client.SendAsync(new SmtpSendRequest(message), ct);
            await client.DisconnectAsync(true, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Gửi email tới {To} thất bại", to);
            throw;
        }
    }

    private SecureSocketOptions ResolveSecureSocketOptions()
    {
        if (_settings.Port == 465)
            return SecureSocketOptions.SslOnConnect;

        if (_settings.UseStartTls)
            return SecureSocketOptions.StartTls;

        return SecureSocketOptions.None;
    }
}
