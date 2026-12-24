using ChefLan.Commons.Auth;
using ChefLan.Logic.Identity.Contracts;
using ChefLan.Logic.Identity.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChefLan.Courses.API.Controllers.Admin;

[ApiController]
[Route("api/v1/admins/permissions")]
[Authorize(Policy = Permissions.StaffManage)]
[Produces("application/json")]
public sealed class AdminPermissionsController(IStaffAdminService staff) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<PermissionResponse>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<PermissionResponse>> List() => Ok(staff.ListPermissions());
}
