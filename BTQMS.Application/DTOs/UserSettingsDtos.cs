using FluentValidation;

namespace BTQMS.Application.DTOs;

// ── User DTOs ─────────────────────────────────────────────────────────────────
public record UserListDto(
    int      UserId,
    string   FullName,
    string   FullNameAr,
    string   Email,
    string   Role,
    int      BranchId,
    string   BranchName,
    bool     IsActive,
    DateTime? LastLoginAt,
    int      FailedAttempts,
    bool     IsLockedOut
);

public record UserDetailDto(
    int      UserId,
    string   FullName,
    string   FullNameAr,
    string   Email,
    string   Role,
    int      BranchId,
    string   BranchName,
    bool     IsActive,
    DateTime? LastLoginAt,
    DateTime  CreatedAt
);

public record CreateUserRequest(
    string  FullName,
    string  FullNameAr,
    string  Email,
    string  Password,
    string  Role,           // Owner | Manager | Cashier | Clerk
    int     BranchId
);

public record UpdateUserRequest(
    string  FullName,
    string  FullNameAr,
    string  Role,
    int     BranchId,
    bool    IsActive
);

public record ChangePasswordRequest(
    string  CurrentPassword,
    string  NewPassword,
    string  ConfirmPassword
);

public record ResetPasswordRequest(
    string  NewPassword
);

public record UnlockUserRequest(
    int UserId
);

// ── Settings DTOs ─────────────────────────────────────────────────────────────
public record SystemSettingsDto(
    string  BoutiqueName,
    string  BoutiqueNameAr,
    string  VATRegistrationNumber,
    decimal VATRate,
    int     ReturnPolicyDays,
    decimal CashierMaxDiscountPct,
    decimal ManagerMaxDiscountPct,
    int     LoyaltyPointsPerSAR,
    int     LoyaltyRedeemRate,        // points needed to redeem SAR 10
    decimal LoyaltyRedeemValue,       // SAR value per redemption
    int     LoyaltyExpiryMonths,
    string  ReceiptLanguage,          // bilingual | ar | en
    string? LowStockAlertEmail,
    string? ReceiptFooterEn,
    string? ReceiptFooterAr
);

public record UpdateSystemSettingsRequest(
    string  BoutiqueName,
    string  BoutiqueNameAr,
    string  VATRegistrationNumber,
    int     ReturnPolicyDays,
    decimal CashierMaxDiscountPct,
    decimal ManagerMaxDiscountPct,
    int     LoyaltyPointsPerSAR,
    int     LoyaltyRedeemRate,
    decimal LoyaltyRedeemValue,
    int     LoyaltyExpiryMonths,
    string  ReceiptLanguage,
    string? LowStockAlertEmail,
    string? ReceiptFooterEn,
    string? ReceiptFooterAr
);

// ── Branch DTOs ───────────────────────────────────────────────────────────────
public record BranchDto(
    int     BranchId,
    string  Name,
    string  NameAr,
    string? Address,
    string? Phone,
    bool    IsActive
);

public record CreateBranchRequest(
    string  Name,
    string  NameAr,
    string? Address,
    string? Phone
);

// ── Audit Log DTOs ────────────────────────────────────────────────────────────
public record AuditLogDto(
    long     LogId,
    int?     UserId,
    string?  UserName,
    string   Action,
    string   EntityType,
    string?  EntityId,
    string?  OldValue,
    string?  NewValue,
    string?  IPAddress,
    DateTime CreatedAt
);

public record AuditLogQueryParams(
    string?  EntityType  = null,
    string?  EntityId    = null,
    int?     UserId      = null,
    string?  Action      = null,
    DateTime? From       = null,
    DateTime? To         = null,
    int      Page        = 1,
    int      PageSize    = 50
);

// ── Validators ────────────────────────────────────────────────────────────────
public class CreateUserValidator : AbstractValidator<CreateUserRequest>
{
    private static readonly string[] ValidRoles = { "Owner", "Manager", "Cashier", "Clerk" };

    public CreateUserValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty().WithMessage("Full name is required.")
            .MaximumLength(100);

        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required.")
            .EmailAddress().WithMessage("Email is not valid.")
            .MaximumLength(100);

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required.")
            .MinimumLength(8).WithMessage("Password must be at least 8 characters.")
            .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain at least one digit.")
            .Matches("[^a-zA-Z0-9]").WithMessage("Password must contain at least one special character.");

        RuleFor(x => x.Role)
            .NotEmpty()
            .Must(r => ValidRoles.Contains(r))
            .WithMessage($"Role must be one of: {string.Join(", ", ValidRoles)}");

        RuleFor(x => x.BranchId)
            .GreaterThan(0).WithMessage("A valid branch must be selected.");
    }
}

public class ChangePasswordValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordValidator()
    {
        RuleFor(x => x.CurrentPassword)
            .NotEmpty().WithMessage("Current password is required.");

        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .MinimumLength(8)
            .Matches("[A-Z]").WithMessage("New password must contain at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("New password must contain at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("New password must contain at least one digit.")
            .Matches("[^a-zA-Z0-9]").WithMessage("New password must contain at least one special character.");

        RuleFor(x => x.ConfirmPassword)
            .Equal(x => x.NewPassword).WithMessage("Passwords do not match.");
    }
}

public class UpdateSystemSettingsValidator : AbstractValidator<UpdateSystemSettingsRequest>
{
    private static readonly string[] ValidLanguages = { "bilingual", "ar", "en" };

    public UpdateSystemSettingsValidator()
    {
        RuleFor(x => x.BoutiqueName)
            .NotEmpty().WithMessage("Boutique name is required.")
            .MaximumLength(100);

        RuleFor(x => x.VATRegistrationNumber)
            .NotEmpty().WithMessage("VAT registration number is required.")
            .Length(15).WithMessage("VAT registration number must be 15 digits.")
            .Matches("^[0-9]+$").WithMessage("VAT registration number must contain only digits.");

        RuleFor(x => x.ReturnPolicyDays)
            .InclusiveBetween(1, 365).WithMessage("Return policy must be between 1 and 365 days.");

        RuleFor(x => x.CashierMaxDiscountPct)
            .InclusiveBetween(0, 100).WithMessage("Cashier discount cap must be between 0% and 100%.");

        RuleFor(x => x.ManagerMaxDiscountPct)
            .InclusiveBetween(0, 100).WithMessage("Manager discount cap must be between 0% and 100%.")
            .GreaterThanOrEqualTo(x => x.CashierMaxDiscountPct)
            .WithMessage("Manager discount cap must be >= Cashier discount cap.");

        RuleFor(x => x.ReceiptLanguage)
            .Must(l => ValidLanguages.Contains(l))
            .WithMessage($"Receipt language must be one of: {string.Join(", ", ValidLanguages)}");

        RuleFor(x => x.LowStockAlertEmail)
            .EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.LowStockAlertEmail))
            .WithMessage("Low stock alert email is not valid.");
    }
}
