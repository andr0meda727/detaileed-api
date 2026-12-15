using System.Collections.Concurrent;
using Notifications.Infrastructure.Email;

namespace IntegrationTests.Api;

/// <summary>
/// Records the emails the app would send, in place of SMTP.
/// </summary>
public sealed class FakeEmailSender : IEmailSender
{
    public ConcurrentBag<(string To, string StudioName, string AcceptUrl)> Invitations { get; } = [];

    public ConcurrentBag<(string To, EmailContent Content, string FileName, byte[] Pdf)> Reports { get; } = [];

    public ConcurrentBag<(string To, EmailContent Content)> Sent { get; } = [];

    public Task SendInvitationEmailAsync(
        string to, string studioName, string acceptUrl, DateTime expiresAt, TimeZoneInfo timeZone,
        string idempotencyKey)
    {
        Invitations.Add((to, studioName, acceptUrl));
        return Task.CompletedTask;
    }

    public Task SendReportEmailAsync(
        string to, EmailContent content, string fileName, byte[] pdfBytes, string idempotencyKey)
    {
        Reports.Add((to, content, fileName, pdfBytes));
        return Task.CompletedTask;
    }

    public Task SendAsync(string to, EmailContent content, string idempotencyKey)
    {
        Sent.Add((to, content));
        return Task.CompletedTask;
    }
}
