using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Identity.Domain.Users;
using IntegrationTests.Api;
using IntegrationTests.Infrastructure;
using Scheduling.Application.Bookings;
using Scheduling.Domain.Bookings;
using Shared.Infrastructure.Tenancy;

namespace IntegrationTests.Modules.Scheduling;

/// <summary>
/// A customer's visits under /api/me/bookings: the ones they requested online, and the ones staff entered for the
/// CRM client linked to their account, from the link on. Studio A is published (as "Detail Studio", in Lisbon) with a
/// wash priced for Medium and Large cars.
/// </summary>
[TestFixture]
public class MyBookingsEndpointTests
{
    private ApiFactory _factory = null!;
    private TwoStudiosSeed _seed = null!;
    private HttpClient _owner = null!;
    private Guid _washId;

    private static DateTime InDays(int days, int hour = 9) => DateTime.UtcNow.Date.AddDays(days).AddHours(hour);

    [OneTimeSetUp]
    public async Task SetUpAsync()
    {
        _seed = new TwoStudiosSeed();
        await _seed.SeedAsync();
        _factory = new ApiFactory();
        _owner = _factory.CreateClientFor(_seed.StudioA.OwnerUserId);

        _washId = _seed.StudioA.ServiceId;
        (await _owner.PutAsJsonAsync($"/api/service/{_washId}", new
        {
            name = "Mycie", category = "ExteriorWash",
            prices = new[] { new { vehicleSize = "Medium", price = 80m }, new { vehicleSize = "Large", price = 100m } }
        })).EnsureSuccessStatusCode();
        await _owner.PublishListingAsync();
        (await _owner.PutAsJsonAsync("/api/studios/time-zone", new { timeZone = "Europe/Lisbon" })).EnsureSuccessStatusCode();
    }

    [OneTimeTearDown]
    public async Task TearDownAsync()
    {
        _owner.Dispose();
        await _factory.DisposeAsync();
    }

    private static string NewPhone() => Random.Shared.Next(100_000_000, 999_999_999).ToString();

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("code", out var code) ? code.GetString() : null;

    /// <summary>
    /// A signed-up customer with a profile. Each gets a phone of their own unless one is given, because the studio
    /// links an accepted request to the client with the same phone.
    /// </summary>
    private async Task<HttpClient> NewCustomerAsync(string? phone = null)
    {
        var userId = Guid.NewGuid();
        var email = $"{userId:N}@test.pl";
        await using (var db = PostgresFixture.CreateIdentityDbContext(new TenantContext()))
        {
            db.Users.Add(new User(userId, email, null, null));
            await db.SaveChangesAsync();
        }

        var client = _factory.CreateClientFor(userId, email);
        (await client.PutAsJsonAsync("/api/me/profile", new { name = "Anna Nowak", phone = phone ?? NewPhone() }))
            .EnsureSuccessStatusCode();
        return client;
    }

    // The customer asks for a wash for a large Volvo, staff accept it: the booking, as staff see it
    private async Task<JsonElement> RequestedVisitAsync(HttpClient customer, decimal? price = null)
    {
        var request = await customer.PostAsJsonAsync("/api/me/booking-requests", new
        {
            studioId = _seed.StudioA.StudioId,
            serviceIds = new[] { _washId },
            vehicle = new { licensePlate = $"KR {Random.Shared.Next(10000, 99999)}", brand = "Volvo", model = "XC90", size = "Large" },
            preferredAt = InDays(2),
            notes = "Proszę o dokładne odkurzenie"
        });
        request.EnsureSuccessStatusCode();
        var requestId = (await request.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var accepted = await _owner.PostAsJsonAsync($"/api/booking-requests/{requestId}/accept", new { price });
        accepted.EnsureSuccessStatusCode();
        var bookingId = (await accepted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("booking").GetProperty("id").GetGuid();
        return await _owner.GetFromJsonAsync<JsonElement>($"/api/bookings/{bookingId}");
    }

    private static (Guid ClientId, Guid VehicleId) PartiesOf(JsonElement booking) =>
        (booking.GetProperty("client").GetProperty("id").GetGuid(), booking.GetProperty("vehicle").GetProperty("id").GetGuid());

    // A wash staff enter themselves, with a note for the studio only
    private BookingRequest StaffBooking(Guid clientId, Guid vehicleId, DateTime at) => new()
    {
        ClientId = clientId, VehicleId = vehicleId, StatusId = BookingStatus.Created, ScheduledAt = at,
        ServiceIds = [_washId], Price = 120m, Notes = "Klient marudzi"
    };

    private async Task<Guid> StaffBookingAsync(Guid clientId, Guid vehicleId, DateTime at)
    {
        var created = await _owner.PostAsJsonAsync("/api/bookings", StaffBooking(clientId, vehicleId, at));
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task EditAsync(Guid bookingId, Guid clientId, Guid vehicleId, DateTime at)
    {
        (await _owner.PutAsJsonAsync($"/api/bookings/{bookingId}", StaffBooking(clientId, vehicleId, at)))
            .EnsureSuccessStatusCode();
    }

    // A CRM client the studio entered itself, with one car
    private async Task<(Guid ClientId, Guid VehicleId)> StudioClientAsync(string phone)
    {
        var response = await _owner.PostAsJsonAsync("/api/clients", new
        {
            name = "Anna", phone, vehicle = new { licensePlate = $"KR {Random.Shared.Next(10000, 99999)}", brand = "Fiat", model = "500" }
        });
        response.EnsureSuccessStatusCode();
        var client = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (client.GetProperty("id").GetGuid(), client.GetProperty("vehicles")[0].GetProperty("id").GetGuid());
    }

    private static async Task<List<Guid>> MyBookingIdsAsync(HttpClient customer)
    {
        var page = await customer.GetFromJsonAsync<JsonElement>("/api/me/bookings?pageSize=100");
        return page.GetProperty("items").EnumerateArray().Select(b => b.GetProperty("id").GetGuid()).ToList();
    }

    [Test]
    public async Task ARequestedVisit_ShowsWhenWhereTheCarTheServicesAndThePrice()
    {
        using var customer = await NewCustomerAsync();
        var booking = await RequestedVisitAsync(customer, price: 450m);
        var bookingId = booking.GetProperty("id").GetGuid();

        var list = await customer.GetFromJsonAsync<JsonElement>("/api/me/bookings");
        var one = await customer.GetFromJsonAsync<JsonElement>($"/api/me/bookings/{bookingId}");

        Assert.That(list.GetProperty("totalCount").GetInt32(), Is.EqualTo(1));
        var item = list.GetProperty("items")[0];
        foreach (var visit in new[] { item, one })
        {
            Assert.Multiple(() =>
            {
                Assert.That(visit.GetProperty("id").GetGuid(), Is.EqualTo(bookingId));
                Assert.That(visit.GetProperty("studioId").GetGuid(), Is.EqualTo(_seed.StudioA.StudioId));
                Assert.That(visit.GetProperty("studioName").GetString(), Is.EqualTo("Detail Studio"));
                Assert.That(visit.GetProperty("timeZone").GetString(), Is.EqualTo("Europe/Lisbon"));
                Assert.That(visit.GetProperty("status").GetString(), Is.EqualTo("Scheduled"));
                Assert.That(visit.GetProperty("scheduledAt").GetDateTime(), Is.EqualTo(InDays(2)));
                Assert.That(visit.GetProperty("endsAt").GetDateTime(), Is.GreaterThan(InDays(2)));
                Assert.That(visit.GetProperty("completedAt").ValueKind, Is.EqualTo(JsonValueKind.Null));
                Assert.That(visit.GetProperty("totalPrice").GetDecimal(), Is.EqualTo(450m));
                Assert.That(visit.GetProperty("services").EnumerateArray().Select(s => s.GetString()), Is.EqualTo(new[] { "Mycie" }));
                var vehicle = visit.GetProperty("vehicle");
                Assert.That(vehicle.GetProperty("licensePlate").GetString(),
                    Is.EqualTo(booking.GetProperty("vehicle").GetProperty("licensePlate").GetString()));
                Assert.That(vehicle.GetProperty("brand").GetString(), Is.EqualTo("Volvo"));
                Assert.That(vehicle.GetProperty("model").GetString(), Is.EqualTo("XC90"));
                Assert.That(vehicle.GetProperty("size").GetString(), Is.EqualTo("Large"));
            });
        }
    }

    [Test]
    public async Task AVisit_KeepsTheStudiosNotesTheClientAndTheBayToItself()
    {
        using var customer = await NewCustomerAsync();
        var bookingId = (await RequestedVisitAsync(customer)).GetProperty("id").GetGuid();

        var visit = await customer.GetFromJsonAsync<JsonElement>($"/api/me/bookings/{bookingId}");

        Assert.That(visit.EnumerateObject().Select(p => p.Name), Is.EquivalentTo(new[]
        {
            "id", "studioId", "studioName", "timeZone", "scheduledAt", "endsAt", "completedAt", "status", "totalPrice",
            "vehicle", "services"
        }));
        Assert.That(visit.GetProperty("vehicle").EnumerateObject().Select(p => p.Name),
            Is.EquivalentTo(new[] { "licensePlate", "brand", "model", "size" }));
    }

    [Test]
    public async Task StaffBookings_ForTheLinkedClient_ShowFromTheLinkOn_EvenWhenEditedLater()
    {
        // The studio already knows the customer by phone and booked them before they had an account
        var phone = NewPhone();
        var (clientId, vehicleId) = await StudioClientAsync(phone);
        var before = await StaffBookingAsync(clientId, vehicleId, InDays(3));

        // Their first accepted request links that client to the account
        using var customer = await NewCustomerAsync(phone);
        var requested = await RequestedVisitAsync(customer);
        Assert.That(PartiesOf(requested).ClientId, Is.EqualTo(clientId));
        var after = await StaffBookingAsync(clientId, vehicleId, InDays(4));

        // Editing the old booking doesn't hand it to the account
        await EditAsync(before, clientId, vehicleId, InDays(5));

        var mine = await MyBookingIdsAsync(customer);
        Assert.That(mine, Is.EquivalentTo(new[] { requested.GetProperty("id").GetGuid(), after }));
        Assert.That((await customer.GetAsync($"/api/me/bookings/{before}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var staffEntered = await customer.GetFromJsonAsync<JsonElement>($"/api/me/bookings/{after}");
        Assert.That(staffEntered.GetProperty("totalPrice").GetDecimal(), Is.EqualTo(120m));
        Assert.That(staffEntered.GetProperty("vehicle").GetProperty("brand").GetString(), Is.EqualTo("Fiat"));
    }

    [Test]
    public async Task AnotherCustomersVisit_IsNotFound_AndTheirListIsEmpty()
    {
        using var customer = await NewCustomerAsync();
        using var stranger = await NewCustomerAsync();
        var bookingId = (await RequestedVisitAsync(customer)).GetProperty("id").GetGuid();

        var response = await stranger.GetAsync($"/api/me/bookings/{bookingId}");
        var list = await stranger.GetFromJsonAsync<JsonElement>("/api/me/bookings");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await ProblemCodeAsync(response), Is.EqualTo("BOOKING_NOT_FOUND"));
        Assert.That(list.GetProperty("totalCount").GetInt32(), Is.Zero);
        Assert.That(list.GetProperty("items").GetArrayLength(), Is.Zero);

        // Nor is a booking of a studio's own client
        Assert.That((await customer.GetAsync($"/api/me/bookings/{_seed.StudioA.BookingId}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task CompletedAndCancelledVisits_SayWhenTheyFinished()
    {
        using var customer = await NewCustomerAsync();
        var requested = await RequestedVisitAsync(customer);
        var (clientId, vehicleId) = PartiesOf(requested);
        var completed = requested.GetProperty("id").GetGuid();
        var cancelled = await StaffBookingAsync(clientId, vehicleId, InDays(6));

        (await _owner.PostAsync($"/api/bookings/{completed}/complete", null)).EnsureSuccessStatusCode();
        (await _owner.PostAsync($"/api/bookings/{cancelled}/cancel", null)).EnsureSuccessStatusCode();

        var done = await customer.GetFromJsonAsync<JsonElement>($"/api/me/bookings/{completed}");
        var called = await customer.GetFromJsonAsync<JsonElement>($"/api/me/bookings/{cancelled}");
        Assert.Multiple(() =>
        {
            Assert.That(done.GetProperty("status").GetString(), Is.EqualTo("Completed"));
            Assert.That(done.GetProperty("completedAt").ValueKind, Is.EqualTo(JsonValueKind.String));
            Assert.That(called.GetProperty("status").GetString(), Is.EqualTo("Cancelled"));
            Assert.That(called.GetProperty("completedAt").ValueKind, Is.EqualTo(JsonValueKind.String));
        });
    }

    [Test]
    public async Task Visits_ArePaged_LatestFirst()
    {
        using var customer = await NewCustomerAsync();
        var requested = await RequestedVisitAsync(customer);
        var (clientId, vehicleId) = PartiesOf(requested);
        var third = await StaffBookingAsync(clientId, vehicleId, InDays(3));
        var fourth = await StaffBookingAsync(clientId, vehicleId, InDays(4));

        var first = await customer.GetFromJsonAsync<JsonElement>("/api/me/bookings?page=1&pageSize=2");
        var second = await customer.GetFromJsonAsync<JsonElement>("/api/me/bookings?page=2&pageSize=2");

        Assert.That(first.GetProperty("totalCount").GetInt32(), Is.EqualTo(3));
        Assert.That(first.GetProperty("items").EnumerateArray().Select(b => b.GetProperty("id").GetGuid()),
            Is.EqualTo(new[] { fourth, third }));
        Assert.That(second.GetProperty("items").EnumerateArray().Select(b => b.GetProperty("id").GetGuid()),
            Is.EqualTo(new[] { requested.GetProperty("id").GetGuid() }));
    }

    [Test]
    public async Task MovingAStaffBookingToAnotherClient_TakesItAwayFromTheAccount()
    {
        using var customer = await NewCustomerAsync();
        var (clientId, vehicleId) = PartiesOf(await RequestedVisitAsync(customer));
        var bookingId = await StaffBookingAsync(clientId, vehicleId, InDays(3));
        Assert.That(await MyBookingIdsAsync(customer), Does.Contain(bookingId));

        // The seeded client has no account
        await EditAsync(bookingId, _seed.StudioA.ClientId, _seed.StudioA.VehicleId, InDays(3));

        Assert.That(await MyBookingIdsAsync(customer), Does.Not.Contain(bookingId));
        Assert.That((await customer.GetAsync($"/api/me/bookings/{bookingId}")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task TwoAccountsWithOnePhone_TheFirstOwnsTheClient_EachKeepsTheVisitTheyRequested()
    {
        var phone = NewPhone();
        using var first = await NewCustomerAsync(phone);
        using var second = await NewCustomerAsync(phone);

        var firstVisit = await RequestedVisitAsync(first);
        var secondVisit = await RequestedVisitAsync(second);
        var (clientId, vehicleId) = PartiesOf(secondVisit);
        Assert.That(clientId, Is.EqualTo(PartiesOf(firstVisit).ClientId));

        // The client is linked to the first account, so the staff booking is theirs
        var staffEntered = await StaffBookingAsync(clientId, vehicleId, InDays(3));

        Assert.That(await MyBookingIdsAsync(first),
            Is.EquivalentTo(new[] { firstVisit.GetProperty("id").GetGuid(), staffEntered }));
        Assert.That(await MyBookingIdsAsync(second), Is.EquivalentTo(new[] { secondVisit.GetProperty("id").GetGuid() }));
    }

    [Test]
    public async Task Anonymous_IsUnauthorized()
    {
        using var anonymous = _factory.CreateClient();

        Assert.That((await anonymous.GetAsync("/api/me/bookings")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await anonymous.GetAsync($"/api/me/bookings/{Guid.NewGuid()}")).StatusCode,
            Is.EqualTo(HttpStatusCode.Unauthorized));
    }
}
