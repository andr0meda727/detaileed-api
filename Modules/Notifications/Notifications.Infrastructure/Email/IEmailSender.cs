namespace Notifications.Infrastructure.Email;

/// <summary>
/// The app's outgoing emails. <see cref="EmailSettings.Provider"/> picks <see cref="ResendEmailSender"/>
/// (production) or <see cref="SmtpEmailSender"/> (Mailpit locally); tests use a fake.
/// Every email carries an idempotency key (<see cref="EmailIdempotency.Key"/>): messages are delivered at least once,
/// and a provider that supports keys sends one email per key however often the consumer runs.
/// </summary>
public interface IEmailSender
{
    /// <param name="expiresAt">UTC; the email shows it in <paramref name="timeZone"/>.</param>
    Task SendInvitationEmailAsync(
        string to, string studioName, string acceptUrl, DateTime expiresAt, TimeZoneInfo timeZone, string idempotencyKey);

    /// <summary>
    /// Sends a prepared message (<see cref="EmailTemplates.BookingsReport"/>) with the report's PDF attached as
    /// <paramref name="fileName"/>.
    /// </summary>
    Task SendReportEmailAsync(string to, EmailContent content, string fileName, byte[] pdfBytes, string idempotencyKey);

    /// <summary>
    /// Sends a prepared message (see <see cref="EmailTemplates"/>).
    /// </summary>
    Task SendAsync(string to, EmailContent content, string idempotencyKey);
}
