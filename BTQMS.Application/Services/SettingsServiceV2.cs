using BTQMS.Application.DTOs;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;


// ── Settings Service ──────────────────────────────────────────────────────────
public interface ISettingsService
{
    Task<SystemSettingsDto> GetAsync(CancellationToken ct = default);
    Task<SystemSettingsDto> UpdateAsync(UpdateSystemSettingsRequest req, int userId, CancellationToken ct = default);
    Task<List<BranchDto>> GetBranchesAsync(CancellationToken ct = default);
    Task<BranchDto> CreateBranchAsync(CreateBranchRequest req, int userId, CancellationToken ct = default);
}
// ── Updated Settings Service ──────────────────────────────────────────────────
// Reads from and writes to dbo.SystemSettings table instead of appsettings.json
public class SettingsServiceV2 : ISettingsService
{
    private readonly IUnitOfWork              _uow;
    private readonly ILogger<SettingsServiceV2> _logger;

    public SettingsServiceV2(IUnitOfWork uow, ILogger<SettingsServiceV2> logger)
    {
        _uow    = uow;
        _logger = logger;
    }

    // ── GET ───────────────────────────────────────────────────────────────────
    public async Task<SystemSettingsDto> GetAsync(CancellationToken ct = default)
    {
        var all = await _uow.Settings.GetAllAsync(ct);

        return new SystemSettingsDto(
            Get(all, "BoutiqueName",          "Boutique"),
            Get(all, "BoutiqueNameAr",        "بوتيك"),
            Get(all, "VATRegistrationNumber", ""),
            decimal.TryParse(Get(all, "VATRate", "0.15"), out var vat) ? vat : 0.15m,
            int.TryParse(Get(all, "ReturnPolicyDays", "7"), out var ret) ? ret : 7,
            decimal.TryParse(Get(all, "CashierMaxDiscountPct", "10"), out var cd) ? cd : 10m,
            decimal.TryParse(Get(all, "ManagerMaxDiscountPct", "50"), out var md) ? md : 50m,
            int.TryParse(Get(all, "LoyaltyPointsPerSAR", "1"), out var lp) ? lp : 1,
            int.TryParse(Get(all, "LoyaltyRedeemRate", "100"), out var lr) ? lr : 100,
            decimal.TryParse(Get(all, "LoyaltyRedeemValue", "10"), out var lv) ? lv : 10m,
            int.TryParse(Get(all, "LoyaltyExpiryMonths", "12"), out var le) ? le : 12,
            Get(all, "ReceiptLanguage", "bilingual"),
            Get(all, "LowStockAlertEmail", null),
            Get(all, "ReceiptFooterEn", null),
            Get(all, "ReceiptFooterAr", null)
        );
    }

    // ── UPDATE ────────────────────────────────────────────────────────────────
    public async Task<SystemSettingsDto> UpdateAsync(
        UpdateSystemSettingsRequest req, int userId, CancellationToken ct = default)
    {
        var settings = new Dictionary<string, string?>
        {
            ["BoutiqueName"]          = req.BoutiqueName,
            ["BoutiqueNameAr"]        = req.BoutiqueNameAr,
            ["VATRegistrationNumber"] = req.VATRegistrationNumber,
            ["ReturnPolicyDays"]      = req.ReturnPolicyDays.ToString(),
            ["CashierMaxDiscountPct"] = req.CashierMaxDiscountPct.ToString(),
            ["ManagerMaxDiscountPct"] = req.ManagerMaxDiscountPct.ToString(),
            ["LoyaltyPointsPerSAR"]   = req.LoyaltyPointsPerSAR.ToString(),
            ["LoyaltyRedeemRate"]     = req.LoyaltyRedeemRate.ToString(),
            ["LoyaltyRedeemValue"]    = req.LoyaltyRedeemValue.ToString(),
            ["LoyaltyExpiryMonths"]   = req.LoyaltyExpiryMonths.ToString(),
            ["ReceiptLanguage"]       = req.ReceiptLanguage,
            ["LowStockAlertEmail"]    = req.LowStockAlertEmail,
            ["ReceiptFooterEn"]       = req.ReceiptFooterEn,
            ["ReceiptFooterAr"]       = req.ReceiptFooterAr,
        };

        await _uow.Settings.SetManyAsync(settings, userId, ct);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Settings.Update", "SystemSettings", null, userId, null, null,
            $"UpdatedBy:{userId}, Keys:{settings.Count}"), ct);

        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation("System settings updated by user {UserId}", userId);

        return await GetAsync(ct);
    }

    // ── BRANCHES ──────────────────────────────────────────────────────────────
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

        return new BranchDto(branch.BranchId, branch.Name, branch.NameAr,
            branch.Address, branch.Phone, branch.IsActive);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────
    private static string? Get(Dictionary<string, string?> all,
        string key, string? defaultValue) =>
        all.TryGetValue(key, out var val) && val != null ? val : defaultValue;

    private static void SetProp(object obj, string name, object? value) =>
        obj.GetType().GetProperty(name)?.SetValue(obj, value);
}
