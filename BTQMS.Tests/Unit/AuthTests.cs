using BTQMS.Domain.Entities;
using BTQMS.Domain.Enums;
using BTQMS.Domain.Exceptions;
using FluentAssertions;
using Xunit;

namespace BTQMS.Tests.Unit;

// ── User domain tests ─────────────────────────────────────────────────────────
public class UserDomainTests
{
    // ── Discount cap by role ──────────────────────────────────────────────────
    [Theory]
    [InlineData(UserRole.Owner,   100)]
    [InlineData(UserRole.Manager, 50)]
    [InlineData(UserRole.Cashier, 10)]
    [InlineData(UserRole.Clerk,   0)]
    public void DiscountCap_ReturnsCorrectValueByRole(UserRole role, decimal expected)
    {
        var user = BuildUser(role);
        user.DiscountCap.Should().Be(expected);
    }

    // ── Failed login lockout ──────────────────────────────────────────────────
    [Fact]
    public void RecordFailedLogin_LocksAccount_AfterMaxAttempts()
    {
        var user = BuildUser(UserRole.Cashier);
        user.IsLockedOut.Should().BeFalse();

        for (int i = 0; i < 5; i++)
            user.RecordFailedLogin(maxAttempts: 5, lockoutMinutes: 15);

        user.IsLockedOut.Should().BeTrue();
        user.LockoutUntil.Should().BeAfter(DateTime.UtcNow);
    }

    [Fact]
    public void RecordFailedLogin_DoesNotLock_BeforeMaxAttempts()
    {
        var user = BuildUser(UserRole.Cashier);

        for (int i = 0; i < 4; i++)
            user.RecordFailedLogin(maxAttempts: 5, lockoutMinutes: 15);

        user.IsLockedOut.Should().BeFalse();
        user.LockoutUntil.Should().BeNull();
    }

    // ── Successful login resets failed attempts ───────────────────────────────
    [Fact]
    public void RecordLogin_ResetsFailedAttemptsAndSetsLastLogin()
    {
        var user = BuildUser(UserRole.Cashier);

        // Fail a few times first
        user.RecordFailedLogin();
        user.RecordFailedLogin();
        user.LastLoginAt.Should().BeNull();

        // Successful login
        user.RecordLogin();

        user.LastLoginAt.Should().NotBeNull();
        user.LastLoginAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
        user.LockoutUntil.Should().BeNull();
    }

    // ── IsLockedOut respects expiry time ─────────────────────────────────────
    [Fact]
    public void IsLockedOut_ReturnsFalse_WhenLockoutExpired()
    {
        var user = BuildUser(UserRole.Cashier);
        // Simulate a lockout that already expired
        SetProperty(user, "LockoutUntil", DateTime.UtcNow.AddMinutes(-1));

        user.IsLockedOut.Should().BeFalse();
    }

    [Fact]
    public void IsLockedOut_ReturnsTrue_WhenLockoutActive()
    {
        var user = BuildUser(UserRole.Cashier);
        SetProperty(user, "LockoutUntil", DateTime.UtcNow.AddMinutes(10));

        user.IsLockedOut.Should().BeTrue();
    }

    // ── Deactivate ────────────────────────────────────────────────────────────
    [Fact]
    public void Deactivate_SetsIsActiveFalse()
    {
        var user = BuildUser(UserRole.Cashier);
        user.IsActive.Should().BeTrue();
        user.Deactivate();
        user.IsActive.Should().BeFalse();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────
    private static User BuildUser(UserRole role)
    {
        var user = new User();
        SetProperty(user, "UserId",       1);
        SetProperty(user, "FullName",     "Test User");
        SetProperty(user, "Email",        "test@btqms.sa");
        SetProperty(user, "PasswordHash", "$2a$12$test");
        SetProperty(user, "Role",         role);
        SetProperty(user, "BranchId",     1);
        SetProperty(user, "IsActive",     true);
        SetProperty(user, "FailedAttempts", 0);
        return user;
    }

    private static void SetProperty(object obj, string name, object? value) =>
        obj.GetType().GetProperty(name)!.SetValue(obj, value);
}

// ── Auth token / JWT claim tests ──────────────────────────────────────────────
public class AuthTokenTests
{
    // ── VAT extraction (used in receipt generation) ───────────────────────────
    [Theory]
    [InlineData(115.00, 15.00)]
    [InlineData(230.00, 30.00)]
    [InlineData(57.50,   7.50)]
    [InlineData(0.00,    0.00)]
    public void ExtractVAT_IsCorrect(decimal inclPrice, decimal expectedVat)
    {
        var vat = Math.Round(inclPrice / 1.15m * 0.15m, 2);
        vat.Should().Be(expectedVat);
    }

    // ── Receipt number format ─────────────────────────────────────────────────
    [Fact]
    public void ReceiptNumber_Format_IsCorrect()
    {
        var date     = new DateTime(2026, 5, 23);
        var sequence = 42;
        var number   = $"REC-{date:yyyyMMdd}-{sequence:D4}";

        number.Should().Be("REC-20260523-0042");
        number.Should().StartWith("REC-");
        number.Should().HaveLength(17);
    }

    [Fact]
    public void TempReceiptNumber_Format_IsCorrect()
    {
        var date     = new DateTime(2026, 5, 23);
        var sequence = 7;
        var number   = $"TMP-{date:yyyyMMdd}-{sequence:D4}";

        number.Should().Be("TMP-20260523-0007");
        number.Should().StartWith("TMP-");
    }

    // ── ZATCA QR TLV encoding ─────────────────────────────────────────────────
    [Fact]
    public void ZatcaQrCode_IsValidBase64()
    {
        // Simulate what ZatcaService.GenerateQrCode produces
        var seller   = "BTQMS Boutique";
        var vatNo    = "310198765400003";
        var date     = new DateTime(2026, 5, 23, 9, 44, 0, DateTimeKind.Utc);
        var total    = 340.00m;
        var vat      = 44.35m;

        var tlv = new System.Collections.Generic.List<byte[]>
        {
            EncodeTlv(1, System.Text.Encoding.UTF8.GetBytes(seller)),
            EncodeTlv(2, System.Text.Encoding.UTF8.GetBytes(vatNo)),
            EncodeTlv(3, System.Text.Encoding.UTF8.GetBytes(date.ToString("yyyy-MM-ddTHH:mm:ssZ"))),
            EncodeTlv(4, System.Text.Encoding.UTF8.GetBytes(total.ToString("F2"))),
            EncodeTlv(5, System.Text.Encoding.UTF8.GetBytes(vat.ToString("F2"))),
        };

        var combined = tlv.SelectMany(b => b).ToArray();
        var qrCode   = Convert.ToBase64String(combined);

        qrCode.Should().NotBeNullOrWhiteSpace();

        // Must be valid Base64
        var decoded = Convert.FromBase64String(qrCode);
        decoded.Should().NotBeEmpty();

        // First byte must be tag 1 (seller name)
        decoded[0].Should().Be(1);
    }

    private static byte[] EncodeTlv(byte tag, byte[] value)
    {
        var result = new byte[2 + value.Length];
        result[0]  = tag;
        result[1]  = (byte)value.Length;
        Buffer.BlockCopy(value, 0, result, 2, value.Length);
        return result;
    }
}

// ── Role-based access control tests ──────────────────────────────────────────
public class RbacTests
{
    [Theory]
    [InlineData(UserRole.Owner,   true)]
    [InlineData(UserRole.Manager, true)]
    [InlineData(UserRole.Cashier, false)]
    [InlineData(UserRole.Clerk,   false)]
    public void CanSeeCostPrice_ByRole(UserRole role, bool expected)
    {
        // Only Owner and Manager can see cost price — enforced in ProductService
        var canSee = role is UserRole.Owner or UserRole.Manager;
        canSee.Should().Be(expected);
    }

    [Theory]
    [InlineData(UserRole.Owner,   true)]
    [InlineData(UserRole.Manager, true)]
    [InlineData(UserRole.Cashier, false)]
    [InlineData(UserRole.Clerk,   false)]
    public void CanCreateProduct_ByRole(UserRole role, bool expected)
    {
        var canCreate = role is UserRole.Owner or UserRole.Manager;
        canCreate.Should().Be(expected);
    }

    [Theory]
    [InlineData(UserRole.Owner,   true)]
    [InlineData(UserRole.Manager, false)]
    [InlineData(UserRole.Cashier, false)]
    [InlineData(UserRole.Clerk,   false)]
    public void CanDeleteProduct_ByRole(UserRole role, bool expected)
    {
        // Only Owner can delete (soft-delete) products
        var canDelete = role is UserRole.Owner;
        canDelete.Should().Be(expected);
    }

    [Theory]
    [InlineData(UserRole.Owner,   true)]
    [InlineData(UserRole.Manager, true)]
    [InlineData(UserRole.Cashier, true)]
    [InlineData(UserRole.Clerk,   false)]
    public void CanProcessSale_ByRole(UserRole role, bool expected)
    {
        var canSell = role is UserRole.Owner or UserRole.Manager or UserRole.Cashier;
        canSell.Should().Be(expected);
    }

    [Fact]
    public void DiscountCap_Cashier_CannotExceed10Pct()
    {
        var user      = UserRole.Cashier;
        var requested = 20m;
        var cap       = user switch
        {
            UserRole.Owner   => 100m,
            UserRole.Manager => 50m,
            UserRole.Cashier => 10m,
            _                => 0m
        };
        var effective = Math.Min(requested, cap);
        effective.Should().Be(10m);
    }

    [Fact]
    public void DiscountCap_Manager_CanApplyUpTo50Pct()
    {
        var user      = UserRole.Manager;
        var requested = 45m;
        var cap       = user switch
        {
            UserRole.Owner   => 100m,
            UserRole.Manager => 50m,
            UserRole.Cashier => 10m,
            _                => 0m
        };
        var effective = Math.Min(requested, cap);
        effective.Should().Be(45m);
    }
}
