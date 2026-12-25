using ChefLan.Commons.Auth;
using ChefLan.Commons.Pagination;
using ChefLan.Domain.Enums;
using ChefLan.Domain.Identity.Entities;
using ChefLan.Logic.Identity.Contracts;
using ChefLan.Logic.Identity.Errors;
using ChefLan.Logic.Identity.Interfaces;
using ChefLan.Logic.Identity.Services;
using ChefLan.Logic.Identity.Validators;

namespace ChefLan.Logic.Tests;

public sealed class StaffAdminServiceTests
{
    private const string DefaultPassword = "default-pass-1";

    private readonly FakeStaff _staff = new();
    private readonly FakePasswordSettings _passwordSettings = new() { DefaultTemporaryPassword = DefaultPassword };
    private readonly BCryptPasswordHasher _hasher = new();
    private readonly StaffAdminService _service;
    private readonly User _admin;
    private readonly User _manager;

    public StaffAdminServiceTests()
    {
        _service = new StaffAdminService(
            _staff, _staff, _staff, new FakeUnitOfWork(new FakeWorld()), _hasher, _passwordSettings, new FakeClock(new FakeWorld()));
        _admin = _staff.AddUser(1, "admin@example.com", UserRole.Admin);
        _manager = _staff.AddUser(2, "manager@example.com", UserRole.Staff);
    }

    private static CreateStaffRequest Create(string email, UserRole role = UserRole.Staff, params long[] groups) =>
        new(email, "Baker", null, role, groups, "temporary-pass-1");

    private static UpdateStaffRequest Update(User user, UserRole? role = null, bool isActive = true) =>
        new(user.DisplayName, null, role ?? user.Role, [], isActive);

    [Fact]
    public void Effective_permissions_are_the_union_of_live_groups()
    {
        var bakers = FakeStaff.Group(1, "Bakers", Permissions.StockProductionWrite);
        var sellers = FakeStaff.Group(2, "Sellers", Permissions.StockShiftOperate, Permissions.StockProductionWrite);
        var deleted = FakeStaff.Group(3, "Old", Permissions.OrdersManage);
        deleted.IsDeleted = true;

        Assert.Equal(
            [Permissions.StockProductionWrite, Permissions.StockShiftOperate],
            EffectivePermissions.Of(UserRole.Staff, [sellers, bakers, deleted]));
        Assert.Empty(EffectivePermissions.Of(UserRole.Staff, []));
        Assert.Equal(Permissions.All.Count, EffectivePermissions.Of(UserRole.Admin, []).Count);
    }

    [Fact]
    public async Task Only_an_admin_may_create_edit_or_reset_an_admin()
    {
        var created = await _service.CreateStaffAsync(_manager.Id, Create("new@example.com", UserRole.Admin));
        var promoted = await _service.UpdateStaffAsync(_manager.Id, _manager.Id, Update(_manager, UserRole.Admin));
        var deactivated = await _service.UpdateStaffAsync(_manager.Id, _admin.Id, Update(_admin, isActive: false));
        var reset = await _service.ResetPasswordAsync(_manager.Id, _admin.Id, new("temporary-pass-1"));

        Assert.Equal(IdentityErrors.AdminOnly, created.Error);
        Assert.Equal(IdentityErrors.AdminOnly, promoted.Error);
        Assert.Equal(IdentityErrors.AdminOnly, deactivated.Error);
        Assert.Equal(IdentityErrors.AdminOnly, reset.Error);
        Assert.True((await _service.CreateStaffAsync(_admin.Id, Create("boss@example.com", UserRole.Admin))).IsSuccess);
    }

    [Fact]
    public async Task Nobody_deactivates_themselves_or_changes_their_own_role()
    {
        var deactivate = await _service.UpdateStaffAsync(_admin.Id, _admin.Id, Update(_admin, isActive: false));
        var demote = await _service.UpdateStaffAsync(_admin.Id, _admin.Id, Update(_admin, UserRole.Staff));

        Assert.Equal(IdentityErrors.CannotChangeSelf, deactivate.Error);
        Assert.Equal(IdentityErrors.CannotChangeSelf, demote.Error);
        Assert.True((await _service.UpdateStaffAsync(_admin.Id, _admin.Id, Update(_admin))).IsSuccess);
    }

    [Fact]
    public async Task Created_account_must_change_its_password_and_email_is_unique()
    {
        var group = _staff.AddGroup(10, "Bakers", Permissions.StockProductionWrite);

        var created = await _service.CreateStaffAsync(_admin.Id, Create(" Baker@Example.com ", groups: [group.Id, group.Id]));

        Assert.True(created.Value.MustChangePassword);
        Assert.Equal("baker@example.com", created.Value.Email);
        Assert.Equal([new StaffGroupSummary(10, "Bakers")], created.Value.Groups);
        Assert.Equal(
            "identity.email_taken",
            (await _service.CreateStaffAsync(_admin.Id, Create("baker@example.com"))).Error.Code);
        Assert.Equal(
            IdentityErrors.UnknownGroup,
            (await _service.CreateStaffAsync(_admin.Id, Create("other@example.com", groups: [99]))).Error);
    }

    [Fact]
    public async Task Deactivating_or_resetting_revokes_refresh_tokens()
    {
        await _service.UpdateStaffAsync(_admin.Id, _manager.Id, Update(_manager, isActive: false));
        await _service.ResetPasswordAsync(_admin.Id, _manager.Id, new("temporary-pass-1"));

        Assert.Equal([_manager.Id, _manager.Id], _staff.Revoked);
        Assert.True(_manager.MustChangePassword);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Create_and_reset_without_a_password_use_the_default(string? sent)
    {
        var created = await _service.CreateStaffAsync(
            _admin.Id, Create("baker@example.com") with { TemporaryPassword = sent });
        var reset = await _service.ResetPasswordAsync(_admin.Id, _manager.Id, new(sent));

        var user = await _staff.GetByIdAsync(created.Value.Id);
        Assert.True(_hasher.Verify(DefaultPassword, user!.PasswordHash));
        Assert.True(user.MustChangePassword);
        Assert.True(reset.IsSuccess);
        Assert.True(_hasher.Verify(DefaultPassword, _manager.PasswordHash));
        Assert.True(_manager.MustChangePassword);
    }

    [Fact]
    public async Task A_sent_password_wins_over_the_default()
    {
        var created = await _service.CreateStaffAsync(_admin.Id, Create("baker@example.com"));
        await _service.ResetPasswordAsync(_admin.Id, _manager.Id, new("temporary-pass-2"));

        var user = await _staff.GetByIdAsync(created.Value.Id);
        Assert.True(_hasher.Verify("temporary-pass-1", user!.PasswordHash));
        Assert.True(_hasher.Verify("temporary-pass-2", _manager.PasswordHash));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Without_a_password_or_a_default_nothing_is_written(string? configured)
    {
        _passwordSettings.DefaultTemporaryPassword = configured;

        var created = await _service.CreateStaffAsync(
            _admin.Id, Create("baker@example.com") with { TemporaryPassword = null });
        var reset = await _service.ResetPasswordAsync(_admin.Id, _manager.Id, new(null));

        Assert.Equal(IdentityErrors.DefaultPasswordNotSet, created.Error);
        Assert.Equal(IdentityErrors.DefaultPasswordNotSet, reset.Error);
        Assert.False(await _staff.EmailExistsAsync("baker@example.com"));
        Assert.Equal("x", _manager.PasswordHash);
        Assert.False(_manager.MustChangePassword);
        Assert.Empty(_staff.Revoked);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("a", false)]
    [InlineData("1234567", false)]
    [InlineData("        ", false)]
    [InlineData("12345678", true)]
    public void Temporary_password_is_optional_but_checked_when_sent(string? password, bool valid)
    {
        var create = new CreateStaffRequestValidator().Validate(Create("baker@example.com") with { TemporaryPassword = password });
        var reset = new ResetStaffPasswordRequestValidator().Validate(new ResetStaffPasswordRequest(password));

        Assert.Equal(valid, create.IsValid);
        Assert.Equal(valid, reset.IsValid);
    }

    [Fact]
    public async Task Group_names_are_unique_and_codes_must_exist()
    {
        _staff.AddGroup(10, "Bakers");

        var duplicate = await _service.CreateGroupAsync(new("Bakers", null, []));
        var unknown = await _service.CreateGroupAsync(new("Sellers", null, ["stock.nothing"]));
        var created = await _service.CreateGroupAsync(
            new("Sellers", null, [Permissions.StockReportsRead, Permissions.StockShiftOperate]));

        Assert.Equal("identity.group_name_taken", duplicate.Error.Code);
        Assert.Equal("identity.unknown_permission", unknown.Error.Code);
        Assert.Equal([Permissions.StockShiftOperate, Permissions.StockReportsRead], created.Value.PermissionCodes);
    }

    private sealed class FakePasswordSettings : IStaffPasswordSettings
    {
        public string? DefaultTemporaryPassword { get; set; }
    }

    private sealed class FakeStaff : IUserRepository, IStaffGroupRepository, IUserRefreshTokenRepository
    {
        private readonly List<User> _users = [];
        private readonly List<StaffGroup> _groups = [];

        public List<long> Revoked { get; } = [];

        public static StaffGroup Group(long id, string name, params string[] codes) => new()
        {
            Id = id,
            Name = name,
            Permissions = codes.Select(c => new StaffGroupPermission { GroupId = id, PermissionCode = c }).ToList(),
        };

        public StaffGroup AddGroup(long id, string name, params string[] codes)
        {
            var group = Group(id, name, codes);
            _groups.Add(group);
            return group;
        }

        public User AddUser(long id, string email, UserRole role)
        {
            var user = new User { Id = id, Email = email, PasswordHash = "x", DisplayName = email, Role = role };
            _users.Add(user);
            return user;
        }

        public Task<User?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_users.FirstOrDefault(u => u.Id == id));

        public Task<User?> GetWithGroupsAsync(long id, CancellationToken cancellationToken = default) =>
            GetByIdAsync(id, cancellationToken);

        public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default) =>
            Task.FromResult(_users.FirstOrDefault(u => u.Email == email));

        public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken = default) =>
            Task.FromResult(_users.Any(u => u.Email == email));

        public Task<IReadOnlyList<StaffGroup>> ListGroupsAsync(long userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PagedResult<User>> ListAsync(
            PagedRequest request, string? search, bool? isActive, long? groupId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public void Add(User user)
        {
            user.Id = _users.Max(u => u.Id) + 1;
            _users.Add(user);
        }

        Task<IReadOnlyList<StaffGroup>> IStaffGroupRepository.ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StaffGroup>>(_groups);

        Task<StaffGroup?> IStaffGroupRepository.GetByIdAsync(long id, CancellationToken cancellationToken) =>
            Task.FromResult(_groups.FirstOrDefault(g => g.Id == id));

        public Task<IReadOnlyList<StaffGroup>> GetByIdsAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<StaffGroup>>(_groups.Where(g => ids.Contains(g.Id)).ToList());

        public Task<bool> NameExistsAsync(string name, long? exceptId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_groups.Any(g => g.Name == name && g.Id != exceptId));

        public void Add(StaffGroup group) => _groups.Add(group);

        public void Remove(StaffGroup group) => _groups.Remove(group);

        public Task<UserRefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> RevokeAllForUserAsync(long userId, DateTime revokedAt, CancellationToken cancellationToken = default)
        {
            Revoked.Add(userId);
            return Task.FromResult(1);
        }

        public void Add(UserRefreshToken token) => throw new NotSupportedException();
    }
}
