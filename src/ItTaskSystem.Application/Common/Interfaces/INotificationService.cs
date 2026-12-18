namespace ItTaskSystem.Application.Common.Interfaces;

public interface INotificationService
{
    /// <returns>False when delivery is switched off, so callers can tell the user nothing was sent.</returns>
    Task<bool> SendEmailAsync(
        string to,
        string subject,
        string body,
        bool isBodyHtml = false,
        CancellationToken cancellationToken = default);

    Task SendSmsAsync(string phoneNumber, CancellationToken cancellationToken = default);
}
