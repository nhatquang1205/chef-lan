using ChefLan.DB.Contexts;
using ChefLan.Domain.Identity.Entities;
using ChefLan.Logic.Identity.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ChefLan.Infrastructure.Repositories.Identity;

internal sealed class StaffGroupRepository(CoursesDbContext context) : IStaffGroupRepository
{
    public async Task<IReadOnlyList<StaffGroup>> ListAsync(CancellationToken cancellationToken = default) =>
        await context.StaffGroups
            .AsNoTracking()
            .Include(g => g.Permissions)
            .OrderBy(g => g.Name)
            .ToListAsync(cancellationToken);

    public Task<StaffGroup?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        context.StaffGroups
            .Include(g => g.Permissions)
            .Include(g => g.Members)
            .AsSplitQuery()
            .FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public async Task<IReadOnlyList<StaffGroup>> GetByIdsAsync(
        IReadOnlyCollection<long> ids,
        CancellationToken cancellationToken = default) =>
        await context.StaffGroups.Where(g => ids.Contains(g.Id)).ToListAsync(cancellationToken);

    public Task<bool> NameExistsAsync(string name, long? exceptId, CancellationToken cancellationToken = default) =>
        context.StaffGroups.AnyAsync(g => g.Name == name && g.Id != exceptId, cancellationToken);

    public void Add(StaffGroup group) => context.StaffGroups.Add(group);

    public void Remove(StaffGroup group)
    {
        context.UserStaffGroups.RemoveRange(group.Members);
        context.StaffGroups.Remove(group);
    }
}
