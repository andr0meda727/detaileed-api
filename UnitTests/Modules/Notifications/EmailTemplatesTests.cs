using Notifications.Infrastructure.Email;
using Scheduling.Contracts;
using Shared.Kernel.Time;

namespace Unit.Modules.Notifications;

[TestFixture]
public class EmailTemplatesTests
{
    private static readonly DateTime Expires = new(2026, 11, 13, 14, 30, 0, DateTimeKind.Utc);
    private const string AcceptUrl = "https://app.test/accept-invitation?token=abc&x=1";
    private static readonly TimeZoneInfo Warsaw = TimeZones.Find("Europe/Warsaw");

    [Test]
    public void Invitation_NamesTheStudioAndLinksToTheAcceptPage()
    {
        var email = EmailTemplates.Invitation("Detail Studio", AcceptUrl, Expires, Warsaw);

        Assert.That(email.Subject, Is.EqualTo("Zaproszenie do studia Detail Studio"));
        Assert.That(email.Html, Does.Contain("Detail Studio</strong>"));
        Assert.That(email.Html, Does.Contain("href=\"https://app.test/accept-invitation?token=abc&amp;x=1\""));
        // 14:30 UTC is 15:30 in Warsaw in November
        Assert.That(email.Html, Does.Contain("13.11.2026 15:30"));
        Assert.That(email.Html, Does.Contain("(Europe/Warsaw)"));
    }

    [Test]
    public void Invitation_EncodesMarkupInTheStudioName()
    {
        // An owner controls the studio name and the recipient, so markup in it must not reach the email as HTML
        var email = EmailTemplates.Invitation("<a href=\"https://evil.test\">Kliknij</a>", AcceptUrl, Expires, Warsaw);

        Assert.That(email.Html, Does.Not.Contain("<a href=\"https://evil.test\""));
        Assert.That(email.Html, Does.Contain("&lt;a href=&quot;https://evil.test&quot;&gt;Kliknij&lt;/a&gt;"));
    }

    [Test]
    public void Invitation_SubjectStaysOnOneLine()
    {
        var email = EmailTemplates.Invitation("Detail\r\nBcc: someone@example.com", AcceptUrl, Expires, Warsaw);

        Assert.That(email.Subject, Does.Not.Contain("\r").And.Not.Contain("\n"));
        Assert.That(email.Subject, Is.EqualTo("Zaproszenie do studia Detail Bcc: someone@example.com"));
    }

    private static BookingReportRow Row(string status, string client = "Jan") =>
        new(new DateTime(2026, 10, 3, 8, 0, 0, DateTimeKind.Utc), client, ["Polerowanie"], status);

    [Test]
    public void BookingsReport_ShowsThePeriodTheCountsByStatusAndTheAttachment()
    {
        var email = EmailTemplates.BookingsReport(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31),
            [Row("Zakończona"), Row("Zakończona"), Row("Anulowana")], "https://app.test/s/1");

        Assert.That(email.Subject, Is.EqualTo("Raport wizyt 01.10.2026–31.10.2026"));
        Assert.That(email.Html, Does.Contain("01.10.2026 — 31.10.2026"));
        Assert.That(email.Html, Does.Contain("Zakończona"));
        Assert.That(email.Html, Does.Contain("Anulowana"));
        Assert.That(email.Html, Does.Contain("3 wizyty"));
        Assert.That(email.Html, Does.Contain("raport_20261001_20261031.pdf"));
        Assert.That(email.Html, Does.Contain("href=\"https://app.test/s/1\""));
    }

    [Test]
    public void BookingsReport_WithNoVisits_SaysSo()
    {
        var email = EmailTemplates.BookingsReport(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), [], "https://app.test/s/1");

        Assert.That(email.Html, Does.Contain("nie było żadnych wizyt"));
        Assert.That(email.Html, Does.Contain("0 wizyt"));
    }

    [Test]
    public void BookingsReport_EncodesStatusNames()
    {
        var email = EmailTemplates.BookingsReport(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31),
            [Row("<b>x</b>")], "https://app.test/s/1");

        Assert.That(email.Html, Does.Not.Contain("<b>x</b>"));
    }

    [TestCase(1, "1 wizyta")]
    [TestCase(2, "2 wizyty")]
    [TestCase(5, "5 wizyt")]
    [TestCase(12, "12 wizyt")]
    [TestCase(22, "22 wizyty")]
    public void BookingsReport_PreviewUsesThePolishPlural(int count, string expected)
    {
        var rows = Enumerable.Range(0, count).Select(_ => Row("Zakończona")).ToList();

        var email = EmailTemplates.BookingsReport(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), rows, "https://app.test/s/1");

        Assert.That(email.Html, Does.Contain($"01.10.2026 — 31.10.2026: {expected}."));
    }

    [Test]
    public void BookingsReport_ShowsTheLogoThatTheSenderAttaches()
    {
        var email = EmailTemplates.BookingsReport(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), [], "https://app.test/s/1");

        Assert.That(email.Html, Does.Contain($"src=\"cid:{EmailLogo.ContentId}\""));
        Assert.That(EmailLogo.IsUsedBy(email.Html), Is.True);
        Assert.That(EmailLogo.Png.Take(4), Is.EqualTo(new byte[] { 0x89, 0x50, 0x4E, 0x47 }), "a PNG file");
    }

    // Every email shares the layout, so the senders attach the logo to each of them
    private static IEnumerable<TestCaseData> AllEmails()
    {
        var at = new DateTime(2026, 11, 20, 8, 0, 0, DateTimeKind.Utc);
        yield return new TestCaseData(EmailTemplates.Invitation("Studio", AcceptUrl, Expires, Warsaw)).SetName("Invitation");
        yield return new TestCaseData(EmailTemplates.BookingsReport(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), [], "https://app.test/s/1")).SetName("BookingsReport");
        yield return new TestCaseData(EmailTemplates.BookingRequestReceived("Anna", "500600700", "KR 1", ["Mycie"], at, Warsaw, "https://app.test/r")).SetName("BookingRequestReceived");
        yield return new TestCaseData(EmailTemplates.BookingRequestAccepted("Anna", "Studio", at, Warsaw, "https://web.test/b")).SetName("BookingRequestAccepted");
        yield return new TestCaseData(EmailTemplates.BookingRequestRejected("Anna", "Studio", "Brak terminów", "https://web.test/b")).SetName("BookingRequestRejected");
    }

    [TestCaseSource(nameof(AllEmails))]
    public void Email_UsesTheLayoutWithTheLogo(EmailContent email)
    {
        Assert.That(email.Html, Does.StartWith("<!DOCTYPE html>"));
        Assert.That(EmailLogo.IsUsedBy(email.Html), Is.True);
        Assert.That(email.Html, Does.Not.Contain("#2563eb"), "the old blue button");
    }
}
