using ChefLan.Domain.Enums;

namespace ChefLan.Logic.Identity.Contracts;

public sealed record PermissionResponse(string Code, string Name, string Group, int Sort);

public sealed record StaffGroupRequest(string Name, string? Description, IReadOnlyList<string> PermissionCodes);

public sealed record StaffGroupResponse(
    long Id,
    string Name,
    string? Description,
    IReadOnlyList<string> PermissionCodes);

public sealed record StaffListQuery(string? Q, bool? IsActive, long? GroupId, int Page = 1, int PageSize = 20);

public sealed record CreateStaffRequest(
    string Email,
    string DisplayName,
    string? JobTitle,
    UserRole Role,
    IReadOnlyList<long> GroupIds,
    string? TemporaryPassword);

/// <summary><c>IsActive</c> is nullable so that leaving it out is a 400, not a silent deactivation.</summary>
public sealed record UpdateStaffRequest(
    string DisplayName,
    string? JobTitle,
    UserRole Role,
    IReadOnlyList<long> GroupIds,
    bool? IsActive);

public sealed record ResetStaffPasswordRequest(string? TemporaryPassword);

public sealed record StaffGroupSummary(long Id, string Name);

public sealed record StaffAdminResponse(
    long Id,
    string Email,
    string DisplayName,
    string? JobTitle,
    UserRole Role,
    bool IsActive,
    bool MustChangePassword,
    DateTime? LastLoginAt,
    IReadOnlyList<StaffGroupSummary> Groups);
