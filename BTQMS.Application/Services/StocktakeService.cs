using BTQMS.Application.DTOs;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;

// ── Stocktake Service ─────────────────────────────────────────────────────────
public interface IStocktakeService
{
    Task<StocktakeSessionDto>       StartAsync(StartStocktakeRequest req, int userId, CancellationToken ct = default);
    Task<StocktakeSessionDto>       GetByIdAsync(int sessionId, CancellationToken ct = default);
    Task<List<StocktakeSessionDto>> GetAllAsync(int branchId, string? status, CancellationToken ct = default);
    Task<StocktakeSessionDto>       RecordCountsAsync(int sessionId, RecordStocktakeCountRequest req, CancellationToken ct = default);
    Task<StocktakeSessionDto>       SubmitForApprovalAsync(int sessionId, CancellationToken ct = default);
    Task<StocktakeSessionDto>       ApproveAsync(int sessionId, ApproveStocktakeRequest req, int userId, CancellationToken ct = default);
    Task                            CancelAsync(int sessionId, int userId, CancellationToken ct = default);
}

public class StocktakeService : IStocktakeService
{
    private readonly IUnitOfWork               _uow;
    private readonly ILogger<StocktakeService> _logger;

    public StocktakeService(IUnitOfWork uow, ILogger<StocktakeService> logger)
    {
        _uow    = uow;
        _logger = logger;
    }

    // ── START SESSION ─────────────────────────────────────────────────────────
    // Snapshots current QtyOnHand for all variants (optionally filtered by category)
    public async Task<StocktakeSessionDto> StartAsync(StartStocktakeRequest req,
        int userId, CancellationToken ct = default)
    {
        // Prevent multiple in-progress sessions for the same branch
        var existing = await _uow.Stocktakes.GetInProgressAsync(req.BranchId, ct);
        if (existing != null)
            throw new BusinessRuleException(
                $"Session {existing.SessionNumber} is already in progress for this branch. " +
                "Complete or cancel it before starting a new one.",
                "STOCKTAKE_ALREADY_IN_PROGRESS");

        var sessionNumber = await _uow.Stocktakes.GenerateSessionNumberAsync(ct);
        var session = StocktakeSession.Create(sessionNumber, req.BranchId, req.CategoryId, userId);

        // Get all active variants (optionally filtered by category) with stock
        var stockLevels = await _uow.Stock.GetByBranchAsync(req.BranchId, ct);

        foreach (var stock in stockLevels)
        {
            var variant = await _uow.Variants.GetByIdAsync(stock.VariantId, ct);
            if (variant == null || !variant.IsActive) continue;

            if (req.CategoryId.HasValue && variant.Product?.CategoryId != req.CategoryId.Value)
                continue;

            session.AddLine(StocktakeLine.Create(0, stock.VariantId, stock.QtyOnHand));
        }

        if (session.TotalItems == 0)
            throw new BusinessRuleException(
                "No active variants with stock found for the selected criteria.",
                "STOCKTAKE_NO_ITEMS");

        await _uow.Stocktakes.AddAsync(session, ct);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Stocktake.Start", "StocktakeSession", sessionNumber, userId, null, null,
            $"Branch:{req.BranchId}, Items:{session.TotalItems}, CategoryId:{req.CategoryId}"), ct);

        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation("Stocktake {Number} started by {UserId} — {Count} items",
            sessionNumber, userId, session.TotalItems);

        return await MapToDtoAsync(session, ct);
    }

    // ── GET BY ID ─────────────────────────────────────────────────────────────
    public async Task<StocktakeSessionDto> GetByIdAsync(int sessionId,
        CancellationToken ct = default)
    {
        var session = await _uow.Stocktakes.GetWithLinesAsync(sessionId, ct)
            ?? throw new NotFoundException("StocktakeSession", sessionId);
        return await MapToDtoAsync(session, ct);
    }

    // ── GET ALL ───────────────────────────────────────────────────────────────
    public async Task<List<StocktakeSessionDto>> GetAllAsync(int branchId,
        string? status, CancellationToken ct = default)
    {
        var sessions = await _uow.Stocktakes.GetAllByBranchAsync(branchId, ct);

        if (!string.IsNullOrWhiteSpace(status))
            sessions = sessions.Where(s => s.Status.ToString() == status);

        var dtos = new List<StocktakeSessionDto>();
        foreach (var s in sessions.OrderByDescending(s => s.CreatedAt))
            dtos.Add(await MapToDtoAsync(s, ct));

        return dtos;
    }

    // ── RECORD COUNTS ─────────────────────────────────────────────────────────
    // Can be called multiple times — supports partial counting during the day
    public async Task<StocktakeSessionDto> RecordCountsAsync(int sessionId,
        RecordStocktakeCountRequest req, CancellationToken ct = default)
    {
        var session = await _uow.Stocktakes.GetWithLinesAsync(sessionId, ct)
            ?? throw new NotFoundException("StocktakeSession", sessionId);

        foreach (var lineReq in req.Lines)
            session.RecordCount(lineReq.VariantId, lineReq.CountedQty);

        _uow.Stocktakes.Update(session);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Stocktake {Number}: recorded {Count} counts ({Counted}/{Total} total)",
            session.SessionNumber, req.Lines.Count, session.CountedItems, session.TotalItems);

        return await MapToDtoAsync(session, ct);
    }

    // ── SUBMIT FOR APPROVAL ───────────────────────────────────────────────────
    public async Task<StocktakeSessionDto> SubmitForApprovalAsync(int sessionId,
        CancellationToken ct = default)
    {
        var session = await _uow.Stocktakes.GetWithLinesAsync(sessionId, ct)
            ?? throw new NotFoundException("StocktakeSession", sessionId);

        session.SubmitForApproval();
        _uow.Stocktakes.Update(session);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Stocktake {Number} submitted for approval — {Variances} variances found",
            session.SessionNumber, session.VarianceItems);

        return await MapToDtoAsync(session, ct);
    }

    // ── APPROVE — applies stock adjustments for every variance ───────────────
    public async Task<StocktakeSessionDto> ApproveAsync(int sessionId,
        ApproveStocktakeRequest req, int userId, CancellationToken ct = default)
    {
        var session = await _uow.Stocktakes.GetWithLinesAsync(sessionId, ct)
            ?? throw new NotFoundException("StocktakeSession", sessionId);

        await _uow.BeginTransactionAsync();
        try
        {
            session.Approve(userId, req.Notes);

            // Apply ADJ-02 (stocktake variance) for every line with a variance
            foreach (var line in session.Lines.Where(l => l.Variance is not 0 and not null))
            {
                var stock = await _uow.Stock.GetAsync(line.VariantId, session.BranchId, ct);
                if (stock == null) continue;

                var qtyBefore = stock.QtyOnHand;
                stock.Adjust(line.CountedQty!.Value);
                _uow.Stock.Update(stock);

                var adjustment = StockAdjustment.Create(
                    line.VariantId, session.BranchId, "ADJ-02",
                    qtyBefore, line.CountedQty.Value,
                    $"Stocktake {session.SessionNumber} — system:{line.SystemQty}, counted:{line.CountedQty}",
                    userId, userId);

                await _uow.Stock.AddAdjustmentAsync(adjustment, ct);
            }

            _uow.Stocktakes.Update(session);

            await _uow.AuditLog.LogAsync(AuditLog.Create(
                "Stocktake.Approve", "StocktakeSession", session.SessionNumber,
                userId, null, null,
                $"Variances:{session.VarianceItems}, TotalItems:{session.TotalItems}"), ct);

            await _uow.SaveChangesAsync(ct);
            await _uow.CommitAsync();

            _logger.LogInformation(
                "Stocktake {Number} approved by {UserId} — {Variances} adjustments applied",
                session.SessionNumber, userId, session.VarianceItems);

            return await MapToDtoAsync(session, ct);
        }
        catch
        {
            await _uow.RollbackAsync();
            throw;
        }
    }

    // ── CANCEL ────────────────────────────────────────────────────────────────
    public async Task CancelAsync(int sessionId, int userId, CancellationToken ct = default)
    {
        var session = await _uow.Stocktakes.GetWithLinesAsync(sessionId, ct)
            ?? throw new NotFoundException("StocktakeSession", sessionId);

        session.Cancel();
        _uow.Stocktakes.Update(session);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Stocktake.Cancel", "StocktakeSession", session.SessionNumber, userId), ct);

        await _uow.SaveChangesAsync(ct);
    }

    // ── Mapper ────────────────────────────────────────────────────────────────
    private async Task<StocktakeSessionDto> MapToDtoAsync(StocktakeSession session,
        CancellationToken ct)
    {
        var lineDtos = new List<StocktakeLineDto>();
        foreach (var line in session.Lines)
        {
            var variant = await _uow.Variants.GetByIdAsync(line.VariantId, ct);
            lineDtos.Add(new StocktakeLineDto(
                line.LineId, line.VariantId,
                variant?.Product?.Name ?? "", variant?.Color ?? "",
                variant?.Size?.Label ?? "", variant?.Barcode ?? "",
                line.SystemQty, line.CountedQty, line.Variance, line.IsCounted));
        }

        var createdByUser  = await _uow.Users.GetByIdAsync(session.CreatedBy, ct);
        var approvedByUser = session.ApprovedBy.HasValue
            ? await _uow.Users.GetByIdAsync(session.ApprovedBy.Value, ct) : null;

        return new StocktakeSessionDto(
            session.SessionId, session.SessionNumber, session.BranchId,
            session.Status.ToString(),
            session.TotalItems, session.CountedItems, session.VarianceItems,
            session.CreatedBy, createdByUser?.FullName ?? "",
            session.ApprovedBy, approvedByUser?.FullName,
            session.CreatedAt, session.ApprovedAt, lineDtos);
    }
}
