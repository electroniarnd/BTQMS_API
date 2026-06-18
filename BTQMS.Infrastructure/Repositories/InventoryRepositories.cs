using BTQMS.Domain.Entities;
using BTQMS.Domain.Interfaces;
using BTQMS.Infrastructure.Data;
using BTQMS.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BTQMS.Infrastructure.Repositories;

// ── Supplier Repository V2 ────────────────────────────────────────────────────
public class SupplierRepositoryV2 : Repository<Supplier>, ISupplierRepository
{
    public SupplierRepositoryV2(BtqmsDbContext db) : base(db) { }

    public override async Task<IEnumerable<Supplier>> GetAllAsync(
        CancellationToken ct = default) =>
        await _db.Suppliers.OrderBy(s => s.Name).ToListAsync(ct);

    public async Task<bool> ExistsByNameAsync(string name, int? excludeId,
        CancellationToken ct = default) =>
        await _db.Suppliers.AnyAsync(s =>
            s.Name.ToLower() == name.ToLower() &&
            (excludeId == null || s.SupplierId != excludeId), ct);

    public async Task<int> CountBySupplierAsync(int supplierId,
        CancellationToken ct = default) =>
        await _db.PurchaseOrders.CountAsync(p => p.SupplierId == supplierId, ct);
}

// ── Purchase Order Repository V2 ──────────────────────────────────────────────
public class PurchaseOrderRepositoryV2 : Repository<PurchaseOrder>, IPurchaseOrderRepository
{
    public PurchaseOrderRepositoryV2(BtqmsDbContext db) : base(db) { }

    public async Task<PurchaseOrder?> GetWithLinesAsync(int poId,
        CancellationToken ct = default) =>
        await _db.PurchaseOrders
            .Include(p => p.Supplier)
            .Include(p => p.Lines)
            .FirstOrDefaultAsync(p => p.POId == poId, ct);

    public async Task<IEnumerable<PurchaseOrder>> GetAllWithSupplierAsync(
        CancellationToken ct = default) =>
        await _db.PurchaseOrders
            .Include(p => p.Supplier)
            .Include(p => p.Lines)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

    public async Task<string> GeneratePONumberAsync(CancellationToken ct = default)
    {
        var year  = DateTime.UtcNow.Year;
        var count = await _db.PurchaseOrders
            .CountAsync(p => p.CreatedAt.Year == year, ct);
        return $"PO-{year}-{(count + 1):D3}";
    }

    public async Task<int> CountBySupplierAsync(int supplierId,
        CancellationToken ct = default) =>
        await _db.PurchaseOrders.CountAsync(p => p.SupplierId == supplierId, ct);
}

// ── GRN Repository V2 ─────────────────────────────────────────────────────────
public class GRNRepositoryV2 : Repository<GRN>, IGRNRepository
{
    public GRNRepositoryV2(BtqmsDbContext db) : base(db) { }

    public async Task<GRN?> GetWithLinesAsync(int grnId,
        CancellationToken ct = default) =>
        await _db.GRNs
            .Include(g => g.Lines)
            .FirstOrDefaultAsync(g => g.GRNId == grnId, ct);

    public async Task<IEnumerable<GRN>> GetAllWithDetailsAsync(
        CancellationToken ct = default) =>
        await _db.GRNs
            .Include(g => g.Lines)
            .OrderByDescending(g => g.CreatedAt)
            .ToListAsync(ct);

    public async Task<string> GenerateGRNNumberAsync(CancellationToken ct = default)
    {
        var today = DateTime.UtcNow.Date;
        var count = await _db.GRNs
            .CountAsync(g => g.CreatedAt.Date == today, ct);
        return $"GRN-{DateTime.UtcNow:yyyyMMdd}-{(count + 1):D3}";
    }
}
