using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Identity.Domain.Studios;
using Identity.Domain.Users;
using IntegrationTests.Api;
using IntegrationTests.Infrastructure;
using Shared.Infrastructure.Tenancy;

namespace IntegrationTests.Modules.Identity;

/// <summary>
/// What a manager may do beyond an employee, and what stays with the owner (docs/roles.md).
/// Requests that get past authorization may still fail validation or find nothing; only a 403 counts as refused.
/// </summary>
[TestFixture]
public class StaffRoleEndpointTests
{
    private ApiFactory _factory = null!;
    private TwoStudiosSeed _seed = null!;
    private HttpClient _manager = null!;
    private HttpClient _employee = null!;

    // Studio setup, deletions and reports: managers yes, employees no
    private static readonly (string Method, string Url)[] ManagementEndpoints =
    [
        ("POST", "/api/service"),
        ("PUT", $"/api/service/{Guid.NewGuid()}"),
        ("DELETE", $"/api/service/{Guid.NewGuid()}"),
        ("POST", "/api/inventory"),
        ("PUT", $"/api/inventory/{Guid.NewGuid()}"),
        ("POST", "/api/inventory-categories"),
        ("DELETE", $"/api/inventory-categories/{Guid.NewGuid()}"),
        ("PUT", $"/api/inventory/recipes/{Guid.NewGuid()}"),
        ("PUT", "/api/inventory/size-factors"),
        ("POST", "/api/bays"),
        ("PUT", "/api/schedule"),
        ("POST", "/api/schedule/closures"),
        ("DELETE", $"/api/bookings/{Guid.NewGuid()}"),
        ("DELETE", $"/api/clients/{Guid.NewGuid()}"),
        ("DELETE", $"/api/vehicle/{Guid.NewGuid()}"),
        ("POST", "/api/reports/bookings"),
        ("GET", "/api/employees"),
    ];

    // The studio's identity and its team: the owner only
    private static readonly (string Method, string Url)[] OwnerEndpoints =
    [
        ("PUT", "/api/studios/current"),
        ("PUT", "/api/studios/time-zone"),
        ("PUT", "/api/marketplace/listing"),
        ("POST", "/api/marketplace/listing/publish"),
        ("DELETE", $"/api/employees/{Guid.NewGuid()}"),
        ("PATCH", "/api/employees/role"),
    ];

    [OneTimeSetUp]
    public async Task SetUpAsync()
    {
        _seed = new TwoStudiosSeed();
        await _seed.SeedAsync();
        _factory = new ApiFactory();
        _manager = _factory.CreateClientFor(await AdmitAsync(Roles.Manager));
        _employee = _factory.CreateClientFor(await AdmitAsync(Roles.Employee));
    }

    [OneTimeTearDown]
    public async Task TearDownAsync()
    {
        _manager.Dispose();
        _employee.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<Guid> AdmitAsync(long roleId)
    {
        var userId = Guid.NewGuid();
        await using var db = PostgresFixture.CreateIdentityDbContext(new TenantContext());
        db.Users.Add(new User(userId, $"{userId:N}@test.pl", null, null));
        var studio = await db.Studios.FindAsync(_seed.StudioA.StudioId);
        await db.Entry(studio!).Collection(s => s.Members).LoadAsync();
        studio!.Admit(userId, roleId);
        await db.SaveChangesAsync();
        return userId;
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string url) =>
        client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url)
        {
            Content = method is "GET" or "DELETE" ? null : JsonContent.Create(new { })
        });

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("code", out var code) ? code.GetString() : null;

    [TestCaseSource(nameof(ManagementEndpoints))]
    public async Task StudioManagement_IsForManagersButNotEmployees((string Method, string Url) endpoint)
    {
        var asManager = await SendAsync(_manager, endpoint.Method, endpoint.Url);
        var asEmployee = await SendAsync(_employee, endpoint.Method, endpoint.Url);

        Assert.Multiple(() =>
        {
            Assert.That(asManager.StatusCode, Is.Not.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(asEmployee.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        });
    }

    [TestCaseSource(nameof(OwnerEndpoints))]
    public async Task StudioIdentityAndTeam_StayWithTheOwner((string Method, string Url) endpoint)
    {
        var asManager = await SendAsync(_manager, endpoint.Method, endpoint.Url);

        Assert.That(asManager.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Employees_StillDoTheDailyWork()
    {
        Assert.That((await _employee.GetAsync("/api/bookings")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await _employee.GetAsync("/api/clients")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await _employee.GetAsync("/api/inventory")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Manager_InvitesEmployees_ButNotOtherManagers()
    {
        var employee = await _manager.PostAsJsonAsync("/api/employees/invite",
            new { email = $"{Guid.NewGuid():N}@test.pl", roleId = Roles.Employee });
        var manager = await _manager.PostAsJsonAsync("/api/employees/invite",
            new { email = $"{Guid.NewGuid():N}@test.pl", roleId = Roles.Manager });

        Assert.Multiple(async () =>
        {
            Assert.That(employee.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(manager.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(await ProblemCodeAsync(manager), Is.EqualTo("ROLE_NOT_GRANTABLE"));
        });
    }
}
