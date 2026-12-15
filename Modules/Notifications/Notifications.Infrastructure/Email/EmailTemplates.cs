using System.Text.Encodings.Web;
using System.Text.Unicode;
using Scheduling.Contracts;
using Shared.Kernel.Time;

namespace Notifications.Infrastructure.Email;

public sealed record EmailContent(string Subject, string Html);

/// <summary>
/// Subjects and HTML bodies of the app's emails, all in the dashboard's look (<see cref="Layout"/>). Anything a user
/// typed (a studio name, a customer's name, a rejection reason) is HTML-encoded: the invitation goes to any address
/// the owner enters, so unencoded markup would let them send links of their choice from our domain.
/// </summary>
public static class EmailTemplates
{
    /// <summary>
    /// To someone an owner invited to the studio's team: a link to accept, valid until <paramref name="expiresAt"/>.
    /// </summary>
    public static EmailContent Invitation(string studioName, string acceptUrl, DateTime expiresAt, TimeZoneInfo timeZone)
    {
        var expires = TimeZones.ToLocal(expiresAt, timeZone);

        var body = $"""
            {Eyebrow("Zaproszenie do zespołu")}
            {Heading($"Dołącz do studia {studioName}")}
            {Paragraph($"Masz zaproszenie do zespołu studia {Strong(studioName)} w Detaileed. Po akceptacji studio pojawi się na Twoim koncie w panelu.")}
            {Details(("Studio", Html(studioName)), ("Ważne do", When(expires, timeZone)))}
            {ButtonRow(acceptUrl, "Akceptuj zaproszenie")}
            {Fallback(acceptUrl)}
            """;

        return new EmailContent(
            $"Zaproszenie do studia {SingleLine(studioName)}",
            Layout(
                $"{studioName} zaprasza Cię do zespołu w Detaileed.",
                body,
                "Jeśli nie spodziewasz się tego zaproszenia, zignoruj tę wiadomość. Bez akceptacji nic się nie zmieni."));
    }

    /// <summary>
    /// To the person who asked for the report: the period, how many visits it has by status, and the PDF attached.
    /// </summary>
    public static EmailContent BookingsReport(
        DateOnly dateFrom, DateOnly dateTo, IReadOnlyCollection<BookingReportRow> bookings, string dashboardUrl)
    {
        var period = $"{dateFrom:dd.MM.yyyy} — {dateTo:dd.MM.yyyy}";
        var fileName = ReportFileName(dateFrom, dateTo);

        var byStatus = bookings
            .GroupBy(b => b.Status)
            .Select(g => (Status: g.Key, Count: g.Count()))
            .OrderByDescending(s => s.Count)
            .ThenBy(s => s.Status, StringComparer.Ordinal)
            .ToList();

        var statusRows = string.Join("", byStatus.Select((s, i) => $"""
            <tr>
              <td style="padding: 10px 0; {RowDivider(i)} font-size: 14px; color: {MutedForeground};">{Html(s.Status)}</td>
              <td align="right" style="padding: 10px 0; {RowDivider(i)} font-size: 14px; font-weight: 600; color: {Foreground};">{s.Count}</td>
            </tr>
            """));

        var breakdown = bookings.Count == 0
            ? $"""<p style="margin: 12px 0 0; font-size: 14px; color: {MutedForeground};">W tym okresie nie było żadnych wizyt.</p>"""
            : $"""
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="margin-top: 12px;">
                {statusRows}
              </table>
              """;

        var body = $"""
            {Eyebrow("Raport wizyt")}
            {Heading("Twój raport jest gotowy")}
            {Paragraph($"Przygotowaliśmy zestawienie wizyt za okres {Strong(period)}. Pełna lista jest w załączonym pliku PDF.")}

            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0"
                   style="border: 1px solid {Border}; border-radius: 8px; border-collapse: separate;">
              <tr>
                <td style="padding: 20px;">
                  <p style="margin: 0; font-size: 13px; color: {MutedForeground};">Liczba wizyt</p>
                  <p style="margin: 4px 0 0; font-size: 32px; line-height: 1.1; font-weight: 600; letter-spacing: -0.02em; color: {Foreground};">{bookings.Count}</p>
                  {breakdown}
                </td>
              </tr>
            </table>

            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0"
                   style="margin-top: 16px; background-color: {Muted}; border-radius: 8px;">
              <tr>
                <td style="padding: 14px 16px;">
                  <p style="margin: 0; font-size: 13px; color: {MutedForeground};">Załącznik</p>
                  <p style="margin: 2px 0 0; font-family: {MonoFont}; font-size: 13px; color: {Foreground};">{Html(fileName)}</p>
                </td>
              </tr>
            </table>

            {ButtonRow(dashboardUrl, "Otwórz panel")}
            """;

        return new EmailContent(
            $"Raport wizyt {dateFrom:dd.MM.yyyy}–{dateTo:dd.MM.yyyy}",
            Layout(
                $"Raport wizyt za {period}: {Visits(bookings.Count)}. PDF w załączniku.",
                body,
                "Ten raport zamówiono w panelu Detaileed. Wiadomość wysłano automatycznie, nie odpowiadaj na nią."));
    }

    private static string Visits(int count) => count switch
    {
        1 => "1 wizyta",
        _ when count % 10 is >= 2 and <= 4 && count % 100 is < 12 or > 14 => $"{count} wizyty",
        _ => $"{count} wizyt"
    };

    /// <summary>The name of the PDF attached to <see cref="BookingsReport"/>; the email names it too.</summary>
    public static string ReportFileName(DateOnly dateFrom, DateOnly dateTo) =>
        $"raport_{dateFrom:yyyyMMdd}_{dateTo:yyyyMMdd}.pdf";

    /// <summary>
    /// To the studio's owners: a customer asked for a visit and is waiting for an answer.
    /// </summary>
    public static EmailContent BookingRequestReceived(
        string customerName, string customerPhone, string licensePlate, IReadOnlyList<string> services,
        DateTime preferredAtUtc, TimeZoneInfo timeZone, string requestUrl)
    {
        var when = TimeZones.ToLocal(preferredAtUtc, timeZone);
        var serviceList = services.Count == 0 ? "—" : string.Join("<br>", services.Select(Html));

        var body = $"""
            {Eyebrow("Nowa prośba o rezerwację")}
            {Heading($"{customerName} prosi o wizytę")}
            {Paragraph("Klient czeka na odpowiedź. Zaakceptuj albo odrzuć prośbę w panelu Detaileed.")}
            {Details(
                ("Klient", Html(customerName)),
                ("Telefon", Html(customerPhone)),
                ("Termin", When(when, timeZone)),
                ("Pojazd", Html(licensePlate)),
                ("Usługi", serviceList))}
            {ButtonRow(requestUrl, "Zobacz prośbę")}
            """;

        return new EmailContent(
            $"Nowa prośba o rezerwację: {SingleLine(customerName)}, {when:dd.MM.yyyy HH:mm}",
            Layout(
                $"{customerName} prosi o wizytę {when:dd.MM.yyyy HH:mm} dla pojazdu {licensePlate}.",
                body,
                "Dostajesz tę wiadomość jako właściciel studia w Detaileed. Wysłano ją automatycznie, nie odpowiadaj na nią."));
    }

    /// <summary>
    /// To the customer: the studio booked the visit.
    /// </summary>
    public static EmailContent BookingRequestAccepted(
        string customerName, string studioName, DateTime scheduledAtUtc, TimeZoneInfo timeZone, string bookingsUrl)
    {
        var when = TimeZones.ToLocal(scheduledAtUtc, timeZone);

        var body = $"""
            {Eyebrow("Rezerwacja potwierdzona")}
            {Heading("Twoja wizyta jest potwierdzona")}
            {Paragraph($"Cześć {Html(customerName)}, studio {Strong(studioName)} przyjęło Twoją rezerwację. Szczegóły znajdziesz w historii rezerwacji na swoim koncie.")}
            {Details(("Studio", Html(studioName)), ("Termin", When(when, timeZone)))}
            {ButtonRow(bookingsUrl, "Moje rezerwacje")}
            """;

        return new EmailContent(
            $"{SingleLine(studioName)} potwierdza wizytę {when:dd.MM.yyyy HH:mm}",
            Layout(
                $"{studioName} czeka na Ciebie {when:dd.MM.yyyy} o {when:HH:mm}.",
                body,
                "Wiadomość wysłano automatycznie z Detaileed, nie odpowiadaj na nią. Z pytaniami o wizytę zwróć się do studia."));
    }

    /// <summary>
    /// To the customer: the studio can't take the visit, with its reason when it gave one.
    /// </summary>
    public static EmailContent BookingRequestRejected(
        string customerName, string studioName, string? reason, string bookingsUrl)
    {
        var why = reason == null ? "" : Note("Powód", reason);

        var body = $"""
            {Eyebrow("Prośba o rezerwację")}
            {Heading("Studio nie może przyjąć tej wizyty")}
            {Paragraph($"Cześć {Html(customerName)}, niestety studio {Strong(studioName)} nie może przyjąć Twojej prośby o rezerwację.")}
            {why}
            {Paragraph("Możesz wybrać inny termin albo inne studio na mapie.")}
            {ButtonRow(bookingsUrl, "Moje rezerwacje")}
            """;

        return new EmailContent(
            $"{SingleLine(studioName)} nie może przyjąć Twojej rezerwacji",
            Layout(
                $"{studioName} nie może przyjąć Twojej prośby o rezerwację.",
                body,
                "Wiadomość wysłano automatycznie z Detaileed, nie odpowiadaj na nią."));
    }

    // The app's Grafit theme (light), copied from the frontend's packages/ui/src/styles/theme.css. Email clients
    // ignore stylesheets and CSS variables, so every element gets its colours inline.
    private const string Subtle = "#fafafa";
    private const string Surface = "#ffffff";
    private const string Muted = "#f4f4f5";
    private const string Border = "#e7e7e7";
    private const string Foreground = "#0a0a0a";
    private const string MutedForeground = "#525252";
    private const string Faint = "#666666";
    private const string Primary = "#0a0a0a";
    private const string PrimaryForeground = "#ffffff";

    // Geist where the reader has it installed, else the system's sans serif
    private const string Font = "'Geist', -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif";
    private const string MonoFont = "'Geist Mono', ui-monospace, SFMono-Regular, Menlo, Consolas, monospace";

    /// <summary>
    /// The frame of a styled email: the wordmark, a white card holding <paramref name="body"/> and a footer note.
    /// Tables and inline styles only, the layout email clients (Outlook, Gmail) render reliably.
    /// <paramref name="preheader"/> is the preview line inboxes show next to the subject.
    /// </summary>
    private static string Layout(string preheader, string body, string footer) => $"""
        <!DOCTYPE html>
        <html lang="pl">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <meta name="color-scheme" content="light">
          <meta name="supported-color-schemes" content="light">
          <title>Detaileed</title>
        </head>
        <body style="margin: 0; padding: 0; background-color: {Subtle}; font-family: {Font}; -webkit-font-smoothing: antialiased;">
          <div style="display: none; max-height: 0; overflow: hidden; opacity: 0; color: transparent;">{Html(preheader)}</div>
          <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background-color: {Subtle};">
            <tr>
              <td align="center" style="padding: 40px 16px;">
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="max-width: 560px; font-family: {Font};">
                  <tr>
                    <td style="padding: 0 4px 20px;">
                      <img src="cid:{EmailLogo.ContentId}" width="24" height="24" alt="" style="display: inline-block; vertical-align: middle; border: 0;">
                      <span style="vertical-align: middle; margin-left: 8px; font-size: 16px; font-weight: 600; letter-spacing: -0.02em; color: {Foreground};">detaileed</span>
                    </td>
                  </tr>
                  <tr>
                    <td style="background-color: {Surface}; border: 1px solid {Border}; border-radius: 8px; padding: 32px;">
                      {body}
                    </td>
                  </tr>
                  <tr>
                    <td style="padding: 20px 4px 0; font-size: 12px; line-height: 1.6; color: {Faint};">
                      {Html(footer)}
                    </td>
                  </tr>
                </table>
              </td>
            </tr>
          </table>
        </body>
        </html>
        """;

    // Matches the app's primary button: black fill, white label, 6px corners
    private static string PrimaryButton(string url, string label) => $"""
        <a href="{Html(url)}"
           style="display: inline-block; padding: 10px 18px; background-color: {Primary}; color: {PrimaryForeground};
                  font-family: {Font}; font-size: 14px; font-weight: 500; text-decoration: none; border-radius: 6px;">{Html(label)}</a>
        """;

    // The blocks emails are built from. Each takes plain text and encodes it, unless its parameter says it takes HTML.

    // The small grey label above the heading
    private static string Eyebrow(string text) =>
        $"""<p style="margin: 0 0 8px; font-size: 12px; font-weight: 500; letter-spacing: 0.06em; text-transform: uppercase; color: {Faint};">{Html(text)}</p>""";

    private static string Heading(string text) =>
        $"""<h1 style="margin: 0 0 8px; font-size: 22px; line-height: 1.3; font-weight: 600; letter-spacing: -0.01em; color: {Foreground};">{Html(text)}</h1>""";

    /// <param name="html">Markup: encode what a user typed (<see cref="Html"/>, <see cref="Strong"/>).</param>
    private static string Paragraph(string html) =>
        $"""<p style="margin: 0 0 24px; font-size: 14px; line-height: 1.6; color: {MutedForeground};">{html}</p>""";

    private static string Strong(string text) =>
        $"""<strong style="color: {Foreground}; font-weight: 600;">{Html(text)}</strong>""";

    /// <summary>A card of label and value rows, like the dashboard's detail panels.</summary>
    /// <param name="rows">Values are markup: encode what a user typed.</param>
    private static string Details(params (string Label, string ValueHtml)[] rows)
    {
        var cells = string.Join("", rows.Select((row, i) => $"""
            <tr>
              <td valign="top" width="110" style="padding: 12px 0; {RowDivider(i)} font-size: 13px; line-height: 1.5; color: {MutedForeground};">{Html(row.Label)}</td>
              <td valign="top" style="padding: 12px 0; {RowDivider(i)} font-size: 14px; line-height: 1.5; font-weight: 500; color: {Foreground};">{row.ValueHtml}</td>
            </tr>
            """));

        return $"""
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0"
                   style="border: 1px solid {Border}; border-radius: 8px; border-collapse: separate;">
              <tr>
                <td style="padding: 4px 20px;">
                  <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0">
                    {cells}
                  </table>
                </td>
              </tr>
            </table>
            """;
    }

    // A line between rows of a card, above every row but the first
    private static string RowDivider(int index) => index == 0 ? "" : $"border-top: 1px solid {Border};";

    /// <summary>A grey box quoting what someone wrote, e.g. a rejection reason.</summary>
    private static string Note(string label, string text) => $"""
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0"
               style="margin: 0 0 24px; background-color: {Muted}; border-radius: 8px;">
          <tr>
            <td style="padding: 14px 16px;">
              <p style="margin: 0; font-size: 13px; color: {MutedForeground};">{Html(label)}</p>
              <p style="margin: 2px 0 0; font-size: 14px; line-height: 1.6; color: {Foreground}; white-space: pre-line;">{Html(text)}</p>
            </td>
          </tr>
        </table>
        """;

    // A moment in the studio's zone, which it names (a reader may be elsewhere)
    private static string When(DateTime local, TimeZoneInfo timeZone) =>
        $"""{local:dd.MM.yyyy HH:mm} <span style="font-weight: 400; color: {Faint};">({Html(timeZone.Id)})</span>""";

    private static string ButtonRow(string url, string label) =>
        $"""<div style="margin-top: 24px;">{PrimaryButton(url, label)}</div>""";

    // The link spelled out, for clients that block the button or for copying to another device
    private static string Fallback(string url) => $"""
        <p style="margin: 20px 0 0; font-size: 12px; line-height: 1.6; color: {Faint};">
          Jeśli przycisk nie działa, skopiuj ten adres do przeglądarki:<br>
          <a href="{Html(url)}" style="color: {MutedForeground}; word-break: break-all;">{Html(url)}</a>
        </p>
        """;

    // Escapes what matters in HTML (<, >, &, quotes) but keeps Polish letters readable, unlike WebUtility.HtmlEncode
    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(UnicodeRanges.All);

    private static string Html(string text) => Encoder.Encode(text);

    // A subject can't hold line breaks (MailMessage throws on them)
    private static string SingleLine(string text) =>
        string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
