using ChefLan.Commons.Pagination;
using ChefLan.Domain.Identity.Entities;

namespace ChefLan.Logic.Identity.Interfaces;

/// <summary>
/// Port for internal STAFF accounts. Returns entities and paged results — never IQueryable,
/// which would leak EF Core into the application layer.
/// </summary>
public interface IUserRepository
{
    Task<User?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

    Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);

    Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>With group memberships, tracked.</summary>
    Task<User?> GetWithGroupsAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>The live groups the user is in, with their permissions.</summary>
    Task<IReadOnlyList<StaffGroup>> ListGroupsAsync(long userId, CancellationToken cancellationToken = default);

    /// <summary>Newest first, with group memberships. <paramref name="search"/> matches name or email.</summary>
    Task<PagedResult<User>> ListAsync(
        PagedRequest request,
        string? search,
        bool? isActive,
        long? groupId,
        CancellationToken cancellationToken = default);

    void Add(User user);
}
