using ChefLan.Domain.Stock.Entities;

namespace ChefLan.Logic.Stock.Interfaces;

public interface IShiftRepository
{
    /// <summary>By start time.</summary>
    Task<IReadOnlyList<Shift>> ListAsync(CancellationToken cancellationToken = default);

    Task<Shift?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

    void Add(Shift shift);

    void Remove(Shift shift);
}
