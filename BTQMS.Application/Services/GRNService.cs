using BTQMS.Application.DTOs;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Enums;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;

// ── GRN Service ───────────────────────────────────────────────────────────────
public interface IGRNService
{
    Task<List<GRNListDto>>  GetAllAsync(string? status, int? poId, CancellationToken ct = default);
    Task<GRNDetailDto>      GetByIdAsync(int grnId, CancellationToken ct = default);
    Task<GRNDetailDto>      CreateAsync(CreateGRNRequest req, int userId, CancellationToken ct = default);
    Task<GRNDetailDto>      ConfirmAsync(int grnId, int userId, CancellationToken ct = default);
    Task<List<LabelDto>>    GetLabelsAsync(int grnId, CancellationToken ct = default);
}

public class GRNService : IGRNService
{
    private readonly IUnitOfWork           _uow;
    private readonly ILogger<GRNService>   _logger;

    public GRNService(IUnitOfWork uow, ILogger<GRNService> logger)
    {
        _uow    = uow;
        _logger = logger;
    }

    // ── GET ALL ───────────────────────────────────────────────────────────────
    public async Task<List<GRNListDto>> GetAllAsync(string? status, int? poId,
        CancellationToken ct = default)
    {
        var grns = await _uow.GRNs.GetAllWithDetailsAsync(ct);

        if (!string.IsNullOrWhiteSpace(status))
            grns = grns.Where(g => g.Status.ToString() == status);
        if (poId.HasValue)
            grns = grns.Where(g => g.POId == poId.Value);

        return grns.OrderByDescending(g => g.CreatedAt)
            .Select(g => new GRNListDto(
                g.GRNId, g.GRNNumber, g.POId,
                null, // PONumber loaded separately
                g.BranchId, g.Status.ToString(),
                g.Lines.Count,
                g.Lines.Sum(l => l.ReceivedQty),
                g.Lines.Any(l => l.IsDiscrepancy),
                g.CreatedAt))
            .ToList();
    }

    // ── GET BY ID ─────────────────────────────────────────────────────────────
    public async Task<GRNDetailDto> GetByIdAsync(int grnId, CancellationToken ct = default)
    {
        var grn = await _uow.GRNs.GetWithLinesAsync(grnId, ct)
            ?? throw new NotFoundException("GRN", grnId);
        return await MapToDetailAsync(grn, ct);
    }

    // ── CREATE GRN ────────────────────────────────────────────────────────────
    public async Task<GRNDetailDto> CreateAsync(CreateGRNRequest req,
        int userId, CancellationToken ct = default)
    {
        PurchaseOrder? po = null;

        // If linked to a PO — validate it exists and is in a receivable state
        if (req.POId.HasValue)
        {
            po = await _uow.PurchaseOrders.GetWithLinesAsync(req.POId.Value, ct)
                ?? throw new NotFoundException("PurchaseOrder", req.POId.Value);

            if (po.Status == POStatus.Cancelled || po.Status == POStatus.Closed)
                throw new BusinessRuleException(
                    $"Cannot receive against a {po.Status} purchase order.",
                    "PO_INVALID_STATUS");

            if (po.Status == POStatus.Draft)
                throw new BusinessRuleException(
                    "Purchase order must be submitted before receiving.",
                    "PO_NOT_SUBMITTED");
        }

        // Validate all variants exist and are active
        foreach (var line in req.Lines)
        {
            var variant = await _uow.Variants.GetByIdAsync(line.VariantId, ct)
                ?? throw new NotFoundException("ProductVariant", line.VariantId);
            if (!variant.IsActive)
                throw new BusinessRuleException(
                    $"Variant {variant.Barcode} is not active.", "VARIANT_INACTIVE");
        }

        // Check for duplicate variants in GRN lines
        var duplicates = req.Lines.GroupBy(l => l.VariantId)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicates.Any())
            throw new BusinessRuleException(
                $"Duplicate variants in GRN lines: {string.Join(", ", duplicates)}",
                "DUPLICATE_GRN_LINE");

        var grnNumber = await _uow.GRNs.GenerateGRNNumberAsync(ct);
        var grn       = GRN.Create(grnNumber, req.BranchId, userId, req.POId);

        // Build GRN lines — detect discrepancies against PO
        foreach (var lineReq in req.Lines)
        {
            var isDiscrepancy = false;
            if (po != null)
            {
                var poLine = po.Lines.FirstOrDefault(l => l.VariantId == lineReq.VariantId);
                if (poLine == null)
                {
                    // Variant not in PO — treat as discrepancy (unexpected item)
                    isDiscrepancy = true;
                }
                else
                {
                    var pendingQty = poLine.OrderedQty - poLine.ReceivedQty;
                    isDiscrepancy  = lineReq.ReceivedQty != pendingQty;
                }
            }

            grn.AddLine(GRNLine.Create(0, lineReq.VariantId,
                lineReq.ReceivedQty, lineReq.UnitCost, isDiscrepancy));
        }

        await _uow.GRNs.AddAsync(grn, ct);
        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "GRN.Create", "GRN", grnNumber, userId, null, null,
            $"POId:{req.POId}, Lines:{req.Lines.Count}, " +
            $"Discrepancies:{grn.Lines.Count(l => l.IsDiscrepancy)}"), ct);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation("GRN {Number} created by {UserId}", grnNumber, userId);
        return await MapToDetailAsync(grn, ct);
    }

    // ── CONFIRM GRN ───────────────────────────────────────────────────────────
    // This is the critical step — updates StockLevels and weighted average cost
    public async Task<GRNDetailDto> ConfirmAsync(int grnId, int userId,
        CancellationToken ct = default)
    {
        var grn = await _uow.GRNs.GetWithLinesAsync(grnId, ct)
            ?? throw new NotFoundException("GRN", grnId);

        if (grn.Status == GRNStatus.Confirmed)
            throw new BusinessRuleException(
                "GRN is already confirmed.", "GRN_ALREADY_CONFIRMED");

        if (grn.Status == GRNStatus.Cancelled)
            throw new BusinessRuleException(
                "Cannot confirm a cancelled GRN.", "GRN_CANCELLED");

        await _uow.BeginTransactionAsync();
        try
        {
            // Process each GRN line
            foreach (var line in grn.Lines)
            {
                var variant = await _uow.Variants.GetByIdAsync(line.VariantId, ct)
                    ?? throw new NotFoundException("ProductVariant", line.VariantId);

                // Get or create stock level
                var stock = await _uow.Stock.GetAsync(line.VariantId, grn.BranchId, ct);
                if (stock == null)
                {
                    stock = StockLevel.Create(line.VariantId, grn.BranchId);
                    await _uow.Stock.AddAsync(stock, ct);
                    await _uow.SaveChangesAsync(ct); // save to get ID
                    stock = await _uow.Stock.GetAsync(line.VariantId, grn.BranchId, ct)!;
                }

                var oldQty  = stock!.QtyOnHand;
                var oldCost = variant.CostPrice;

                // Update weighted average cost
                var newAvgCost = CostService.WeightedAvg(
                    oldQty, oldCost, line.ReceivedQty, line.UnitCost);

                variant.UpdateCostPrice(newAvgCost, userId);
                _uow.Variants.Update(variant);

                // Increment stock
                stock.Receive(line.ReceivedQty);
                _uow.Stock.Update(stock);

                // Log each line update
                await _uow.AuditLog.LogAsync(AuditLog.Create(
                    "GRN.Confirm.StockUpdate", "StockLevel",
                    $"{line.VariantId}:{grn.BranchId}", userId, null,
                    $"Qty:{oldQty}, Cost:{oldCost:F4}",
                    $"Qty:{stock.QtyOnHand}, Cost:{newAvgCost:F4}"), ct);
            }

            // Update PO received quantities if linked
            if (grn.POId.HasValue)
            {
                var po = await _uow.PurchaseOrders.GetWithLinesAsync(grn.POId.Value, ct);
                if (po != null)
                {
                    foreach (var grnLine in grn.Lines)
                    {
                        var poLine = po.Lines
                            .FirstOrDefault(l => l.VariantId == grnLine.VariantId);
                        if (poLine != null)
                            poLine.UpdateReceived(grnLine.ReceivedQty);
                    }

                    // Update PO status
                    po.UpdateReceiveStatus();
                    _uow.PurchaseOrders.Update(po);
                }
            }

            // Confirm the GRN
            grn.Confirm(userId);
            _uow.GRNs.Update(grn);

            await _uow.AuditLog.LogAsync(AuditLog.Create(
                "GRN.Confirm", "GRN", grn.GRNNumber, userId, null, null,
                $"Lines:{grn.Lines.Count}, " +
                $"TotalReceived:{grn.Lines.Sum(l => l.ReceivedQty)}"), ct);

            await _uow.SaveChangesAsync(ct);
            await _uow.CommitAsync();

            _logger.LogInformation(
                "GRN {Number} confirmed by {UserId} — {Count} lines, {Total} units",
                grn.GRNNumber, userId, grn.Lines.Count,
                grn.Lines.Sum(l => l.ReceivedQty));

            return await MapToDetailAsync(grn, ct);
        }
        catch
        {
            await _uow.RollbackAsync();
            throw;
        }
    }

    // ── GET LABELS ────────────────────────────────────────────────────────────
    // Returns label data for all variants in the GRN for printing
    public async Task<List<LabelDto>> GetLabelsAsync(int grnId,
        CancellationToken ct = default)
    {
        var grn = await _uow.GRNs.GetWithLinesAsync(grnId, ct)
            ?? throw new NotFoundException("GRN", grnId);

        if (grn.Status != GRNStatus.Confirmed)
            throw new BusinessRuleException(
                "Labels can only be printed for confirmed GRNs.", "GRN_NOT_CONFIRMED");

        var labels = new List<LabelDto>();
        foreach (var line in grn.Lines)
        {
            var variant = await _uow.Variants.GetByIdAsync(line.VariantId, ct);
            if (variant == null) continue;

            labels.Add(new LabelDto(
                variant.VariantId,
                variant.Product?.Name ?? "",
                variant.Color,
                variant.Size?.Label ?? "",
                variant.Barcode,
                variant.SellingPrice,
                line.ReceivedQty));
        }

        return labels;
    }

    // ── Mapper ────────────────────────────────────────────────────────────────
    private async Task<GRNDetailDto> MapToDetailAsync(GRN grn, CancellationToken ct)
    {
        // Load PO number if linked
        string? poNumber = null;
        if (grn.POId.HasValue)
        {
            var po = await _uow.PurchaseOrders.GetByIdAsync(grn.POId.Value, ct);
            poNumber = po?.PONumber;
        }

        var lineDtos      = new List<GRNLineDetailDto>();
        var discrepancies = new List<DiscrepancyDto>();

        // Load PO lines for comparison
        Dictionary<int, POLine> poLines = new();
        if (grn.POId.HasValue)
        {
            var po = await _uow.PurchaseOrders.GetWithLinesAsync(grn.POId.Value, ct);
            if (po != null)
                poLines = po.Lines.ToDictionary(l => l.VariantId);
        }

        foreach (var line in grn.Lines)
        {
            var variant = await _uow.Variants.GetByIdAsync(line.VariantId, ct);
            var orderedQty = poLines.TryGetValue(line.VariantId, out var poLine)
                ? poLine.OrderedQty : (int?)null;

            lineDtos.Add(new GRNLineDetailDto(
                line.GRNLineId, line.VariantId,
                variant?.Product?.Name ?? "",
                variant?.Color ?? "",
                variant?.Size?.Label ?? "",
                variant?.Barcode ?? "",
                line.ReceivedQty,
                orderedQty,
                line.UnitCost,
                line.ReceivedQty * line.UnitCost,
                line.IsDiscrepancy));

            if (line.IsDiscrepancy)
            {
                discrepancies.Add(new DiscrepancyDto(
                    line.VariantId,
                    $"{variant?.Color} / {variant?.Size?.Label}",
                    orderedQty ?? 0,
                    line.ReceivedQty,
                    line.ReceivedQty - (orderedQty ?? 0)));
            }
        }

        // Load confirmedBy user name
        string? confirmedByName = null;
        if (grn.ConfirmedBy.HasValue)
        {
            var confirmedUser = await _uow.Users.GetByIdAsync(grn.ConfirmedBy.Value, ct);
            confirmedByName   = confirmedUser?.FullName;
        }

        return new GRNDetailDto(
            grn.GRNId, grn.GRNNumber, grn.POId, poNumber,
            grn.BranchId, grn.Status.ToString(),
            grn.Notes, grn.ConfirmedBy, confirmedByName,
            grn.ConfirmedAt, grn.CreatedAt,
            lineDtos, discrepancies);
    }
}
