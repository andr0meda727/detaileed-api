using MassTransit;
using Notifications.Contracts;
using Notifications.Infrastructure.Email;
using Notifications.Infrastructure.Reports;
using Scheduling.Contracts;
using Shared.Kernel.Time;

namespace Notifications.Infrastructure.Consumers;

public class BookingsReportConsumer(
    IBookingReportSource bookingReportSource,
    BookingsReportPdf reportPdf,
    IEmailSender emailSender,
    TimeProvider clock,
    EmailLinks links) : IConsumer<GenerateBookingsReport>
{
    public async Task Consume(ConsumeContext<GenerateBookingsReport> context)
    {
        var message = context.Message;
        var zone = TimeZones.Find(message.TimeZone);

        // The requested days are the studio's local days, so their UTC boundaries depend on its zone
        var (fromUtc, toUtcExclusive) = TimeZones.DaysToUtc(message.DateFrom, message.DateTo, zone);

        // Bookings come from the Scheduling module's contract; the studio is in the message, there is no tenant here
        var bookings = await bookingReportSource.GetBookingsAsync(
            message.StudioId, fromUtc, toUtcExclusive, context.CancellationToken);

        var pdf = reportPdf.Render(bookings, message.DateFrom, message.DateTo, zone, clock.GetUtcNow().UtcDateTime);

        var email = EmailTemplates.BookingsReport(message.DateFrom, message.DateTo, bookings, links.Studio(message.StudioId));

        await emailSender.SendReportEmailAsync(message.RequestedByEmail, email,
            EmailTemplates.ReportFileName(message.DateFrom, message.DateTo), pdf,
            EmailIdempotency.Key(context, message.RequestedByEmail));
    }
}

/// <summary>
/// Reports render in the API's own process, and a long range is hundreds of PDF pages built in memory. Rendering
/// only a few at a time keeps a burst of requests (the start of a month) from slowing every other request; the rest
/// wait in the queue. The limit is per running instance. <c>AddConsumers</c> finds this definition next to the consumer.
/// </summary>
public class BookingsReportConsumerDefinition : ConsumerDefinition<BookingsReportConsumer>
{
    public const int MaxConcurrentReports = 2;

    public BookingsReportConsumerDefinition()
    {
        ConcurrentMessageLimit = MaxConcurrentReports;
    }
}
