using ChefLan.Logic.Identity.Contracts;
using FluentValidation;

namespace ChefLan.Logic.Identity.Validators;

internal sealed class StaffGroupRequestValidator : AbstractValidator<StaffGroupRequest>
{
    public StaffGroupRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.PermissionCodes).NotNull();
        RuleForEach(x => x.PermissionCodes).NotEmpty().MaximumLength(60);
    }
}

internal sealed class CreateStaffRequestValidator : AbstractValidator<CreateStaffRequest>
{
    public CreateStaffRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.JobTitle).MaximumLength(120);
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.GroupIds).NotNull();
        RuleFor(x => x.TemporaryPassword).NotEmpty().MinimumLength(8).MaximumLength(128)
            .When(x => !string.IsNullOrEmpty(x.TemporaryPassword));
    }
}

internal sealed class UpdateStaffRequestValidator : AbstractValidator<UpdateStaffRequest>
{
    public UpdateStaffRequestValidator()
    {
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.JobTitle).MaximumLength(120);
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.GroupIds).NotNull();
        RuleFor(x => x.IsActive).NotNull();
    }
}

internal sealed class ResetStaffPasswordRequestValidator : AbstractValidator<ResetStaffPasswordRequest>
{
    public ResetStaffPasswordRequestValidator() =>
        RuleFor(x => x.TemporaryPassword).NotEmpty().MinimumLength(8).MaximumLength(128)
            .When(x => !string.IsNullOrEmpty(x.TemporaryPassword));
}
