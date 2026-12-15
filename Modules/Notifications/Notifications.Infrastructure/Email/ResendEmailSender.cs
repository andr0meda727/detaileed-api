using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Notifications.Infrastructure.Email;

/// <summary>
/// Sends the app's emails through Resend's HTTP API (https://resend.com/docs/api-reference/emails/send-email).
/// A refused email throws, so the consumer's message is retried and, failing that, lands in the error queue.
/// Resend keeps idempotency keys for 24 hours and sends one email per key.
/// </summary>
public sealed class ResendEmailSender(HttpClient http, EmailSettings settings, ILogger<ResendEmailSender> logger)
    : IEmailSender
{
    public const string Endpoint = "https://api.resend.com/emails";

    // 409 when the key was already used with a different body: an email went out for it, e.g. a report whose
    // retried PDF shows a later generation time. Not to be confused with concurrent_idempotent_requests (retry).
    private const string AlreadySent = "invalid_idempotent_request";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public Task SendInvitationEmailAsync(string to, string studioName, string acceptUrl, DateTime expiresAt,
        TimeZoneInfo timeZone, string idempotencyKey) =>
        SendAsync(to, EmailTemplates.Invitation(studioName, acceptUrl, expiresAt, timeZone), attachments: null,
            idempotencyKey);

    public Task SendReportEmailAsync(
        string to, EmailContent content, string fileName, byte[] pdfBytes, string idempotencyKey) =>
        SendAsync(to, content, [new ResendAttachment(fileName, Convert.ToBase64String(pdfBytes))], idempotencyKey);

    public Task SendAsync(string to, EmailContent content, string idempotencyKey) =>
        SendAsync(to, content, attachments: null, idempotencyKey);

    private async Task SendAsync(
        string to, EmailContent content, IReadOnlyList<ResendAttachment>? attachments, string idempotencyKey)
    {
        // The logo goes along as an inline attachment (content_id), shown by the HTML's cid: image
        if (EmailLogo.IsUsedBy(content.Html))
        {
            attachments =
            [
                .. attachments ?? [],
                new ResendAttachment(EmailLogo.FileName, Convert.ToBase64String(EmailLogo.Png), EmailLogo.ContentId)
            ];
        }

        var email = new ResendEmail(settings.Sender.ToString(), [to], content.Subject, content.Html, attachments);

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        request.Content = JsonContent.Create(email, options: Json);

        using var response = await http.SendAsync(request);
        if (response.IsSuccessStatusCode) return;

        // Resend explains the refusal in the body, e.g. an unverified domain or the rate limit
        var reason = await response.Content.ReadAsStringAsync();
        if (response.StatusCode == HttpStatusCode.Conflict && reason.Contains(AlreadySent))
        {
            logger.LogInformation("Email {IdempotencyKey} was already sent; skipping it", idempotencyKey);
            return;
        }

        throw new HttpRequestException(
            $"Resend refused the email ({(int)response.StatusCode}): {Truncate(reason, 500)}",
            inner: null, response.StatusCode);
    }

    private static string Truncate(string text, int length) => text.Length <= length ? text : text[..length] + "…";

    private sealed record ResendEmail(
        string From, IReadOnlyList<string> To, string Subject, string Html, IReadOnlyList<ResendAttachment>? Attachments);

    /// <param name="ContentId">Set for an inline image, which the HTML shows as <c>cid:</c> plus this id.</param>
    private sealed record ResendAttachment(string Filename, string Content, string? ContentId = null);
}
