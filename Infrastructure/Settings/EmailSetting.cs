// Infrastructure/Email/EmailSettings.cs
namespace Infrastructure.Settings.Email;

public class EmailSettings
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromName { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public bool UseStartTls { get; set; } = true;
    public int Timeout { get; set; } = 30000;
}
