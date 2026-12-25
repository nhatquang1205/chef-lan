using ChefLan.Commons.Auth;
using ChefLan.Commons.Pagination;
using ChefLan.Commons.Results;
using ChefLan.Commons.Time;
using ChefLan.Domain.Enums;
using ChefLan.Domain.Identity.Entities;
using ChefLan.Logic.Abstractions;
using ChefLan.Logic.Identity.Contracts;
using ChefLan.Logic.Identity.Errors;
using ChefLan.Logic.Identity.Interfaces;
using ChefLan.Logic.Identity.Mapping;

namespace ChefLan.Logic.Identity.Services;

internal sealed class StaffAdminService(
    IUserRepository users,
    IStaffGroupRepository groups,
    IUserRefreshTokenRepository refreshTokens,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IStaffPasswordSettings passwordSettings,
    IClock clock) : IStaffAdminService
{
    public IReadOnlyList<PermissionResponse> ListPermissions() =>
        Permissions.All.Select(p => new PermissionResponse(p.Code, p.Name, p.Group, p.Sort)).ToList();

    public async Task<IReadOnlyList<StaffGroupResponse>> ListGroupsAsync(CancellationToken cancellationToken = default) =>
        (await groups.ListAsync(cancellationToken)).Select(g => g.ToResponse()).ToList();

    public async Task<Result<StaffGroupResponse>> GetGroupAsync(long id, CancellationToken cancellationToken = default)
    {
        var group = await groups.GetByIdAsync(id, cancellationToken);

        return group is null ? IdentityErrors.GroupNotFound(id) : group.ToResponse();
    }

    public async Task<Result<StaffGroupResponse>> CreateGroupAsync(
        StaffGroupRequest request,
        CancellationToken cancellationToken = default)
    {
        var name = request.Name.Trim();
        var codes = request.PermissionCodes.ToHashSet();

        if (await ValidateGroupAsync(name, codes, null, cancellationToken) is { } error)
        {
            return error;
        }

        var group = new StaffGroup
        {
            Name = name,
            Description = Clean(request.Description),
            Permissions = codes.Select(c => new StaffGroupPermission { PermissionCode = c }).ToList(),
        };

        groups.Add(group);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return group.ToResponse();
    }

    public async Task<Result<StaffGroupResponse>> UpdateGroupAsync(
        long id,
        StaffGroupRequest request,
        CancellationToken cancellationToken = default)
    {
        var group = await groups.GetByIdAsync(id, cancellationToken);

        if (group is null)
        {
            return IdentityErrors.GroupNotFound(id);
        }

        var name = request.Name.Trim();
        var codes = request.PermissionCodes.ToHashSet();

        if (await ValidateGroupAsync(name, codes, id, cancellationToken) is { } error)
        {
            return error;
        }

        group.Name = name;
        group.Description = Clean(request.Description);

        foreach (var removed in group.Permissions.Where(p => !codes.Contains(p.PermissionCode)).ToList())
        {
            group.Permissions.Remove(removed);
        }

        foreach (var added in codes.Except(group.Permissions.Select(p => p.PermissionCode)).ToList())
        {
            group.Permissions.Add(new StaffGroupPermission { GroupId = group.Id, PermissionCode = added });
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return group.ToResponse();
    }

    public async Task<Result> DeleteGroupAsync(long id, CancellationToken cancellationToken = default)
    {
        var group = await groups.GetByIdAsync(id, cancellationToken);

        if (group is null)
        {
            return Result.Failure(IdentityErrors.GroupNotFound(id));
        }

        groups.Remove(group);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<PagedResult<StaffAdminResponse>> ListStaffAsync(
        StaffListQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = await users.ListAsync(
            new PagedRequest { Page = query.Page, PageSize = query.PageSize },
            Clean(query.Q),
            query.IsActive,
            query.GroupId,
            cancellationToken);

        return PagedResult<StaffAdminResponse>.Create(
            page.Items.Select(u => u.ToAdminResponse()).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<Result<StaffAdminResponse>> GetStaffAsync(long id, CancellationToken cancellationToken = default)
    {
        var user = await users.GetWithGroupsAsync(id, cancellationToken);

        return user is null ? IdentityErrors.UserNotFound(id) : user.ToAdminResponse();
    }

    public async Task<Result<StaffAdminResponse>> CreateStaffAsync(
        long actorId,
        CreateStaffRequest request,
        CancellationToken cancellationToken = default)
    {
        var actor = await users.GetByIdAsync(actorId, cancellationToken);

        if (actor is not { IsActive: true })
        {
            return IdentityErrors.AccountInactive;
        }

        if (request.Role == UserRole.Admin && actor.Role != UserRole.Admin)
        {
            return IdentityErrors.AdminOnly;
        }

        var email = request.Email.Trim().ToLowerInvariant();

        if (await users.EmailExistsAsync(email, cancellationToken))
        {
            return IdentityErrors.EmailTaken(email);
        }

        var assigned = await FindGroupsAsync(request.GroupIds, cancellationToken);

        if (assigned.IsFailure)
        {
            return assigned.Error;
        }

        var password = TemporaryPasswordOrDefault(request.TemporaryPassword);

        if (password is null)
        {
            return IdentityErrors.DefaultPasswordNotSet;
        }

        var user = new User
        {
            Email = email,
            PasswordHash = passwordHasher.Hash(password),
            DisplayName = request.DisplayName.Trim(),
            JobTitle = Clean(request.JobTitle),
            Role = request.Role,
            MustChangePassword = true,
            Groups = assigned.Value.Select(g => new UserStaffGroup { GroupId = g.Id, Group = g }).ToList(),
        };

        users.Add(user);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return user.ToAdminResponse();
    }

    public async Task<Result<StaffAdminResponse>> UpdateStaffAsync(
        long actorId,
        long id,
        UpdateStaffRequest request,
        CancellationToken cancellationToken = default)
    {
        var actor = await users.GetByIdAsync(actorId, cancellationToken);

        if (actor is not { IsActive: true })
        {
            return IdentityErrors.AccountInactive;
        }

        var user = await users.GetWithGroupsAsync(id, cancellationToken);

        if (user is null)
        {
            return IdentityErrors.UserNotFound(id);
        }

        if ((user.Role == UserRole.Admin || request.Role == UserRole.Admin) && actor.Role != UserRole.Admin)
        {
            return IdentityErrors.AdminOnly;
        }

        var isActive = request.IsActive!.Value;

        if (user.Id == actor.Id && (!isActive || request.Role != user.Role))
        {
            return IdentityErrors.CannotChangeSelf;
        }

        var assigned = await FindGroupsAsync(request.GroupIds, cancellationToken);

        if (assigned.IsFailure)
        {
            return assigned.Error;
        }

        user.DisplayName = request.DisplayName.Trim();
        user.JobTitle = Clean(request.JobTitle);
        user.Role = request.Role;
        user.IsActive = isActive;

        var wanted = assigned.Value.Select(g => g.Id).ToHashSet();

        foreach (var removed in user.Groups.Where(m => !wanted.Contains(m.GroupId)).ToList())
        {
            user.Groups.Remove(removed);
        }

        foreach (var added in assigned.Value.Where(g => user.Groups.All(m => m.GroupId != g.Id)).ToList())
        {
            user.Groups.Add(new UserStaffGroup { UserId = user.Id, GroupId = added.Id, Group = added });
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (!isActive)
        {
            await refreshTokens.RevokeAllForUserAsync(user.Id, clock.UtcNow, cancellationToken);
        }

        return user.ToAdminResponse();
    }

    public async Task<Result> ResetPasswordAsync(
        long actorId,
        long id,
        ResetStaffPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        var actor = await users.GetByIdAsync(actorId, cancellationToken);

        if (actor is not { IsActive: true })
        {
            return Result.Failure(IdentityErrors.AccountInactive);
        }

        var user = await users.GetByIdAsync(id, cancellationToken);

        if (user is null)
        {
            return Result.Failure(IdentityErrors.UserNotFound(id));
        }

        if (user.Role == UserRole.Admin && actor.Role != UserRole.Admin)
        {
            return Result.Failure(IdentityErrors.AdminOnly);
        }

        var password = TemporaryPasswordOrDefault(request.TemporaryPassword);

        if (password is null)
        {
            return Result.Failure(IdentityErrors.DefaultPasswordNotSet);
        }

        user.PasswordHash = passwordHasher.Hash(password);
        user.MustChangePassword = true;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await refreshTokens.RevokeAllForUserAsync(user.Id, clock.UtcNow, cancellationToken);

        return Result.Success();
    }

    private async Task<Error?> ValidateGroupAsync(
        string name,
        IReadOnlySet<string> codes,
        long? id,
        CancellationToken cancellationToken)
    {
        var unknown = codes.FirstOrDefault(c => Permissions.All.All(p => p.Code != c));

        if (unknown is not null)
        {
            return IdentityErrors.UnknownPermission(unknown);
        }

        return await groups.NameExistsAsync(name, id, cancellationToken) ? IdentityErrors.GroupNameTaken(name) : null;
    }

    private async Task<Result<IReadOnlyList<StaffGroup>>> FindGroupsAsync(
        IReadOnlyList<long> ids,
        CancellationToken cancellationToken)
    {
        var distinct = ids.Distinct().ToList();
        var found = await groups.GetByIdsAsync(distinct, cancellationToken);

        return found.Count == distinct.Count
            ? Result.Success(found)
            : IdentityErrors.UnknownGroup;
    }

    private string? TemporaryPasswordOrDefault(string? sent)
    {
        var password = string.IsNullOrEmpty(sent) ? passwordSettings.DefaultTemporaryPassword : sent;

        return string.IsNullOrEmpty(password) ? null : password;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
