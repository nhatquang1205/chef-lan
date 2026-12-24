using ChefLan.Commons.Pagination;
using ChefLan.DB.Contexts;
using ChefLan.Domain.Identity.Entities;
using ChefLan.Logic.Identity.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ChefLan.Infrastructure.Repositories.Identity;

/// <summary>
/// Reads are tracked on purpose: the login path updates failed_login_count, locked_until and
/// last_login_at on the returned entity. The soft-delete query filter means only live
/// accounts are found, and email is citext so the match is case-insensitive.
/// </summary>
internal sealed class UserRepository(CoursesDbContext context) : IUserRepository
{
    public Task<User?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        context.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default) =>
        context.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

    public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken = default) =>
        context.Users.AnyAsync(u => u.Email == email, cancellationToken);

    public Task<User?> GetWithGroupsAsync(long id, CancellationToken cancellationToken = default) =>
        context.Users
            .Include(u => u.Groups).ThenInclude(m => m.Group)
            .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public async Task<IReadOnlyList<StaffGroup>> ListGroupsAsync(
        long userId,
        CancellationToken cancellationToken = default) =>
        await context.StaffGroups
            .AsNoTracking()
            .Include(g => g.Permissions)
            .Where(g => g.Members.Any(m => m.UserId == userId))
            .ToListAsync(cancellationToken);

    public async Task<PagedResult<User>> ListAsync(
        PagedRequest request,
        string? search,
        bool? isActive,
        long? groupId,
        CancellationToken cancellationToken = default)
    {
        var query = context.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = LikePattern.Contains(search);
            query = query.Where(u =>
                EF.Functions.ILike(u.DisplayName, pattern, LikePattern.EscapeCharacter)
                || EF.Functions.ILike(u.Email, pattern, LikePattern.EscapeCharacter));
        }

        if (isActive is { } active)
        {
            query = query.Where(u => u.IsActive == active);
        }

        if (groupId is { } group)
        {
            query = query.Where(u => u.Groups.Any(m => m.GroupId == group));
        }

        var total = await query.CountAsync(cancellationToken);

        if (total == 0)
        {
            return PagedResult<User>.Empty(request.Page, request.PageSize);
        }

        var items = await query
            .Include(u => u.Groups).ThenInclude(m => m.Group)
            .OrderByDescending(u => u.CreatedAt)
            .ThenByDescending(u => u.Id)
            .Skip(request.Skip)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        return PagedResult<User>.Create(items, request.Page, request.PageSize, total);
    }

    public void Add(User user) => context.Users.Add(user);
}
