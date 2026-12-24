using ChefLan.Commons.Auth;
using ChefLan.Courses.API.Infrastructure;
using ChefLan.Logic.Identity.Contracts;
using ChefLan.Logic.Identity.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Courses.API.Controllers.Admin;

[ApiController]
[Route("api/v1/admins/staff-groups")]
[Authorize(Policy = Permissions.StaffManage)]
[Produces("application/json")]
public sealed class AdminStaffGroupsController(IStaffAdminService staff) : ControllerBase
{
    private const string GetRouteName = "AdminGetStaffGroup";

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<StaffGroupResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<StaffGroupResponse>>> List(CancellationToken cancellationToken) =>
        Ok(await staff.ListGroupsAsync(cancellationToken));

    [HttpGet("{id:long}", Name = GetRouteName)]
    public async Task<ActionResult<StaffGroupResponse>> Get(long id, CancellationToken cancellationToken) =>
        (await staff.GetGroupAsync(id, cancellationToken)).ToActionResult(this);

    [HttpPost]
    [ProducesResponseType(typeof(StaffGroupResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<StaffGroupResponse>> Create(
        StaffGroupRequest request,
        CancellationToken cancellationToken)
    {
        var result = await staff.CreateGroupAsync(request, cancellationToken);

        return result.ToCreatedResult(this, GetRouteName, new { id = result.IsSuccess ? result.Value.Id : 0 });
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<StaffGroupResponse>> Update(
        long id,
        StaffGroupRequest request,
        CancellationToken cancellationToken) =>
        (await staff.UpdateGroupAsync(id, request, cancellationToken)).ToActionResult(this);

    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Delete(long id, CancellationToken cancellationToken) =>
        (await staff.DeleteGroupAsync(id, cancellationToken)).ToActionResult(this);
}
