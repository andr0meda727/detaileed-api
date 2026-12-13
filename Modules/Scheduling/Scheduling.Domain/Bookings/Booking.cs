using Scheduling.Domain.Planning;
using Shared.Kernel.Auditing;
using Shared.Kernel.Results;
using Shared.Kernel.Tenancy;
using Shared.Kernel.Vehicles;

namespace Scheduling.Domain.Bookings;

/// <summary>
/// A visit at a studio. It is open while Created; completing or cancelling it finishes it for good.
/// </summary>
public class Booking : IAuditableEntity, ITenantEntity
{
    // How long a booking lasts until the planner places it (and how long older bookings were assumed to take)
    public static readonly TimeSpan DefaultLength = TimeSpan.FromHours(1);

    private readonly List<BookingServiceLine> _services = [];

    // For EF Core
    private Booking() { }

    public Guid Id { get; private set; }

    public Guid StudioId { get; set; }

    // Client and vehicle are owned by CRM. The booking keeps their IDs plus a copy of what it displays,
    // refreshed from CRM events, so it never has to read CRM's tables.
    public Guid ClientId { get; private set; }

    public string ClientName { get; private set; } = null!;

    public string ClientPhone { get; private set; } = null!;

    public string? ClientEmail { get; private set; }

    public Guid VehicleId { get; private set; }

    public string VehicleLicensePlate { get; private set; } = null!;

    public string? VehicleBrand { get; private set; }

    public string? VehicleModel { get; private set; }

    public VehicleSize VehicleSize { get; private set; } = VehicleSize.Medium;

    public DateTime ScheduledAt { get; private set; }

    // When the car leaves the bay: worked out from the services and the car's size, never sent by a client
    public DateTime EndsAt { get; private set; }

    // The bay the car stands on; null while the studio doesn't plan (no bays or hours) and for older bookings.
    // The database keeps two open bookings from overlapping on one bay.
    public Guid? BayId { get; private set; }

    public Bay? Bay { get; private set; }

    public TimeRange Range => new(ScheduledAt, EndsAt);

    // Set when the booking is finished, by completion or by cancellation
    public DateTime? CompletedAt { get; private set; }

    public Guid StatusId { get; private set; }

    // In cents
    public long? TotalPrice { get; private set; }

    public string? Notes { get; private set; }

    public Guid? CreatedBy { get; private set; }

    // The customer account the visit belongs to: the one that requested it on the public map, else the account the
    // client was linked to when staff entered or moved it. Null when there was none. Set on create and when the
    // booking moves to another client, never filled in later, so a client's visits from before the link stay hidden.
    public Guid? CustomerUserId { get; private set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public BookingStatus Status { get; private set; } = null!;

    public IReadOnlyCollection<BookingServiceLine> Services => _services;

    public bool IsFinished => StatusId != BookingStatus.Created;

    public static Booking Create(
        BookingClient client, BookingVehicle vehicle, DateTime scheduledAt, long priceInCents, string? notes,
        IReadOnlyCollection<Guid> serviceIds, Guid? createdBy, Guid? customerUserId = null)
    {
        var booking = new Booking
        {
            Id = Guid.NewGuid(), StatusId = BookingStatus.Created, CreatedBy = createdBy,
            // The account that requested the visit wins over the client's link
            CustomerUserId = customerUserId ?? client.CustomerUserId
        };
        booking.Apply(client, vehicle, scheduledAt, priceInCents, notes, serviceIds);
        return booking;
    }

    public Result Edit(
        BookingClient client, BookingVehicle vehicle, DateTime scheduledAt, long priceInCents, string? notes,
        IReadOnlyCollection<Guid> serviceIds)
    {
        if (IsFinished) return BookingErrors.AlreadyFinished;

        // Another client brings their account (or none). The same client keeps the booking's account as it is:
        // editing a visit from before the client was linked must not hand it to the account.
        if (client.Id != ClientId) CustomerUserId = client.CustomerUserId;

        Apply(client, vehicle, scheduledAt, priceInCents, notes, serviceIds);
        return Result.Ok();
    }

    /// <summary>
    /// Sets how long the visit takes and where. Called after creating or editing, once the planner has decided.
    /// </summary>
    public void Place(DateTime endsAt, Guid? bayId)
    {
        if (endsAt <= ScheduledAt) throw new ArgumentOutOfRangeException(nameof(endsAt), endsAt, "A visit ends after it starts.");

        EndsAt = endsAt;
        BayId = bayId;
    }

    public Result Complete(DateTime now) => Finish(BookingStatus.Completed, now);

    public Result Cancel(DateTime now) => Finish(BookingStatus.Cancelled, now);

    /// <summary>
    /// Moves to the requested status through the normal transitions; staying Created is a no-op.
    /// </summary>
    public Result ChangeStatus(Guid statusId, DateTime now)
    {
        if (statusId == StatusId) return Result.Ok();
        if (statusId == BookingStatus.Completed) return Complete(now);
        if (statusId == BookingStatus.Cancelled) return Cancel(now);

        // The only status left is Created, and a finished booking can't be reopened
        return BookingErrors.AlreadyFinished;
    }

    private Result Finish(Guid statusId, DateTime now)
    {
        if (IsFinished) return BookingErrors.AlreadyFinished;

        StatusId = statusId;
        CompletedAt = now;
        return Result.Ok();
    }

    private void Apply(
        BookingClient client, BookingVehicle vehicle, DateTime scheduledAt, long priceInCents, string? notes,
        IReadOnlyCollection<Guid> serviceIds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(priceInCents);
        if (serviceIds.Count == 0) throw new ArgumentException("A booking needs at least one service.", nameof(serviceIds));

        ClientId = client.Id;
        ClientName = client.Name;
        ClientPhone = client.Phone;
        ClientEmail = client.Email;

        VehicleId = vehicle.Id;
        VehicleLicensePlate = vehicle.LicensePlate;
        VehicleBrand = vehicle.Brand;
        VehicleModel = vehicle.Model;
        VehicleSize = vehicle.Size;

        // Moving the booking keeps its length until it is placed again
        var length = EndsAt > ScheduledAt ? EndsAt - ScheduledAt : DefaultLength;
        ScheduledAt = scheduledAt;
        EndsAt = scheduledAt + length;
        TotalPrice = priceInCents;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

        // Change only what differs, so unchanged lines keep their rows
        var wanted = serviceIds.ToHashSet();
        _services.RemoveAll(line => !wanted.Contains(line.ServiceId));
        foreach (var serviceId in wanted.Where(id => _services.All(line => line.ServiceId != id)))
        {
            _services.Add(new BookingServiceLine(Id, serviceId));
        }
    }
}
