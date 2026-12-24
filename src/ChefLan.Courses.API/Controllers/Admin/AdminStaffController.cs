using ChefLan.Commons.Auth;
using ChefLan.Commons.Pagination;
using ChefLan.Courses.API.Infrastructure;
using ChefLan.Logic.Identity.Contracts;
using ChefLan.Logic.Identity.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Courses.API.Controllers.Admin;

[ApiController]
[Route("api/v1/admins/staff")]
[Authorize(Policy = Permissions.StaffManage)]
[Produces("application/json")]
public sealed class AdminStaffController(IStaffAdminService staff, ICurrentUser currentUser) : ControllerBase
{
    private const string GetRouteName = "AdminGetStaff";

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<StaffAdminResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<StaffAdminResponse>>> List(
        [FromQuery] string? q,
        [FromQuery] bool? isActive,
        [FromQuery] long? groupId,
        CancellationToken cancellationToken,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20) =>
        Ok(await staff.ListStaffAsync(new StaffListQuery(q, isActive, groupId, page, pageSize), cancellationToken));

    [HttpGet("{id:long}", Name = GetRouteName)]
    public async Task<ActionResult<StaffAdminResponse>> Get(long id, CancellationToken cancellationToken) =>
        (await staff.GetStaffAsync(id, cancellationToken)).ToActionResult(this);

    [HttpPost]
    [ProducesResponseType(typeof(StaffAdminResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<StaffAdminResponse>> Create(
        CreateStaffRequest request,
        CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetStaffId(out var actorId))
        {
            return Unauthorized();
        }

        var result = await staff.CreateStaffAsync(actorId, request, cancellationToken);

        return result.ToCreatedResult(this, GetRouteName, new { id = result.IsSuccess ? result.Value.Id : 0 });
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<StaffAdminResponse>> Update(
        long id,
        UpdateStaffRequest request,
        CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetStaffId(out var actorId))
        {
            return Unauthorized();
        }

        return (await staff.UpdateStaffAsync(actorId, id, request, cancellationToken)).ToActionResult(this);
    }

    /// <summary>The account must change it at next sign-in; every session is ended.</summary>
    [HttpPost("{id:long}/reset-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> ResetPassword(
        long id,
        ResetStaffPasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (!currentUser.TryGetStaffId(out var actorId))
        {
            return Unauthorized();
        }

        return (await staff.ResetPasswordAsync(actorId, id, request, cancellationToken)).ToActionResult(this);
    }
}
