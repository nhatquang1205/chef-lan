using ChefLan.Commons.Pagination;
using ChefLan.Commons.Results;
using ChefLan.Logic.Identity.Contracts;

namespace ChefLan.Logic.Identity.Interfaces;

/// <summary>
/// Staff accounts and permission groups. <c>actorId</c> is the signed-in staff member: only an Admin may
/// create or touch an Admin, and nobody may deactivate themselves or change their own role.
/// </summary>
public interface IStaffAdminService
{
    IReadOnlyList<PermissionResponse> ListPermissions();

    Task<IReadOnlyList<StaffGroupResponse>> ListGroupsAsync(CancellationToken cancellationToken = default);

    Task<Result<StaffGroupResponse>> GetGroupAsync(long id, CancellationToken cancellationToken = default);

    Task<Result<StaffGroupResponse>> CreateGroupAsync(StaffGroupRequest request, CancellationToken cancellationToken = default);

    Task<Result<StaffGroupResponse>> UpdateGroupAsync(
        long id, StaffGroupRequest request, CancellationToken cancellationToken = default);

    Task<Result> DeleteGroupAsync(long id, CancellationToken cancellationToken = default);

    Task<PagedResult<StaffAdminResponse>> ListStaffAsync(StaffListQuery query, CancellationToken cancellationToken = default);

    Task<Result<StaffAdminResponse>> GetStaffAsync(long id, CancellationToken cancellationToken = default);

    Task<Result<StaffAdminResponse>> CreateStaffAsync(
        long actorId, CreateStaffRequest request, CancellationToken cancellationToken = default);

    Task<Result<StaffAdminResponse>> UpdateStaffAsync(
        long actorId, long id, UpdateStaffRequest request, CancellationToken cancellationToken = default);

    Task<Result> ResetPasswordAsync(
        long actorId, long id, ResetStaffPasswordRequest request, CancellationToken cancellationToken = default);
}
