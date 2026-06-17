using BTQMS.Domain.Entities;
using BTQMS.Domain.Interfaces;
using BTQMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BTQMS.Infrastructure.Repositories;

// ════════════════════════════════════════════════════════════════════════════
// PART 1 — New interfaces (add to BTQMS.Domain/Interfaces/IRepositories.cs)
// ════════════════════════════════════════════════════════════════════════════

/*
ADD to IStockRepository interface:

Task<IEnumerable<StockAdjustment>> GetAdjustmentHistoryAsync(
    int? variantId, int branchId, CancellationToken ct = default);


ADD a new interface IStocktakeRepository:

public interface IStocktakeRepository
{
    Task<StocktakeSession?> GetWithLinesAsync(int sessionId, CancellationToken ct = default);
    Task<StocktakeSession?> GetInProgressAsync(int branchId, CancellationToken ct = default);
    Task<IEnumerable<StocktakeSession>> GetAllByBranchAsync(int branchId, CancellationToken ct = default);
    Task<string> GenerateSessionNumberAsync(CancellationToken ct = default);
    Task AddAsync(StocktakeSession session, CancellationToken ct = default);
    void Update(StocktakeSession session);
}


ADD to IUnitOfWork interface:

IStocktakeRepository Stocktakes { get; }


ADD to UnitOfWork class:

private IStocktakeRepository? _stocktakes;
public IStocktakeRepository Stocktakes => _stocktakes ??= new StocktakeRepository(_db);
*/

// ════════════════════════════════════════════════════════════════════════════
// PART 2 — Implementations (these classes go in this file)
// ════════════════════════════════════════════════════════════════════════════

// ── Extended Stock Repository methods ─────────────────────────────────────────
// ADD this method to the existing StockRepository class in Repositories.cs:
/*
public async Task<IEnumerable<StockAdjustment>> GetAdjustmentHistoryAsync(
    int? variantId, int branchId, CancellationToken ct = default)
{
    var query = _db.StockAdjustments.Where(a => a.BranchId == branchId);
    if (variantId.HasValue)
        query = query.Where(a => a.VariantId == variantId.Value);
    return await query.OrderByDescending(a => a.CreatedAt).ToListAsync(ct);
}
*/

// ── Stocktake Repository ───────────────────────────────────────────────────────
public class StocktakeRepository : IStocktakeRepository
{
    private readonly BtqmsDbContext _db;
    public StocktakeRepository(BtqmsDbContext db) => _db = db;

    public async Task<StocktakeSession?> GetWithLinesAsync(int sessionId,
        CancellationToken ct = default) =>
        await _db.StocktakeSessions
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.SessionId == sessionId, ct);

    public async Task<StocktakeSession?> GetInProgressAsync(int branchId,
        CancellationToken ct = default) =>
        await _db.StocktakeSessions
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s =>
                s.BranchId == branchId &&
                (s.Status == StocktakeStatus.InProgress ||
                 s.Status == StocktakeStatus.PendingApproval), ct);

    public async Task<IEnumerable<StocktakeSession>> GetAllByBranchAsync(int branchId,
        CancellationToken ct = default) =>
        await _db.StocktakeSessions
            .Include(s => s.Lines)
            .Where(s => s.BranchId == branchId)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(ct);

    public async Task<string> GenerateSessionNumberAsync(CancellationToken ct = default)
    {
        var today = DateTime.UtcNow.Date;
        var count = await _db.StocktakeSessions
            .CountAsync(s => s.CreatedAt.Date == today, ct);
        return $"ST-{DateTime.UtcNow:yyyyMMdd}-{(count + 1):D3}";
    }

    public async Task AddAsync(StocktakeSession session, CancellationToken ct = default) =>
        await _db.StocktakeSessions.AddAsync(session, ct);

    public void Update(StocktakeSession session) =>
        _db.StocktakeSessions.Update(session);
}
