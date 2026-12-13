using Identity.Contracts;
using Scheduling.Domain.Bookings;
using Shared.Kernel.Time;
using Shared.Kernel.Vehicles;

namespace Scheduling.Application.Bookings;

/// <summary>
/// Where a customer's visit stands. Comes from the status ID, not from the status's display name.
/// </summary>
public enum MyBookingStatus
{
    Scheduled,
    Completed,
    Cancelled
}

public sealed record MyBookingVehicleDto(string LicensePlate, string? Brand, string? Model, VehicleSize Size);

/// <summary>
/// A visit as its customer sees it: when and where, the car, the services and the price. The studio's notes, the
/// client's contact details and the bay stay with the studio. <see cref="TimeZone"/> is the studio's IANA zone, for
/// showing the times as the studio's local time.
/// </summary>
public sealed record MyBookingDto(
    Guid Id,
    Guid StudioId,
    string? StudioName,
    string TimeZone,
    DateTime ScheduledAt,
    DateTime EndsAt,
    DateTime? CompletedAt,
    MyBookingStatus Status,
    decimal? TotalPrice,
    MyBookingVehicleDto Vehicle,
    List<string> Services)
{
    // Expects Services.Service to be loaded. A studio missing from the summaries has no name and the default zone.
    public static MyBookingDto From(Booking booking, IReadOnlyDictionary<Guid, StudioSummary> studios)
    {
        var studio = studios.GetValueOrDefault(booking.StudioId);
        return new MyBookingDto(
            booking.Id,
            booking.StudioId,
            studio?.Name,
            studio?.TimeZone ?? TimeZones.Default,
            booking.ScheduledAt,
            booking.EndsAt,
            booking.CompletedAt,
            StatusOf(booking.StatusId),
            booking.TotalPrice / 100m,
            new MyBookingVehicleDto(booking.VehicleLicensePlate, booking.VehicleBrand, booking.VehicleModel, booking.VehicleSize),
            booking.Services.Select(line => line.Service.Name).Order().ToList());
    }

    private static MyBookingStatus StatusOf(Guid statusId) =>
        statusId == BookingStatus.Completed ? MyBookingStatus.Completed
        : statusId == BookingStatus.Cancelled ? MyBookingStatus.Cancelled
        : MyBookingStatus.Scheduled;
}
