using Identity.Contracts;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Scheduling.Application.Abstractions;
using Shared.Kernel.Results;
using Shared.Kernel.Tenancy;

namespace Scheduling.Application.Bookings.GetMyBooking;

public sealed record GetMyBookingQuery(Guid Id) : IQuery<Result<MyBookingDto>>;

public sealed class GetMyBookingHandler(ISchedulingDbContext db, ITenantContext tenant, IStudioDirectory studios)
    : IQueryHandler<GetMyBookingQuery, Result<MyBookingDto>>
{
    /// <summary>
    /// One of the signed-in customer's visits. Anyone else's visit is not found.
    /// </summary>
    public async ValueTask<Result<MyBookingDto>> Handle(GetMyBookingQuery query, CancellationToken cancellationToken)
    {
        var userId = tenant.UserId ?? throw new InvalidOperationException("This needs a signed-in customer.");

        var booking = await db.BookingsOfAnyStudio.AsNoTracking()
            .Include(b => b.Services).ThenInclude(line => line.Service)
            .FirstOrDefaultAsync(b => b.Id == query.Id && b.CustomerUserId == userId, cancellationToken);
        if (booking == null) return SchedulingErrors.BookingNotFound(query.Id);

        var summaries = await studios.FindSummariesAsync([booking.StudioId], cancellationToken);
        return MyBookingDto.From(booking, summaries);
    }
}
