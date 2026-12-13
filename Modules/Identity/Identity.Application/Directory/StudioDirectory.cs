using Identity.Application.Abstractions;
using Identity.Contracts;
using Identity.Domain.Studios;
using Microsoft.EntityFrameworkCore;

namespace Identity.Application.Directory;

public sealed class StudioDirectory(IIdentityDbContext db) : IStudioDirectory
{
    public async Task<string?> FindTimeZoneAsync(Guid studioId, CancellationToken cancellationToken = default)
    {
        return await db.Studios.AsNoTracking()
            .Where(s => s.Id == studioId)
            .Select(s => s.TimeZone)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetOwnerEmailsAsync(Guid studioId, CancellationToken cancellationToken = default)
    {
        return await (
                from member in db.Members.AsNoTracking()
                join user in db.Users on member.UserId equals user.Id
                where member.StudioId == studioId && member.IsActive && member.RoleId == Roles.Owner
                orderby user.Email
                select user.Email)
            .ToListAsync(cancellationToken);
    }

    public async Task<StudioDetails?> FindDetailsAsync(Guid studioId, CancellationToken cancellationToken = default)
    {
        return await db.Studios.AsNoTracking()
            .Where(s => s.Id == studioId)
            .Select(s => new StudioDetails(s.Name, s.Phone, s.Address, s.City, s.Latitude, s.Longitude))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, StudioSummary>> FindSummariesAsync(
        IReadOnlyCollection<Guid> studioIds, CancellationToken cancellationToken = default)
    {
        if (studioIds.Count == 0) return new Dictionary<Guid, StudioSummary>();

        var ids = studioIds.Distinct().ToList();
        return await db.Studios.AsNoTracking()
            .Where(s => ids.Contains(s.Id))
            .Select(s => new StudioSummary(s.Id, s.Name, s.TimeZone))
            .ToDictionaryAsync(s => s.Id, cancellationToken);
    }

    public async Task<bool> IsActiveMemberAsync(Guid studioId, Guid userId, CancellationToken cancellationToken = default)
    {
        return await db.Members.AnyAsync(m => m.StudioId == studioId && m.UserId == userId && m.IsActive, cancellationToken);
    }
}
