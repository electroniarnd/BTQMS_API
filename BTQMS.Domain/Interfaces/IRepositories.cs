using BTQMS.Domain.Entities;
using BTQMS.Domain.Notifications;
using System.Threading.Tasks;

namespace BTQMS.Domain.Interfaces;

// ── Unit of Work ──────────────────────────────────────────────────────────────
public interface IUnitOfWork : IDisposable
{
    IProductRepository        Products        { get; }
    IProductVariantRepository Variants        { get; }
    IStockRepository          Stock           { get; }
    ITransactionRepository    Transactions    { get; }
    ICustomerRepository       Customers       { get; }
    ISupplierRepository       Suppliers       { get; }
    IPurchaseOrderRepository  PurchaseOrders  { get; }
    IGRNRepository            GRNs            { get; }
    IUserRepository           Users           { get; }
    IAuditLogRepository       AuditLog        { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
    Task BeginTransactionAsync();
    Task CommitAsync();
    Task RollbackAsync();
    IStocktakeRepository Stocktakes { get; }
    IBranchRepository Branches { get; }
    ICategoryRepository Categories { get; }
    ISizeRepository Sizes { get; }
    IProductImageRepository ProductImages { get; }
    ISystemSettingsRepository Settings { get; }
    INotificationLogRepository NotificationLogs { get; }

}

// ── Generic repository ────────────────────────────────────────────────────────
public interface IRepository<T> where T : class
{
    Task<T?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IEnumerable<T>> GetAllAsync(CancellationToken ct = default);
    Task AddAsync(T entity, CancellationToken ct = default);
    void Update(T entity);
    void Remove(T entity);
}
public interface ISizeRepository
{
    Task<Size?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IEnumerable<Size>> GetAllAsync(CancellationToken ct = default);
    Task AddAsync(Size size, CancellationToken ct = default);
    void Update(Size size);
}
public interface ICategoryRepository
{
    Task<Category?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IEnumerable<Category>> GetAllAsync(CancellationToken ct = default);
    Task AddAsync(Category category, CancellationToken ct = default);
    void Update(Category category);
}
// ── Product repositories ──────────────────────────────────────────────────────
public interface IProductRepository : IRepository<Product>
{
    Task<IEnumerable<Category>> GetCategoriesAsync(CancellationToken ct = default);
    Task<IEnumerable<Size>> GetSizesAsync(CancellationToken ct = default);
    Task<Product?> GetWithVariantsAsync(int productId, CancellationToken ct = default);
    Task<IEnumerable<Product>> GetActiveByCategoryAsync(int categoryId, CancellationToken ct = default);
    Task<bool> ExistsByNameAsync(string name, int? excludeId = null, CancellationToken ct = default);
}

public interface IProductVariantRepository : IRepository<ProductVariant>
{
    Task<ProductVariant?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<ProductVariant?> GetByBarcodeAsync(string barcode, CancellationToken ct = default);
    Task<ProductVariant?> GetWithStockAsync(int variantId, int branchId, CancellationToken ct = default);
    Task<IEnumerable<ProductVariant>> GetLowStockAsync(int branchId, CancellationToken ct = default);
    Task<bool> BarcodeExistsAsync(string barcode, int? excludeId = null, CancellationToken ct = default);
}

// ── Stock repository ──────────────────────────────────────────────────────────
public interface IStockRepository
{
    Task<StockLevel?> GetAsync(int variantId, int branchId, CancellationToken ct = default);
    Task<IEnumerable<StockLevel>> GetByBranchAsync(int branchId, CancellationToken ct = default);
    Task AddAsync(StockLevel stock, CancellationToken ct = default);
    void Update(StockLevel stock);
    Task AddAdjustmentAsync(StockAdjustment adj, CancellationToken ct = default);
    Task<IEnumerable<StockAdjustment>> GetAdjustmentHistoryAsync(
    int? variantId, int branchId, CancellationToken ct = default);

}

// ── Transaction repository ────────────────────────────────────────────────────
public interface ITransactionRepository : IRepository<Transaction>
{
    Task<Transaction?> GetWithLinesAsync(int txnId, CancellationToken ct = default);
    Task<Transaction?> GetByReceiptNumberAsync(string receiptNumber, CancellationToken ct = default);
    Task<Transaction?> GetByReceiptNumberAsync(int id, CancellationToken ct = default);
    Task<int> CountByDateAsync(int branchId, DateTime date, CancellationToken ct = default);
    Task<IEnumerable<Transaction>> GetByDateRangeAsync(int branchId, DateTime from, DateTime to, CancellationToken ct = default);
}

// ── Customer repository ───────────────────────────────────────────────────────
public interface ICustomerRepository : IRepository<Customer>
{
    Task<Customer?> GetByPhoneAsync(string phone, CancellationToken ct = default);
    Task<IEnumerable<Customer>?> GetByPhoneSearchAsync(string phone, CancellationToken ct = default);
}

// ── Supplier / PO / GRN ───────────────────────────────────────────────────────
public interface ISupplierRepository      : IRepository<Supplier>
{
    // Sprint 2
    Task<bool> ExistsByNameAsync(string name, int? excludeId, CancellationToken ct = default);
    Task<int> CountBySupplierAsync(int supplierId, CancellationToken ct = default);

}
public interface IPurchaseOrderRepository : IRepository<PurchaseOrder>
{
    Task<PurchaseOrder?> GetWithLinesAsync(int poId, CancellationToken ct = default);
    Task<string> GeneratePONumberAsync(CancellationToken ct = default);
    // Sprint 2
    Task<IEnumerable<PurchaseOrder>> GetAllWithSupplierAsync(CancellationToken ct = default);
    Task<int> CountBySupplierAsync(int supplierId, CancellationToken ct = default);

}
public interface IGRNRepository : IRepository<GRN>
{
    Task<GRN?> GetWithLinesAsync(int grnId, CancellationToken ct = default);
    Task<string> GenerateGRNNumberAsync(CancellationToken ct = default);
    // Sprint 2
    Task<IEnumerable<GRN>> GetAllWithDetailsAsync(CancellationToken ct = default);
}

// ── User repository ───────────────────────────────────────────────────────────
public interface IUserRepository : IRepository<User>
{
    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
}

// ── Audit log ─────────────────────────────────────────────────────────────────
public interface IAuditLogRepository
{
    Task LogAsync(AuditLog entry, CancellationToken ct = default);
    Task<IEnumerable<AuditLog>> GetRecentAsync(int take = 50, CancellationToken ct = default);
    Task<IEnumerable<AuditLog>> GetFilteredAsync(
    string? entityType, string? entityId,
    int? userId, string? action,
    DateTime? from, DateTime? to,
    CancellationToken ct = default);
}
public interface IStocktakeRepository
{
    Task<StocktakeSession?> GetWithLinesAsync(int sessionId, CancellationToken ct = default);
    Task<StocktakeSession?> GetInProgressAsync(int branchId, CancellationToken ct = default);
    Task<IEnumerable<StocktakeSession>> GetAllByBranchAsync(int branchId, CancellationToken ct = default);
    Task<string> GenerateSessionNumberAsync(CancellationToken ct = default);
    Task AddAsync(StocktakeSession session, CancellationToken ct = default);
    void Update(StocktakeSession session);
}
public interface IBranchRepository : IRepository<Branch>
{
}
public interface ISystemSettingsRepository
{
    Task<string?> GetValueAsync(string key, CancellationToken ct = default);
    Task<Dictionary<string, string?>> GetAllAsync(CancellationToken ct = default);
    Task SetValueAsync(string key, string? value, int updatedBy, CancellationToken ct = default);
    Task SetManyAsync(Dictionary<string, string?> settings, int updatedBy, CancellationToken ct = default);
}
// ── INotificationLogRepository ────────────────────────────────────────────────
public interface INotificationLogRepository
{
    Task LogAsync(NotificationLog log, CancellationToken ct = default);
    Task<IEnumerable<NotificationLog>> GetByTxnIdAsync(int txnId, CancellationToken ct = default);
    Task<IEnumerable<NotificationLog>> GetRecentAsync(int take = 50, CancellationToken ct = default);
}