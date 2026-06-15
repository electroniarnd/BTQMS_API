using BTQMS.Domain.Entities;

namespace BTQMS.Domain.Interfaces;

// ── Extended ISupplierRepository ──────────────────────────────────────────────
// Add these methods to ISupplierRepository in IRepositories.cs
public interface ISupplierRepositoryExtended : ISupplierRepository
{
    Task<bool> ExistsByNameAsync(string name, int? excludeId, CancellationToken ct = default);
}

// ── Extended IPurchaseOrderRepository ────────────────────────────────────────
// Add these methods to IPurchaseOrderRepository in IRepositories.cs
public interface IPurchaseOrderRepositoryExtended : IPurchaseOrderRepository
{
    Task<IEnumerable<PurchaseOrder>> GetAllWithSupplierAsync(CancellationToken ct = default);
    Task<int> CountBySupplierAsync(int supplierId, CancellationToken ct = default);
}

// ── Extended IGRNRepository ───────────────────────────────────────────────────
// Add these methods to IGRNRepository in IRepositories.cs
public interface IGRNRepositoryExtended : IGRNRepository
{
    Task<IEnumerable<GRN>> GetAllWithDetailsAsync(CancellationToken ct = default);
}
