using BTQMS.Application.DTOs;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;

// ── Stock Service ──────────────────────────────────────────────────────────────
public interface IStockService
{
    Task<StockDashboardDto>          GetDashboardAsync(int branchId, bool includeCost, CancellationToken ct = default);
    Task<List<LowStockAlertDto>>     GetLowStockAlertsAsync(int branchId, CancellationToken ct = default);
    Task<StockAdjustmentDto>         CreateAdjustmentAsync(CreateStockAdjustmentRequest req, int userId, CancellationToken ct = default);
    Task<List<StockAdjustmentDto>>   GetAdjustmentHistoryAsync(int? variantId, int branchId, CancellationToken ct = default);
}

public class StockService : IStockService
{
    private readonly IUnitOfWork           _uow;
    private readonly ILogger<StockService> _logger;
    private readonly INotificationService _notifSvc;
    private readonly IServiceScopeFactory _scopeFactory;

    public StockService(IUnitOfWork uow, INotificationService notifSvc, IServiceScopeFactory scopeFactory, ILogger<StockService> logger)
    {
        _uow    = uow;
        _notifSvc = notifSvc;
        _logger = logger;
        _scopeFactory = scopeFactory;
    }

    // ── DASHBOARD ─────────────────────────────────────────────────────────────
    public async Task<StockDashboardDto> GetDashboardAsync(int branchId,
        bool includeCost, CancellationToken ct = default)
    {
        var stockLevels = await _uow.Stock.GetByBranchAsync(branchId, ct);
        var items       = new List<StockLevelDetailDto>();
        decimal totalValue = 0;
        int lowCount = 0, outCount = 0;

        foreach (var stock in stockLevels)
        {
            var variant = await _uow.Variants.GetByIdAsync(stock.VariantId, ct);
            if (variant == null) continue;

            var status = stock.QtyOnHand == 0 ? "Out"
                        : stock.QtyOnHand <= variant.ReorderLevel ? "Low"
                        : "OK";

            if (status == "Out") outCount++;
            else if (status == "Low") lowCount++;

            totalValue += stock.QtyOnHand * variant.CostPrice;

            items.Add(new StockLevelDetailDto(
                variant.VariantId, variant.ProductId,
                variant.Product?.Name   ?? "",
                variant.Product?.NameAr ?? "",
                variant.Product?.Category?.Name ?? "",
                variant.Color, variant.Size?.Label ?? "", variant.Barcode,
                includeCost ? variant.CostPrice : 0,
                variant.SellingPrice,
                stock.QtyOnHand, stock.QtyReserved, stock.QtyAvailable,
                variant.ReorderLevel, status, stock.LastUpdated));
        }

        return new StockDashboardDto(
            items.Count,
            includeCost ? totalValue : 0,
            lowCount, outCount,
            items.OrderBy(i => i.ProductName).ToList());
    }

    // ── LOW STOCK ALERTS ──────────────────────────────────────────────────────
    public async Task<List<LowStockAlertDto>> GetLowStockAlertsAsync(int branchId,
        CancellationToken ct = default)
    {
        var lowStockVariants = await _uow.Variants.GetLowStockAsync(branchId, ct);
        var alerts = new List<LowStockAlertDto>();

        foreach (var v in lowStockVariants)
        {
            var stock = v.Stock;
            if (stock == null) continue;

            var severity = stock.QtyOnHand == 0 ? "Critical" : "Low";
            var suggested = Math.Max(0, v.ReorderLevel * 2 - stock.QtyOnHand);

            alerts.Add(new LowStockAlertDto(
                v.VariantId,
                v.Product?.Name ?? "",
                v.Color, v.Size?.Label ?? "", v.Barcode,
                stock.QtyOnHand, v.ReorderLevel, suggested, severity));
        }

        return alerts
            .OrderBy(a => a.Severity == "Critical" ? 0 : 1)
            .ThenBy(a => a.QtyOnHand)
            .ToList();
    }

    // ── CREATE ADJUSTMENT ─────────────────────────────────────────────────────
    public async Task<StockAdjustmentDto> CreateAdjustmentAsync(
        CreateStockAdjustmentRequest req, int userId, CancellationToken ct = default)
    {
        var variant = await _uow.Variants.GetByIdAsync(req.VariantId, ct)
            ?? throw new NotFoundException("ProductVariant", req.VariantId);

        var stock = await _uow.Stock.GetAsync(req.VariantId, req.BranchId, ct)
            ?? throw new NotFoundException("StockLevel", $"{req.VariantId}:{req.BranchId}");

        var (_, _, requiresAuth) = StockAdjustmentReasons.All.TryGetValue(req.ReasonCode, out var info)
            ? info : ("", "", false);

        // Reason codes ADJ-02 (stocktake variance) and ADJ-05 (GRN error reversal)
        // require manager/owner authorisation
        int? authorisedBy = null;
        if (requiresAuth)
        {
            // The endpoint enforces role via [Authorize(Roles="Owner,Manager")]
            // but we record who authorised it
            authorisedBy = userId;
        }

        var qtyBefore = stock.QtyOnHand;
        var qtyAfter  = req.NewQty;

        if (qtyBefore == qtyAfter)
            throw new BusinessRuleException(
                "New quantity is the same as current quantity — no adjustment needed.",
                "NO_CHANGE");

        // Apply the adjustment to stock
        stock.Adjust(qtyAfter);
        _uow.Stock.Update(stock);

        var adjustment = StockAdjustment.Create(
            req.VariantId, req.BranchId, req.ReasonCode,
            qtyBefore, qtyAfter, req.Notes, authorisedBy, userId);

        await _uow.Stock.AddAdjustmentAsync(adjustment, ct);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Stock.Adjustment", "StockLevel", $"{req.VariantId}:{req.BranchId}",
            userId, null,
            $"Qty:{qtyBefore}", $"Qty:{qtyAfter}, Reason:{req.ReasonCode}"), ct);

        await _uow.SaveChangesAsync(ct);
        // ── Low stock alert if now at or below reorder level ──────────
        if (stock.QtyOnHand <= variant.ReorderLevel)
        {
            var alertEmail = await _uow.Settings.GetValueAsync("LowStockAlertEmail", ct);
            if (!string.IsNullOrWhiteSpace(alertEmail))
            {
                var variantName =
                    $"{variant.Product?.Name} / {variant.Color} / {variant.Size?.Label ?? ""}";
                var qty = stock.QtyOnHand;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        using var scope = _scopeFactory.CreateScope();
                        var notifSvclocal  = scope.ServiceProvider.GetRequiredService<INotificationService>();

                        await notifSvclocal.SendLowStockAlertAsync(
                            alertEmail,
                            new List<string> { $"{variantName} — {qty} remaining" },
                            CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Low stock alert notification failed.");
                    }
                });
            }
        }
        _logger.LogInformation(
            "Stock adjustment for variant {VariantId}: {Before} → {After} ({Reason}) by {UserId}",
            req.VariantId, qtyBefore, qtyAfter, req.ReasonCode, userId);

        var createdByUser = await _uow.Users.GetByIdAsync(userId, ct);
        var (label, labelAr, _) = StockAdjustmentReasons.All.TryGetValue(req.ReasonCode, out var i2)
            ? i2 : (req.ReasonCode, req.ReasonCode, false);

        return new StockAdjustmentDto(
            adjustment.StockAdjustmentId, req.VariantId,
            variant.Product?.Name ?? "", variant.Color, variant.Size?.Label ?? "", variant.Barcode,
            req.ReasonCode, label,
            qtyBefore, qtyAfter, qtyAfter - qtyBefore,
            req.Notes, authorisedBy, createdByUser?.FullName,
            createdByUser?.FullName ?? "", adjustment.CreatedAt);
    }

    // ── ADJUSTMENT HISTORY ────────────────────────────────────────────────────
    public async Task<List<StockAdjustmentDto>> GetAdjustmentHistoryAsync(
        int? variantId, int branchId, CancellationToken ct = default)
    {
        var adjustments = await _uow.Stock.GetAdjustmentHistoryAsync(variantId, branchId, ct);
        var dtos = new List<StockAdjustmentDto>();

        foreach (var adj in adjustments.OrderByDescending(a => a.CreatedAt))
        {
            var variant = await _uow.Variants.GetByIdAsync(adj.VariantId, ct);
            var createdByUser    = await _uow.Users.GetByIdAsync(adj.CreatedBy, ct);
            var authorisedByUser = adj.AuthorisedBy.HasValue
                ? await _uow.Users.GetByIdAsync(adj.AuthorisedBy.Value, ct) : null;

            var (label, _, _) = StockAdjustmentReasons.All.TryGetValue(adj.ReasonCode, out var info)
                ? info : (adj.ReasonCode, adj.ReasonCode, false);

            dtos.Add(new StockAdjustmentDto(
                adj.StockAdjustmentId, adj.VariantId,
                variant?.Product?.Name ?? "", variant?.Color ?? "", variant?.Size?.Label ?? "", variant?.Barcode ?? "",
                adj.ReasonCode, label,
                adj.QtyBefore, adj.QtyAfter, adj.Delta,
                adj.Notes, adj.AuthorisedBy, authorisedByUser?.FullName,
                createdByUser?.FullName ?? "", adj.CreatedAt));
        }

        return dtos;
    }
}
