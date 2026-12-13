using Identity.Contracts;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Scheduling.Application.Abstractions;
using Shared.Application.Pagination;
using Shared.Kernel.Pagination;
using Shared.Kernel.Tenancy;

namespace Scheduling.Application.Bookings.GetMyBookings;

public sealed record GetMyBookingsQuery(PageRequest Paging) : IQuery<PagedResponse<MyBookingDto>>;

public sealed class GetMyBookingsHandler(ISchedulingDbContext db, ITenantContext tenant, IStudioDirectory studios)
    : IQueryHandler<GetMyBookingsQuery, PagedResponse<MyBookingDto>>
{
    /// <summary>
    /// The signed-in customer's visits at every studio, latest first: the ones they requested online and the ones
    /// staff entered for a client linked to their account.
    /// </summary>
    public async ValueTask<PagedResponse<MyBookingDto>> Handle(
        GetMyBookingsQuery query, CancellationToken cancellationToken)
    {
        var userId = tenant.UserId ?? throw new InvalidOperationException("This needs a signed-in customer.");

        var bookings = await db.BookingsOfAnyStudio.AsNoTracking()
            .Include(b => b.Services).ThenInclude(line => line.Service)
            .Where(b => b.CustomerUserId == userId)
            .OrderByDescending(b => b.ScheduledAt).ThenBy(b => b.Id)
            .ToPagedResponseAsync(query.Paging, cancellationToken);

        var studioIds = bookings.Items.Select(b => b.StudioId).Distinct().ToList();
        var summaries = await studios.FindSummariesAsync(studioIds, cancellationToken);

        return bookings.Map(b => MyBookingDto.From(b, summaries));
    }
}
