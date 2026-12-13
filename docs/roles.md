# Studio roles

Every studio member has one role (`identity.role`, IDs in `Identity.Domain.Studios.Roles`). The tenant middleware
puts the caller's role for the resolved studio into the `role` claim, and two policies read it:

- `Policies.OwnerOrManager`: owner or manager.
- `Policies.OwnerOnly`: owner.

Endpoints without either policy are open to every member (`staff` in [api-reference.md](api-reference.md)).

| Role | For | May do |
|---|---|---|
| Employee (3) | The daily work | Bookings (create, edit, complete, cancel), booking requests, clients and vehicles (add, edit), stock deliveries and stocktakes, consumption corrections, chat. Reads everything the studio's work needs. |
| Manager (2) | Running the studio | Everything an employee does, plus: the price list (services), bays, opening hours and closures, the product catalogue (items, categories, recipes, size factors), deleting bookings, clients and vehicles, the bookings report, seeing the team and inviting **employees**. |
| Owner (1) | The business | Everything a manager does, plus: the studio's details and time zone, the public listing, inviting managers, changing roles and removing people. |

Rules that need more than a policy live in the handler or the domain: a manager may invite only employees
(`Roles.CanInvite`, `ROLE_NOT_GRANTABLE`), and nobody can change or remove the owner.

Creating a studio is not a studio role: any signed-in user may open one (at most 10 owned, `STUDIO_LIMIT_REACHED`)
and becomes its owner.

The dashboard mirrors this with `canManageStudio` and `isOwnerRole` (`shared/lib/studioRole.ts`) to hide what the
API would refuse. `StaffRoleEndpointTests` checks the split endpoint by endpoint; a new endpoint that should not be
open to every member gets a policy and a line there.
