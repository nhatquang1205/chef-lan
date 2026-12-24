using ChefLan.Domain.Identity.Entities;

namespace ChefLan.Logic.Identity.Interfaces;

/// <summary>Deleted groups are never returned.</summary>
public interface IStaffGroupRepository
{
    /// <summary>With permissions, ordered by name.</summary>
    Task<IReadOnlyList<StaffGroup>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>With permissions and members.</summary>
    Task<StaffGroup?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StaffGroup>> GetByIdsAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default);

    Task<bool> NameExistsAsync(string name, long? exceptId, CancellationToken cancellationToken = default);

    void Add(StaffGroup group);

    /// <summary>Soft-deletes the group and removes its memberships. Load it with <see cref="GetByIdAsync"/> first.</summary>
    void Remove(StaffGroup group);
}
