using ChefLan.Commons.Results;
using ChefLan.Domain.Stock.Entities;
using ChefLan.Logic.Abstractions;
using ChefLan.Logic.Stock.Contracts;
using ChefLan.Logic.Stock.Errors;
using ChefLan.Logic.Stock.Interfaces;
using ChefLan.Logic.Stock.Mapping;

namespace ChefLan.Logic.Stock.Services;

internal sealed class ShiftService(IShiftRepository shifts, IUnitOfWork unitOfWork) : IShiftService
{
    public async Task<IReadOnlyList<ShiftResponse>> ListAsync(CancellationToken cancellationToken = default) =>
        (await shifts.ListAsync(cancellationToken)).Select(s => s.ToResponse()).ToList();

    public async Task<Result<ShiftResponse>> CreateAsync(
        ShiftRequest request,
        CancellationToken cancellationToken = default)
    {
        var shift = new Shift();
        var applied = await ApplyAsync(shift, request, cancellationToken);

        if (applied.IsFailure)
        {
            return applied.Error;
        }

        shifts.Add(shift);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return shift.ToResponse();
    }

    public async Task<Result<ShiftResponse>> UpdateAsync(
        long id,
        ShiftRequest request,
        CancellationToken cancellationToken = default)
    {
        var shift = await shifts.GetByIdAsync(id, cancellationToken);

        if (shift is null)
        {
            return StockErrors.ShiftNotFound(id);
        }

        var applied = await ApplyAsync(shift, request, cancellationToken);

        if (applied.IsFailure)
        {
            return applied.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return shift.ToResponse();
    }

    public async Task<Result> DeleteAsync(long id, CancellationToken cancellationToken = default)
    {
        var shift = await shifts.GetByIdAsync(id, cancellationToken);

        if (shift is null)
        {
            return Result.Failure(StockErrors.ShiftNotFound(id));
        }

        shifts.Remove(shift);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>The request has passed <c>ShiftRequestValidator</c>: both times parse and the end is later.</summary>
    private async Task<Result> ApplyAsync(Shift shift, ShiftRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        StockMappings.TryParseTime(request.StartTime, out var start);
        StockMappings.TryParseTime(request.EndTime, out var end);

        var others = (await shifts.ListAsync(cancellationToken)).Where(s => s.Id != shift.Id).ToList();

        if (others.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            return Result.Failure(StockErrors.ShiftNameTaken);
        }

        // Strict comparisons: one shift may start the minute another ends.
        if (others.Any(s => start < s.EndTime && s.StartTime < end))
        {
            return Result.Failure(StockErrors.ShiftOverlap);
        }

        shift.Name = name;
        shift.StartTime = start;
        shift.EndTime = end;

        return Result.Success();
    }
}
