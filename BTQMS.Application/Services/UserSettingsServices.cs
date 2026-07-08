using BCrypt.Net;
using BTQMS.Application.DTOs;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;

// ── User Service ──────────────────────────────────────────────────────────────
public interface IUserService
{
    Task<List<UserListDto>>  GetAllAsync(bool activeOnly, CancellationToken ct = default);
    Task<UserDetailDto>      GetByIdAsync(int userId, CancellationToken ct = default);
    Task<UserDetailDto>      CreateAsync(CreateUserRequest req, int createdBy, CancellationToken ct = default);
    Task<UserDetailDto>      UpdateAsync(int userId, UpdateUserRequest req, int updatedBy, CancellationToken ct = default);
    Task                     DeactivateAsync(int userId, int deactivatedBy, CancellationToken ct = default);
    Task                     ChangePasswordAsync(int userId, ChangePasswordRequest req, CancellationToken ct = default);
    Task                     ResetPasswordAsync(int userId, ResetPasswordRequest req, int resetBy, CancellationToken ct = default);
    Task                     UnlockAsync(int userId, int unlockedBy, CancellationToken ct = default);
}

public class UserService : IUserService
{
    private readonly IUnitOfWork           _uow;
    private readonly ILogger<UserService>  _logger;

    public UserService(IUnitOfWork uow, ILogger<UserService> logger)
    {
        _uow    = uow;
        _logger = logger;
    }

    public async Task<List<UserListDto>> GetAllAsync(bool activeOnly,
        CancellationToken ct = default)
    {
        var users  = await _uow.Users.GetAllAsync(ct);
        if (activeOnly) users = users.Where(u => u.IsActive);

        var dtos = new List<UserListDto>();
        foreach (var u in users.OrderBy(u => u.FullName))
        {
            var branch = await _uow.Branches.GetByIdAsync(u.BranchId, ct);
            dtos.Add(new UserListDto(
                u.UserId, u.FullName, u.FullNameAr, u.Email,
                u.Role.ToString(), u.BranchId, branch?.Name ?? "",
                u.IsActive, u.LastLoginAt, u.FailedAttempts, u.IsLockedOut));
        }
        return dtos;
    }

    public async Task<UserDetailDto> GetByIdAsync(int userId,
        CancellationToken ct = default)
    {
        var u = await _uow.Users.GetByIdAsync(userId, ct)
            ?? throw new NotFoundException("User", userId);
        var branch = await _uow.Branches.GetByIdAsync(u.BranchId, ct);
        return MapToDetail(u, branch?.Name ?? "");
    }

    public async Task<UserDetailDto> CreateAsync(CreateUserRequest req,
        int createdBy, CancellationToken ct = default)
    {
        // Check email unique
        var existing = await _uow.Users.GetByEmailAsync(req.Email, ct);
        if (existing != null)
            throw new BusinessRuleException(
                $"A user with email '{req.Email}' already exists.",
                "DUPLICATE_USER_EMAIL");

        if (!Enum.TryParse<BTQMS.Domain.Enums.UserRole>(req.Role, out var role))
            throw new BusinessRuleException($"Invalid role: {req.Role}", "INVALID_ROLE");

        // Hash password
        var hash = BCrypt.Net.BCrypt.HashPassword(req.Password, workFactor: 12);

        var user = new User();
        SetProp(user, "FullName",     req.FullName);
        SetProp(user, "FullNameAr",   req.FullNameAr ?? "");
        SetProp(user, "Email",        req.Email.ToLower().Trim());
        SetProp(user, "PasswordHash", hash);
        SetProp(user, "Role",         role);
        SetProp(user, "BranchId",     req.BranchId);
        SetProp(user, "IsActive",     true);
        SetProp(user, "FailedAttempts", 0);

        await _uow.Users.AddAsync(user, ct);
        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "User.Create", "User", null, createdBy, null, null,
            $"Email:{req.Email}, Role:{req.Role}"), ct);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation("User {Email} created with role {Role}", req.Email, req.Role);
        var branch = await _uow.Branches.GetByIdAsync(req.BranchId, ct);
        return MapToDetail(user, branch?.Name ?? "");
    }

    public async Task<UserDetailDto> UpdateAsync(int userId,
        UpdateUserRequest req, int updatedBy, CancellationToken ct = default)
    {
        var user = await _uow.Users.GetByIdAsync(userId, ct)
            ?? throw new NotFoundException("User", userId);

        if (!Enum.TryParse<BTQMS.Domain.Enums.UserRole>(req.Role, out var role))
            throw new BusinessRuleException($"Invalid role: {req.Role}", "INVALID_ROLE");

        var oldValues = $"Name:{user.FullName}, Role:{user.Role}, Active:{user.IsActive}";

        SetProp(user, "FullName",   req.FullName);
        SetProp(user, "FullNameAr", req.FullNameAr ?? "");
        SetProp(user, "Role",       role);
        SetProp(user, "BranchId",   req.BranchId);
        SetProp(user, "IsActive",   req.IsActive);

        _uow.Users.Update(user);
        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "User.Update", "User", userId.ToString(), updatedBy, null,
            oldValues, $"Name:{req.FullName}, Role:{req.Role}, Active:{req.IsActive}"), ct);
        await _uow.SaveChangesAsync(ct);

        var branch = await _uow.Branches.GetByIdAsync(user.BranchId, ct);
        return MapToDetail(user, branch?.Name ?? "");
    }

    public async Task DeactivateAsync(int userId, int deactivatedBy,
        CancellationToken ct = default)
    {
        var user = await _uow.Users.GetByIdAsync(userId, ct)
            ?? throw new NotFoundException("User", userId);

        // Cannot deactivate yourself
        if (userId == deactivatedBy)
            throw new BusinessRuleException(
                "You cannot deactivate your own account.", "SELF_DEACTIVATION");

        user.Deactivate();
        _uow.Users.Update(user);
        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "User.Deactivate", "User", userId.ToString(), deactivatedBy), ct);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task ChangePasswordAsync(int userId,
        ChangePasswordRequest req, CancellationToken ct = default)
    {
        var user = await _uow.Users.GetByIdAsync(userId, ct)
            ?? throw new NotFoundException("User", userId);

        if (!BCrypt.Net.BCrypt.Verify(req.CurrentPassword, user.PasswordHash))
            throw new DomainException("Current password is incorrect.", "INVALID_PASSWORD");

        var newHash = BCrypt.Net.BCrypt.HashPassword(req.NewPassword, workFactor: 12);
        SetProp(user, "PasswordHash", newHash);
        _uow.Users.Update(user);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "User.ChangePassword", "User", userId.ToString(), userId), ct);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task ResetPasswordAsync(int userId,
        ResetPasswordRequest req, int resetBy, CancellationToken ct = default)
    {
        var user = await _uow.Users.GetByIdAsync(userId, ct)
            ?? throw new NotFoundException("User", userId);

        var newHash = BCrypt.Net.BCrypt.HashPassword(req.NewPassword, workFactor: 12);
        SetProp(user, "PasswordHash",   newHash);
        SetProp(user, "FailedAttempts", 0);
        SetProp(user, "LockoutUntil",   (DateTime?)null);
        _uow.Users.Update(user);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "User.ResetPassword", "User", userId.ToString(), resetBy), ct);
        await _uow.SaveChangesAsync(ct);
        _logger.LogInformation("Password reset for user {UserId} by {ResetBy}", userId, resetBy);
    }

    public async Task UnlockAsync(int userId, int unlockedBy,
        CancellationToken ct = default)
    {
        var user = await _uow.Users.GetByIdAsync(userId, ct)
            ?? throw new NotFoundException("User", userId);

        SetProp(user, "FailedAttempts", 0);
        SetProp(user, "LockoutUntil",   (DateTime?)null);
        _uow.Users.Update(user);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "User.Unlock", "User", userId.ToString(), unlockedBy), ct);
        await _uow.SaveChangesAsync(ct);
        _logger.LogInformation("User {UserId} unlocked by {UnlockedBy}", userId, unlockedBy);
    }

    private static UserDetailDto MapToDetail(User u, string branchName) =>
        new(u.UserId, u.FullName, u.FullNameAr, u.Email,
            u.Role.ToString(), u.BranchId, branchName,
            u.IsActive, u.LastLoginAt, u.CreatedAt);

    private static void SetProp(object obj, string name, object? value) =>
        obj.GetType().GetProperty(name)?.SetValue(obj, value);
}
/*
// ── Settings Service ──────────────────────────────────────────────────────────
public interface ISettingsService
{
    Task<SystemSettingsDto>  GetAsync(CancellationToken ct = default);
    Task<SystemSettingsDto>  UpdateAsync(UpdateSystemSettingsRequest req, int userId, CancellationToken ct = default);
    Task<List<BranchDto>>    GetBranchesAsync(CancellationToken ct = default);
    Task<BranchDto>          CreateBranchAsync(CreateBranchRequest req, int userId, CancellationToken ct = default);
}

public class SettingsService : ISettingsService
{
    private readonly IConfiguration            _config;
    private readonly IUnitOfWork               _uow;
    private readonly ILogger<SettingsService>  _logger;

    public SettingsService(IConfiguration config, IUnitOfWork uow,
        ILogger<SettingsService> logger)
    {
        _config = config;
        _uow    = uow;
        _logger = logger;
    }

    public Task<SystemSettingsDto> GetAsync(CancellationToken ct = default)
    {
        // Read from appsettings — in production these would be stored
        // in a SystemSettings table in the DB (Phase 2 enhancement)
        var dto = new SystemSettingsDto(
            _config["BTQMS:BoutiqueName"]        ?? "Boutique",
            _config["BTQMS:BoutiqueNameAr"]      ?? "بوتيك",
            _config["BTQMS:VATRegistrationNumber"] ?? "",
            decimal.TryParse(_config["BTQMS:VATRate"], out var vat) ? vat : 0.15m,
            int.TryParse(_config["BTQMS:ReturnPolicyDays"], out var ret) ? ret : 7,
            decimal.TryParse(_config["BTQMS:CashierMaxDiscountPct"], out var cd) ? cd : 10m,
            decimal.TryParse(_config["BTQMS:ManagerMaxDiscountPct"], out var md) ? md : 50m,
            int.TryParse(_config["BTQMS:LoyaltyPointsPerSAR"], out var lp) ? lp : 1,
            int.TryParse(_config["BTQMS:LoyaltyRedeemRate"], out var lr) ? lr : 100,
            10m,
            12,
            _config["BTQMS:ReceiptLanguage"] ?? "bilingual",
            _config["BTQMS:LowStockAlertEmail"],
            null, null
        );
        return Task.FromResult(dto);
    }

    public async Task<SystemSettingsDto> UpdateAsync(UpdateSystemSettingsRequest req,
        int userId, CancellationToken ct = default)
    {
        // In Phase 1, settings are stored in appsettings.json
        // Log the change — actual persistence requires a SystemSettings DB table
        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Settings.Update", "SystemSettings", null, userId, null,
            null, $"VAT:{req.VATRegistrationNumber}, Return:{req.ReturnPolicyDays}d"), ct);
        await _uow.SaveChangesAsync(ct);

        _logger.LogWarning(
            "Settings updated by {UserId} — restart required for appsettings changes to take effect.",
            userId);

        return await GetAsync(ct);
    }

    public async Task<List<BranchDto>> GetBranchesAsync(CancellationToken ct = default)
    {
        var branches = await _uow.Branches.GetAllAsync(ct);
        return branches.Select(b => new BranchDto(
            b.BranchId, b.Name, b.NameAr, b.Address, b.Phone, b.IsActive))
            .ToList();
    }

    public async Task<BranchDto> CreateBranchAsync(CreateBranchRequest req,
        int userId, CancellationToken ct = default)
    {
        var branch = Branch.Create(req.Name, req.NameAr);
        SetProp(branch, "Address", req.Address);
        SetProp(branch, "Phone",   req.Phone);

        await _uow.Branches.AddAsync(branch, ct);
        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Branch.Create", "Branch", null, userId, null, null,
            $"Name:{req.Name}"), ct);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation("Branch {Name} created by {UserId}", req.Name, userId);
        return new BranchDto(branch.BranchId, branch.Name, branch.NameAr,
            branch.Address, branch.Phone, branch.IsActive);
    }

    private static void SetProp(object obj, string name, object? value) =>
        obj.GetType().GetProperty(name)?.SetValue(obj, value);
}
*/
// ── Audit Log Service ─────────────────────────────────────────────────────────
public interface IAuditLogService
{
    Task<PagedResult<AuditLogDto>> GetAsync(AuditLogQueryParams query, CancellationToken ct = default);
}

public class AuditLogService : IAuditLogService
{
    private readonly IUnitOfWork _uow;

    public AuditLogService(IUnitOfWork uow) => _uow = uow;

    public async Task<PagedResult<AuditLogDto>> GetAsync(AuditLogQueryParams query,
        CancellationToken ct = default)
    {
        var logs = await _uow.AuditLog.GetFilteredAsync(
            query.EntityType, query.EntityId, query.UserId,
            query.Action, query.From, query.To, ct);

        var total = logs.Count();
        var items = logs
            .OrderByDescending(l => l.CreatedAt)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(l => new AuditLogDto(
                l.LogId, l.UserId, l.UserName,
                l.Action, l.EntityType, l.EntityId,
                l.OldValue, l.NewValue, l.IPAddress, l.CreatedAt))
            .ToList();

        return new PagedResult<AuditLogDto>(
            items, total, query.Page, query.PageSize,
            (int)Math.Ceiling((double)total / query.PageSize));
    }
}
