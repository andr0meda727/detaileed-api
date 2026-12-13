using Identity.Application.Directory;
using IntegrationTests.Infrastructure;
using Shared.Infrastructure.Tenancy;
using Shared.Kernel.Time;

namespace IntegrationTests.Modules.Identity;

/// <summary>
/// Other modules look up the names and time zones of several studios at once, e.g. for a customer's visits.
/// </summary>
[TestFixture]
public class StudioSummariesDirectoryTests
{
    private TwoStudiosSeed _seed = null!;

    [OneTimeSetUp]
    public async Task SetUpAsync()
    {
        _seed = new TwoStudiosSeed();
        await _seed.SeedAsync();
    }

    [Test]
    public async Task FindSummaries_ReturnsEachStudioAskedFor_AndLeavesOutUnknownOnes()
    {
        await using var db = PostgresFixture.CreateIdentityDbContext(new TenantContext());
        var unknown = Guid.NewGuid();

        var summaries = await new StudioDirectory(db).FindSummariesAsync(
            [_seed.StudioA.StudioId, _seed.StudioB.StudioId, _seed.StudioA.StudioId, unknown]);

        Assert.That(summaries.Keys, Is.EquivalentTo(new[] { _seed.StudioA.StudioId, _seed.StudioB.StudioId }));
        var a = summaries[_seed.StudioA.StudioId];
        Assert.That(a.Id, Is.EqualTo(_seed.StudioA.StudioId));
        Assert.That(a.Name, Is.EqualTo($"Studio {_seed.StudioA.OwnerUserId:N}"));
        Assert.That(a.TimeZone, Is.EqualTo(TimeZones.Default));
    }

    [Test]
    public async Task FindSummaries_OfNoStudios_DoesNotQuery()
    {
        // A disposed context throws on any query
        var db = PostgresFixture.CreateIdentityDbContext(new TenantContext());
        await db.DisposeAsync();

        var summaries = await new StudioDirectory(db).FindSummariesAsync([]);

        Assert.That(summaries, Is.Empty);
    }
}
