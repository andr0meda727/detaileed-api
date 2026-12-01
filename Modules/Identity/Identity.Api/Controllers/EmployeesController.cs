using Identity.Application;
using Identity.Application.Employees.ChangeEmployeeRole;
using Identity.Application.Employees.GetEmployees;
using Identity.Application.Employees.InviteEmployee;
using Identity.Application.Employees.RemoveEmployee;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Api.Authorization;
using Shared.Api.Errors;

namespace Identity.Api.Controllers;

/// <summary>
/// The studio's staff. Owners and managers see the team and invite (managers only employees, checked by the
/// handler); removing people and changing roles stays with the owner.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = Policies.OwnerOrManager)]
public class EmployeesController(ISender sender) : ControllerBase
{
    [HttpPost("invite")]
    public async Task<IActionResult> InviteEmployee(
        InviteEmployeeRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new InviteEmployeeCommand(request), cancellationToken);

        return result.Success
            ? Ok(new { message = "Zaproszenie zostało wysłane pomyślnie!" })
            : this.ToProblem(result.Error!);
    }

    [HttpGet]
    public async Task<ActionResult<List<StudioEmployeeDto>>> GetAllEmployees(
        CancellationToken cancellationToken)
    {
        return await sender.Send(new GetEmployeesQuery(), cancellationToken);
    }

    [HttpDelete("{userId:guid}")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<IActionResult> RemoveEmployee(
        Guid userId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new RemoveEmployeeCommand(userId), cancellationToken);

        return result.Success ? NoContent() : this.ToProblem(result.Error!);
    }

    [HttpPatch("role")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<IActionResult> ChangeEmployeeRole(
        ChangeEmployeeRoleRequest request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ChangeEmployeeRoleCommand(request), cancellationToken);

        return result.Success
            ? Ok(new { message = "Rola pracownika została zmieniona." })
            : this.ToProblem(result.Error!);
    }
}
