namespace ItTaskSystem.Infrastructure.Notifications;

public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public bool Enabled { get; set; }
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromEmail { get; set; } = string.Empty;
    public string FromName { get; set; } = "ItTaskSystem";
    public bool EnableSsl { get; set; } = true;

    /// <summary>Development only: when SMTP is disabled, write the full email (including credentials) to the log.</summary>
    public bool LogBodyWhenDisabled { get; set; }
}
