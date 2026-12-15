using System.Net.Mail;
using System.Net.Mime;
using System.Text;

namespace Notifications.Infrastructure.Email;

/// <summary>
/// Sends the app's emails over plain SMTP without login: Mailpit on a developer's machine (see compose.yaml).
/// Production uses <see cref="ResendEmailSender"/>. Mailpit has no idempotency keys, so they are ignored.
/// The content comes from <see cref="EmailTemplates"/>.
/// </summary>
public class SmtpEmailSender(EmailSettings settings) : IEmailSender
{
    public async Task SendInvitationEmailAsync(
        string to, string studioName, string acceptUrl, DateTime expiresAt, TimeZoneInfo timeZone, string idempotencyKey)
    {
        using var message = Compose(to, EmailTemplates.Invitation(studioName, acceptUrl, expiresAt, timeZone));

        await SendAsync(message);
    }

    public async Task SendReportEmailAsync(
        string to, EmailContent content, string fileName, byte[] pdfBytes, string idempotencyKey)
    {
        using var message = Compose(to, content);
        message.Attachments.Add(new Attachment(new MemoryStream(pdfBytes), fileName, MediaTypeNames.Application.Pdf));

        await SendAsync(message);
    }

    public async Task SendAsync(string to, EmailContent content, string idempotencyKey)
    {
        using var message = Compose(to, content);

        await SendAsync(message);
    }

    private MailMessage Compose(string to, EmailContent content)
    {
        var message = new MailMessage
        {
            From = settings.Sender,
            Subject = content.Subject,
            Body = content.Html,
            IsBodyHtml = true
        };
        message.To.Add(to);

        if (EmailLogo.IsUsedBy(content.Html))
        {
            // The HTML and the logo it shows go together as multipart/related
            var html = AlternateView.CreateAlternateViewFromString(content.Html, Encoding.UTF8, MediaTypeNames.Text.Html);
            html.LinkedResources.Add(new LinkedResource(new MemoryStream(EmailLogo.Png), MediaTypeNames.Image.Png)
            {
                ContentId = EmailLogo.ContentId
            });
            message.AlternateViews.Add(html);
            message.Body = string.Empty; // else the HTML would go out a second time, without the logo
        }

        return message;
    }

    private async Task SendAsync(MailMessage message)
    {
        using var client = new SmtpClient(settings.Host, settings.Port);

        await client.SendMailAsync(message);
    }
}
