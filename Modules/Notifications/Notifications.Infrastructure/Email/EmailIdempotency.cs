using System.Security.Cryptography;
using System.Text;
using MassTransit;

namespace Notifications.Infrastructure.Email;

/// <summary>
/// One key per message and recipient. A retried or redelivered message keeps its MessageId (the outbox publishes
/// each row under its own id), so it maps to the same keys, while a message that emails several people (a studio's
/// owners) gets one key each and a retry after a partial failure only sends the ones still missing.
/// The recipient is hashed: Resend allows 256 characters and an address alone may have 254.
/// </summary>
public static class EmailIdempotency
{
    public static string Key(ConsumeContext context, string to)
    {
        var messageId = context.MessageId ?? throw new InvalidOperationException("The message has no MessageId.");
        var recipient = SHA256.HashData(Encoding.UTF8.GetBytes(to.Trim().ToLowerInvariant()));

        return $"{messageId:N}-{Convert.ToHexStringLower(recipient)[..16]}";
    }
}
