using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Enums;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using FluentAssertions;
using Moq;
using Xunit;

namespace BTQMS.Tests.Unit;

// ── User Service Tests ────────────────────────────────────────────────────────
public class UserServiceTests
{
    private readonly Mock<IUnitOfWork>         _uow      = new();
    private readonly Mock<IUserRepository>     _userRepo = new();
    private readonly Mock<IAuditLogRepository> _auditRepo= new();
    private readonly Mock<IBranchRepository>   _branchRepo = new();
    private readonly IUserService              _svc;

    public UserServiceTests()
    {
        _uow.Setup(u => u.Users).Returns(_userRepo.Object);
        _uow.Setup(u => u.AuditLog).Returns(_auditRepo.Object);
        _uow.Setup(u => u.Branches).Returns(_branchRepo.Object);
        _uow.Setup(u => u.SaveChangesAsync(default)).ReturnsAsync(1);
        _auditRepo.Setup(a => a.LogAsync(It.IsAny<AuditLog>(), default))
                  .Returns(Task.CompletedTask);
        _svc = new UserService(_uow.Object,
            new Microsoft.Extensions.Logging.Abstractions.NullLogger<UserService>());
    }

    [Fact]
    public async Task CreateAsync_ThrowsBusinessRule_WhenEmailDuplicate()
    {
        var existing = BuildUser(1, "owner@btqms.sa", UserRole.Owner);
        _userRepo.Setup(r => r.GetByEmailAsync("owner@btqms.sa", default))
                 .ReturnsAsync(existing);
        _branchRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(BuildBranch(1));

        var req = new CreateUserRequest("Hind", "", "owner@btqms.sa",
            "Admin@1234!", "Manager", 1);

        var act = async () => await _svc.CreateAsync(req, 1);
        await act.Should().ThrowAsync<BusinessRuleException>()
                 .Where(e => e.Code == "DUPLICATE_USER_EMAIL");
    }

    [Fact]
    public async Task CreateAsync_ThrowsBusinessRule_WhenInvalidRole()
    {
        _userRepo.Setup(r => r.GetByEmailAsync("new@btqms.sa", default))
                 .ReturnsAsync((User?)null);

        var req = new CreateUserRequest("Hind", "", "new@btqms.sa",
            "Admin@1234!", "SuperAdmin", 1); // invalid role

        var act = async () => await _svc.CreateAsync(req, 1);
        await act.Should().ThrowAsync<BusinessRuleException>()
                 .Where(e => e.Code == "INVALID_ROLE");
    }

    [Fact]
    public async Task DeactivateAsync_ThrowsBusinessRule_WhenSelfDeactivation()
    {
        var user = BuildUser(1, "owner@btqms.sa", UserRole.Owner);
        _userRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(user);

        var act = async () => await _svc.DeactivateAsync(1, 1); // userId == deactivatedBy
        await act.Should().ThrowAsync<BusinessRuleException>()
                 .Where(e => e.Code == "SELF_DEACTIVATION");
    }

    [Fact]
    public async Task UnlockAsync_ResetsFailedAttemptsAndLockout()
    {
        var user = BuildUser(2, "cashier@btqms.sa", UserRole.Cashier);
        // Simulate locked state
        user.RecordFailedLogin(5, 15);
        user.RecordFailedLogin(5, 15);
        user.RecordFailedLogin(5, 15);
        user.RecordFailedLogin(5, 15);
        user.RecordFailedLogin(5, 15);
        user.IsLockedOut.Should().BeTrue();

        _userRepo.Setup(r => r.GetByIdAsync(2, default)).ReturnsAsync(user);
        _userRepo.Setup(r => r.Update(It.IsAny<User>()));

        await _svc.UnlockAsync(2, 1);

        user.IsLockedOut.Should().BeFalse();
        user.FailedAttempts.Should().Be(0);
    }

    [Fact]
    public async Task GetByIdAsync_ThrowsNotFound_WhenUserDoesNotExist()
    {
        _userRepo.Setup(r => r.GetByIdAsync(99, default)).ReturnsAsync((User?)null);

        var act = async () => await _svc.GetByIdAsync(99);
        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────
    private static User BuildUser(int id, string email, UserRole role)
    {
        var u = new User();
        SetProp(u, "UserId",    id);
        SetProp(u, "FullName",  "Test User");
        SetProp(u, "FullNameAr","");
        SetProp(u, "Email",     email);
        SetProp(u, "PasswordHash", BCrypt.Net.BCrypt.HashPassword("Admin@1234!"));
        SetProp(u, "Role",      role);
        SetProp(u, "BranchId",  1);
        SetProp(u, "IsActive",  true);
        SetProp(u, "FailedAttempts", 0);
        return u;
    }

    private static Branch BuildBranch(int id)
    {
        var b = Branch.Create("Main Store", "المتجر الرئيسي");
        SetProp(b, "BranchId", id);
        return b;
    }

    private static void SetProp(object obj, string name, object? value) =>
        obj.GetType().GetProperty(name)?.SetValue(obj, value);
}

// ── User Validator Tests ──────────────────────────────────────────────────────
public class UserValidatorTests
{
    private readonly CreateUserValidator _validator = new();

    [Fact]
    public async Task Fails_WhenEmailInvalid()
    {
        var req    = new CreateUserRequest("Hind", "", "notanemail", "Admin@1234!", "Cashier", 1);
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Email");
    }

    [Theory]
    [InlineData("short1!",  false)]   // too short
    [InlineData("alllower1!", false)] // no uppercase
    [InlineData("ALLUPPER1!", false)] // no lowercase
    [InlineData("NoDigits!", false)]  // no digit
    [InlineData("NoSpecial1", false)] // no special char
    [InlineData("Admin@1234!", true)] // valid
    public async Task Password_ValidatesStrengthRules(string password, bool expected)
    {
        var req    = new CreateUserRequest("Hind", "", "hind@btqms.sa", password, "Cashier", 1);
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().Be(expected);
    }

    [Theory]
    [InlineData("Owner",   true)]
    [InlineData("Manager", true)]
    [InlineData("Cashier", true)]
    [InlineData("Clerk",   true)]
    [InlineData("Admin",   false)]
    [InlineData("",        false)]
    public async Task Role_ValidatesAllowedValues(string role, bool expected)
    {
        var req    = new CreateUserRequest("Hind", "", "hind@btqms.sa", "Admin@1234!", role, 1);
        var result = await _validator.ValidateAsync(req);
        var roleError = result.Errors.Any(e => e.PropertyName == "Role");
        if (expected) roleError.Should().BeFalse();
        else          roleError.Should().BeTrue();
    }
}

// ── Change Password Validator Tests ───────────────────────────────────────────
public class ChangePasswordValidatorTests
{
    private readonly ChangePasswordValidator _validator = new();

    [Fact]
    public async Task Fails_WhenPasswordsMismatch()
    {
        var req    = new ChangePasswordRequest("OldPass@1", "NewPass@1!", "NewPass@2!");
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "ConfirmPassword");
    }

    [Fact]
    public async Task Passes_WhenPasswordsMatch()
    {
        var req    = new ChangePasswordRequest("OldPass@1", "NewPass@123!", "NewPass@123!");
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeTrue();
    }
}

// ── Settings Validator Tests ──────────────────────────────────────────────────
public class SettingsValidatorTests
{
    private readonly UpdateSystemSettingsValidator _validator = new();

    [Fact]
    public async Task Fails_WhenVATRegNotFifteenDigits()
    {
        var req    = BuildValidSettings() with { VATRegistrationNumber = "12345" };
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "VATRegistrationNumber");
    }

    [Fact]
    public async Task Fails_WhenManagerDiscountLessThanCashier()
    {
        var req    = BuildValidSettings() with { CashierMaxDiscountPct = 30m, ManagerMaxDiscountPct = 20m };
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "ManagerMaxDiscountPct");
    }

    [Fact]
    public async Task Fails_WhenReceiptLanguageInvalid()
    {
        var req    = BuildValidSettings() with { ReceiptLanguage = "french" };
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "ReceiptLanguage");
    }

    [Fact]
    public async Task Passes_WhenAllValid()
    {
        var result = await _validator.ValidateAsync(BuildValidSettings());
        result.IsValid.Should().BeTrue();
    }

    private static UpdateSystemSettingsRequest BuildValidSettings() =>
        new("Hind Boutique", "بوتيك هند", "310198765400003", 7,
            10m, 50m, 1, 100, 10m, 12, "bilingual", "owner@boutique.sa", null, null);
}
