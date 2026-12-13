using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Scheduling.Application.Bookings;
using Scheduling.Application.Bookings.GetMyBooking;
using Scheduling.Application.Bookings.GetMyBookings;
using Shared.Api.Errors;
using Shared.Api.Tenancy;
using Shared.Kernel.Pagination;

namespace Scheduling.Api.Controllers;

/// <summary>
/// A signed-in customer's visits at any studio: the ones they requested online and the ones staff entered for a
/// client linked to their account, from the link on.
/// </summary>
[ApiController]
[Route("api/me/bookings")]
[Authorize]
[AllowWithoutStudio]
public class MyBookingsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResponse<MyBookingDto>>> GetMine(
        [FromQuery] PageRequest paging, CancellationToken cancellationToken)
    {
        return await sender.Send(new GetMyBookingsQuery(paging), cancellationToken);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<MyBookingDto>> GetById(
        Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetMyBookingQuery(id), cancellationToken);

        return result.Success ? result.Value! : this.ToProblem(result.Error!);
    }
}
