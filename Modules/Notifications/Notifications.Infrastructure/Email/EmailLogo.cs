namespace Notifications.Infrastructure.Email;

/// <summary>
/// The dashboard's logo mark (packages/ui/src/components/logoMark.ts in the frontend) as a 96 px PNG: email clients
/// don't show SVG. It travels inside the email as an inline attachment that the HTML shows with
/// <c>&lt;img src="cid:detaileed-logo"&gt;</c>, so it appears without loading remote images. Each sender attaches it
/// when <see cref="IsUsedBy"/> says the body shows it.
/// </summary>
public static class EmailLogo
{
    public const string ContentId = "detaileed-logo";

    public const string FileName = "detaileed.png";

    private const string ResourceName = "Notifications.Email.logo-mark.png";

    public static readonly byte[] Png = Read();

    public static bool IsUsedBy(string html) => html.Contains($"cid:{ContentId}", StringComparison.Ordinal);

    private static byte[] Read()
    {
        using var stream = typeof(EmailLogo).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The {ResourceName} resource is missing.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
