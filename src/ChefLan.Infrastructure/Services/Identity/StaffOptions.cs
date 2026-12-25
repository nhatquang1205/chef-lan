using ChefLan.Logic.Identity.Interfaces;

namespace ChefLan.Infrastructure.Services.Identity;

public sealed class StaffOptions : IStaffPasswordSettings
{
    public const string SectionName = "Staff";

    public string? DefaultTemporaryPassword { get; set; }
}
