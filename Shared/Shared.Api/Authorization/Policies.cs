namespace Shared.Api.Authorization;

/// <summary>
/// Names of the host's authorization policies, so any module can require them without referencing the module
/// that defines them (Identity registers both). See docs/roles.md for which role may do what.
/// </summary>
public static class Policies
{
    /// <summary>
    /// The caller owns the current studio: its identity (details, time zone, public listing) and its team.
    /// </summary>
    public const string OwnerOnly = "OwnerOnly";

    /// <summary>
    /// The caller owns or manages the current studio: its setup (services, prices, bays, opening hours,
    /// inventory catalogue), deleting records, reports and inviting employees. Plain employees do the daily work.
    /// </summary>
    public const string OwnerOrManager = "OwnerOrManager";
}
