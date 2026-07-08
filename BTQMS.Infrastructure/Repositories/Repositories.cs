using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using BTQMS.Domain.Notifications;
using BTQMS.Infrastructure.Data;
using BTQMS.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace BTQMS.Infrastructure.Repositories;

// ── Auth Service ──────────────────────────────────────────────────────────────
public interface IAuthService
{
    Task<LoginResponse>  LoginAsync(LoginRequest req, CancellationToken ct = default);
    Task<LoginResponse>  RefreshAsync(string refreshToken, CancellationToken ct = default);
    Task                 LogoutAsync(int userId, CancellationToken ct = default);
}

public class AuthService : IAuthService
{
    private readonly BtqmsDbContext    _db;
    private readonly IConfiguration  _config;

    public AuthService(BtqmsDbContext db, IConfiguration config)
    {
        _db     = db;
        _config = config;
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest req,
        CancellationToken ct = default)
    {
        var user = await _db.Users
            .FirstOrDefaultAsync(u => u.Email == req.Email && u.IsActive, ct)
            ?? throw new DomainException("Invalid credentials.", "INVALID_CREDENTIALS");

        if (user.IsLockedOut)
            throw new DomainException(
                "Account locked — too many failed attempts. Try again in 15 minutes.",
                "ACCOUNT_LOCKED");

        // Verify password (BCrypt)
        if (!BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
        {
            user.RecordFailedLogin();
            _db.Users.Update(user);
            await _db.SaveChangesAsync(ct);
            throw new DomainException("Invalid credentials.", "INVALID_CREDENTIALS");
        }

        user.RecordLogin();
        _db.Users.Update(user);
        await _db.SaveChangesAsync(ct);

        var token = GenerateAccessToken(user);
        return new LoginResponse(token, 900,
            new UserDto(user.UserId, user.FullName, user.FullNameAr,
                        user.Email, user.Role.ToString(), user.BranchId));
    }

    public Task<LoginResponse> RefreshAsync(string refreshToken,
        CancellationToken ct = default)
    {
        // TODO: Implement refresh token store (Redis or DB table)
        throw new NotImplementedException("Refresh token not yet implemented.");
    }

    public Task LogoutAsync(int userId, CancellationToken ct = default)
    {
        // TODO: Invalidate refresh token
        return Task.CompletedTask;
    }

    private string GenerateAccessToken(User user)
    {
        var key       = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(_config["Jwt:Key"]!));
        var creds     = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expiryMin = int.TryParse(
            _config["Jwt:AccessTokenExpiryMinutes"], out var m) ? m : 15;

        var claims = new[]
        {
            new Claim("sub",      user.UserId.ToString()),
            new Claim("email",    user.Email),
            new Claim("name",     user.FullName),
            new Claim("role",     user.Role.ToString()),
            new Claim("branchId", user.BranchId.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };

        var token = new JwtSecurityToken(
            issuer:             _config["Jwt:Issuer"],
            audience:           _config["Jwt:Audience"],
            claims:             claims,
            expires:            DateTime.UtcNow.AddMinutes(expiryMin),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

// ── ZATCA QR Service ──────────────────────────────────────────────────────────
// Implements ZATCA Phase 1 TLV Base64 encoding
// Spec: https://zatca.gov.sa/en/E-Invoicing/Introduction/Guidelines
public class ZatcaService : IZatcaService
{
    public string GenerateQrCode(string sellerName, string vatNumber,
        DateTime invoiceDate, decimal total, decimal vatAmount)
    {
        // TLV: Tag | Length | Value
        var tlv = new List<byte[]>
        {
            EncodeTlv(1, Encoding.UTF8.GetBytes(sellerName)),
            EncodeTlv(2, Encoding.UTF8.GetBytes(vatNumber)),
            EncodeTlv(3, Encoding.UTF8.GetBytes(invoiceDate.ToString("yyyy-MM-ddTHH:mm:ssZ"))),
            EncodeTlv(4, Encoding.UTF8.GetBytes(total.ToString("F2"))),
            EncodeTlv(5, Encoding.UTF8.GetBytes(vatAmount.ToString("F2"))),
        };

        var combined = tlv.SelectMany(b => b).ToArray();
        return Convert.ToBase64String(combined);
    }

    private static byte[] EncodeTlv(byte tag, byte[] value)
    {
        var result = new byte[2 + value.Length];
        result[0] = tag;
        result[1] = (byte)value.Length;
        Buffer.BlockCopy(value, 0, result, 2, value.Length);
        return result;
    }
}

// ── Receipt PDF Service (stub — implement with QuestPDF) ──────────────────────
public class ReceiptService : IReceiptService
{
    private readonly IConfiguration _config;

    public ReceiptService(IConfiguration config) => _config = config;

    public Task<string> GenerateAsync(BTQMS.Domain.Entities.Transaction txn,
        string zatcaQr, CancellationToken ct = default)
    {
        // TODO: Implement with QuestPDF
        // 1. Build receipt document (80mm thermal or A4 PDF)
        // 2. Upload to Azure Blob Storage
        // 3. Return public URL
        var url = $"https://receipts.boutique.sa/{txn.ReceiptNumber}.pdf";
        return Task.FromResult(url);
    }

    public Task SendEmailAsync(string receiptNumber, string toEmail,
        CancellationToken ct = default)
    {
        // TODO: Implement with Azure Communication Services
        return Task.CompletedTask;
    }
}

// ── Unit of Work ──────────────────────────────────────────────────────────────
//namespace BTQMS.Infrastructure.Repositories;

public class UnitOfWork : IUnitOfWork
{
    private readonly BtqmsDbContext _db;
    private IDbContextTransaction? _transaction;

    public UnitOfWork(BtqmsDbContext db) => _db = db;

    // Lazy-loaded repositories
    private IProductRepository?        _products;
    private IProductVariantRepository? _variants;
    private IStockRepository?          _stock;
    private ITransactionRepository?    _transactions;
    private ICustomerRepository?       _customers;
    private ISupplierRepository?       _suppliers;
    private IPurchaseOrderRepository?  _purchaseOrders;
    private IGRNRepository?            _grns;
    private IUserRepository?           _users;
    private IAuditLogRepository?       _auditLog;
    private IBranchRepository? _branches;
    private ICategoryRepository? _categories;
    private ISizeRepository? _sizes;
    private IProductImageRepository? _productImages;
    private ISystemSettingsRepository? _settings;
    private INotificationLogRepository? _notificationLogs;

    public IProductRepository        Products       => _products       ??= new ProductRepositoryV2(_db);
    public IProductVariantRepository Variants       => _variants       ??= new ProductVariantRepositoryV2(_db);
    public IStockRepository          Stock          => _stock          ??= new StockRepository(_db);
    public ITransactionRepository    Transactions   => _transactions   ??= new TransactionRepository(_db);
    public ICustomerRepository       Customers      => _customers      ??= new CustomerRepositoryV2(_db);
    public ISupplierRepository       Suppliers      => _suppliers      ??= new SupplierRepository(_db);
    public IPurchaseOrderRepository  PurchaseOrders => _purchaseOrders ??= new PurchaseOrderRepository(_db);
    public IGRNRepository            GRNs           => _grns           ??= new GRNRepository(_db);
    public IUserRepository           Users          => _users          ??= new UserRepository(_db);
    public IAuditLogRepository       AuditLog       => _auditLog       ??= new AuditLogRepository(_db);
    public IBranchRepository Branches => _branches ??= new BranchRepository(_db);
    private IStocktakeRepository? _stocktakes;
    public IStocktakeRepository Stocktakes => _stocktakes ??= new StocktakeRepository(_db);

    Domain.Interfaces.IBranchRepository IUnitOfWork.Branches => _branches ??= new BranchRepository(_db);

    public ICategoryRepository Categories => _categories ??= new CategoryRepository(_db);

    public ISizeRepository Sizes => _sizes ??= new SizeRepository(_db);

    public IProductImageRepository ProductImages => _productImages ??= new ProductImageRepository(_db);
    public ISystemSettingsRepository Settings =>  _settings ??= new SystemSettingsRepository(_db);
    public Task<int> SaveChangesAsync(CancellationToken ct = default) =>  _db.SaveChangesAsync(ct);
    public INotificationLogRepository NotificationLogs =>  _notificationLogs ??= new NotificationLogRepository(_db);
    public async Task BeginTransactionAsync() =>
        _transaction = await _db.Database.BeginTransactionAsync();

    public async Task CommitAsync()
    {
        if (_transaction != null)
        {
            await _transaction.CommitAsync();
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }

    public async Task RollbackAsync()
    {
        if (_transaction != null)
        {
            await _transaction.RollbackAsync();
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }

    public void Dispose()
    {
        _transaction?.Dispose();
        _db.Dispose();
    }

}

// ── Generic Repository base ───────────────────────────────────────────────────
public abstract class Repository<T> : BTQMS.Domain.Interfaces.IRepository<T> where T : class
{
    protected readonly BtqmsDbContext _db;
    protected Repository(BtqmsDbContext db) => _db = db;

    public virtual async Task<T?> GetByIdAsync(int id, CancellationToken ct = default) =>
        await _db.Set<T>().FindAsync(new object[] { id }, ct);

    public virtual async Task<IEnumerable<T>> GetAllAsync(CancellationToken ct = default) =>
        await _db.Set<T>().ToListAsync(ct);

    public virtual async Task AddAsync(T entity, CancellationToken ct = default) =>
        await _db.Set<T>().AddAsync(entity, ct);

    public virtual void Update(T entity) => _db.Set<T>().Update(entity);
    public virtual void Remove(T entity) => _db.Set<T>().Remove(entity);
}

// ── Concrete repositories (stub implementations) ──────────────────────────────
//using BTQMS.Domain.Entities;
//using BTQMS.Domain.Interfaces;

public class ProductRepositoryxxx : Repository<Product>, IProductRepository
{
    public ProductRepositoryxxx(BtqmsDbContext db) : base(db) { }

    public async Task<Product?> GetWithVariantsAsync(int id, CancellationToken ct = default) =>
        await _db.Products.Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.ProductId == id, ct);

    public async Task<IEnumerable<Product>> GetActiveByCategoryAsync(int catId,
        CancellationToken ct = default) =>
        await _db.Products.Where(p => p.CategoryId == catId && p.IsActive)
            .ToListAsync(ct);

    public async Task<bool> ExistsByNameAsync(string name, int? excludeId = null,
        CancellationToken ct = default) =>
        await _db.Products.AnyAsync(p =>
            p.Name == name && (excludeId == null || p.ProductId != excludeId), ct);

    public async Task<IEnumerable<Category>> GetCategoriesAsync(
        CancellationToken ct = default) =>
        await _db.Categories
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder)
            .ToListAsync(ct);

    public async Task<IEnumerable<Size>> GetSizesAsync(
        CancellationToken ct = default) =>
        await _db.Sizes
            .Where(s => s.IsActive)
            .OrderBy(s => s.SortOrder)
            .ToListAsync(ct);
}

public class ProductVariantRepositoryxxx : Repository<ProductVariant>, IProductVariantRepository
{
    public ProductVariantRepositoryxxx(BtqmsDbContext db) : base(db) { }

    public async Task<ProductVariant?> GetByBarcodeAsync(string barcode,
        CancellationToken ct = default) =>
        await _db.ProductVariants.Include(v => v.Stock)
            .FirstOrDefaultAsync(v => v.Barcode == barcode && v.IsActive, ct);

    public async Task<ProductVariant?> GetWithStockAsync(int variantId, int branchId,
        CancellationToken ct = default) =>
        await _db.ProductVariants
            .Include(v => v.Stock)
            .FirstOrDefaultAsync(v => v.VariantId == variantId, ct);

    public async Task<IEnumerable<ProductVariant>> GetLowStockAsync(int branchId,
        CancellationToken ct = default) =>
        await _db.ProductVariants
            .Include(v => v.Stock)
            .Where(v => v.IsActive && v.Stock != null &&
                        v.Stock.BranchId == branchId &&
                        v.Stock.QtyOnHand <= v.ReorderLevel)
            .ToListAsync(ct);

    public async Task<bool> BarcodeExistsAsync(string barcode, int? excludeId = null,
        CancellationToken ct = default) =>
        await _db.ProductVariants.AnyAsync(v =>
            v.Barcode == barcode &&
            (excludeId == null || v.VariantId != excludeId), ct);
}

public class StockRepository : IStockRepository
{
    private readonly BtqmsDbContext _db;
    public StockRepository(BtqmsDbContext db) => _db = db;

    public async Task<StockLevel?> GetAsync(int variantId, int branchId,
        CancellationToken ct = default) =>
        await _db.StockLevels.FindAsync(new object[] { variantId, branchId }, ct);

    public async Task<IEnumerable<StockLevel>> GetByBranchAsync(int branchId,
        CancellationToken ct = default) =>
        await _db.StockLevels.Where(s => s.BranchId == branchId).ToListAsync(ct);

    public async Task AddAsync(StockLevel stock, CancellationToken ct = default) =>
        await _db.StockLevels.AddAsync(stock, ct);

    public void Update(StockLevel stock) => _db.StockLevels.Update(stock);

    public async Task AddAdjustmentAsync(StockAdjustment adj, CancellationToken ct = default) =>
        await _db.StockAdjustments.AddAsync(adj, ct);
    public async Task<IEnumerable<StockAdjustment>> GetAdjustmentHistoryAsync(
    int? variantId, int branchId, CancellationToken ct = default)
    {
        var query = _db.StockAdjustments.Where(a => a.BranchId == branchId);
        if (variantId.HasValue)
            query = query.Where(a => a.VariantId == variantId.Value);
        return await query.OrderByDescending(a => a.CreatedAt).ToListAsync(ct);
    }
}

public class TransactionRepository : Repository<Transaction>, ITransactionRepository
{
    public TransactionRepository(BtqmsDbContext db) : base(db) { }

    public async Task<Transaction?> GetWithLinesAsync(int txnId, CancellationToken ct = default) =>
        await _db.Transactions
            .Include(t => t.Lines)
            .Include(t => t.Payments)
            .FirstOrDefaultAsync(t => t.TxnId == txnId, ct);

    public async Task<Transaction?> GetByReceiptNumberAsync(string receiptNumber,
        CancellationToken ct = default) =>
        await _db.Transactions
            .Include(t => t.Lines).Include(t => t.Payments)
            .FirstOrDefaultAsync(t => t.ReceiptNumber == receiptNumber, ct);

    public async Task<Transaction?> GetByReceiptNumberAsync(int id,
        CancellationToken ct = default) =>
        await _db.Transactions
            .Include(t => t.Lines).Include(t => t.Payments)
            .FirstOrDefaultAsync(t => t.TxnId == id, ct);
    public async Task<int> CountByDateAsync(int branchId, DateTime date,
        CancellationToken ct = default) =>
        await _db.Transactions.CountAsync(t =>
            t.BranchId == branchId &&
            t.CreatedAt.Date == date.Date, ct);

    public async Task<IEnumerable<Transaction>> GetByDateRangeAsync(int branchId,
        DateTime from, DateTime to, CancellationToken ct = default) =>
        await _db.Transactions
            .Where(t => t.BranchId == branchId &&
                        t.CreatedAt >= from && t.CreatedAt <= to)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync(ct);
}

public class SupplierRepository      : Repository<Supplier>,      ISupplierRepository      
{ 
    public SupplierRepository(BtqmsDbContext db)      : base(db) { }
    public async Task<bool> ExistsByNameAsync(string name, int? excludeId,
        CancellationToken ct = default) =>
        await _db.Suppliers.AnyAsync(s =>
            s.Name.ToLower() == name.ToLower() &&
            (excludeId == null || s.SupplierId != excludeId), ct);

    public async Task<int> CountBySupplierAsync(int supplierId,
        CancellationToken ct = default) =>
        await _db.PurchaseOrders.CountAsync(p => p.SupplierId == supplierId, ct);

}
public class UserRepository          : Repository<User>,           IUserRepository
{
    public UserRepository(BtqmsDbContext db) : base(db) { }
    public async Task<User?> GetByEmailAsync(string email, CancellationToken ct = default) =>
        await _db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
}

public class PurchaseOrderRepository : Repository<PurchaseOrder>, IPurchaseOrderRepository
{
    public PurchaseOrderRepository(BtqmsDbContext db) : base(db) { }

    public async Task<PurchaseOrder?> GetWithLinesAsync(int poId, CancellationToken ct = default) =>
        await _db.PurchaseOrders.Include(p => p.Lines)
            .FirstOrDefaultAsync(p => p.POId == poId, ct);

    public async Task<string> GeneratePONumberAsync(CancellationToken ct = default)
    {
        var count = await _db.PurchaseOrders.CountAsync(ct);
        return $"PO-{DateTime.UtcNow.Year}-{(count + 1):D3}";
    }
    public async Task<IEnumerable<PurchaseOrder>> GetAllWithSupplierAsync(
        CancellationToken ct = default) =>
        await _db.PurchaseOrders
            .Include(p => p.Supplier)
            .Include(p => p.Lines)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

    public async Task<int> CountBySupplierAsync(int supplierId,
        CancellationToken ct = default) =>
        await _db.PurchaseOrders.CountAsync(p => p.SupplierId == supplierId, ct);

}

public class GRNRepository : Repository<GRN>, IGRNRepository
{
    public GRNRepository(BtqmsDbContext db) : base(db) { }

    public async Task<GRN?> GetWithLinesAsync(int grnId, CancellationToken ct = default) =>
        await _db.GRNs.Include(g => g.Lines)
            .FirstOrDefaultAsync(g => g.GRNId == grnId, ct);

    public async Task<string> GenerateGRNNumberAsync(CancellationToken ct = default)
    {
        var count = await _db.GRNs.CountAsync(g =>
            g.CreatedAt.Date == DateTime.UtcNow.Date, ct);
        return $"GRN-{DateTime.UtcNow:yyyyMMdd}-{(count + 1):D3}";
    }
    public async Task<IEnumerable<GRN>> GetAllWithDetailsAsync(
        CancellationToken ct = default) =>
        await _db.GRNs
            .Include(g => g.Lines)
            .OrderByDescending(g => g.CreatedAt)
            .ToListAsync(ct);
}

public class AuditLogRepository : IAuditLogRepository
{
    private readonly BtqmsDbContext _db;
    public AuditLogRepository(BtqmsDbContext db) => _db = db;

    public async Task LogAsync(AuditLog entry, CancellationToken ct = default) =>
        await _db.AuditLogs.AddAsync(entry, ct);

    public async Task<IEnumerable<AuditLog>> GetRecentAsync(int take = 50,
        CancellationToken ct = default) =>
        await _db.AuditLogs.OrderByDescending(l => l.CreatedAt)
            .Take(take).ToListAsync(ct);
    public async Task<IEnumerable<AuditLog>> GetFilteredAsync(
    string? entityType, string? entityId,
    int? userId, string? action,
    DateTime? from, DateTime? to,
    CancellationToken ct = default)
    {
        var query = _db.AuditLogs.AsQueryable();
        if (!string.IsNullOrWhiteSpace(entityType))
            query = query.Where(l => l.EntityType == entityType);
        if (!string.IsNullOrWhiteSpace(entityId))
            query = query.Where(l => l.EntityId == entityId);
        if (userId.HasValue)
            query = query.Where(l => l.UserId == userId.Value);
        if (!string.IsNullOrWhiteSpace(action))
            query = query.Where(l => l.Action.Contains(action));
        if (from.HasValue)
            query = query.Where(l => l.CreatedAt >= from.Value);
        if (to.HasValue)
            query = query.Where(l => l.CreatedAt <= to.Value);
        return await query.OrderByDescending(l => l.CreatedAt).ToListAsync(ct);
    }
}
public class CategoryRepository : ICategoryRepository
{
    private readonly BtqmsDbContext _db;
    public CategoryRepository(BtqmsDbContext db) => _db = db;

    public async Task<Category?> GetByIdAsync(int id, CancellationToken ct = default) =>
        await _db.Categories.FindAsync(new object[] { id }, ct);

    public async Task<IEnumerable<Category>> GetAllAsync(CancellationToken ct = default) =>
        await _db.Categories
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder)
            .ToListAsync(ct);

    public async Task AddAsync(Category category, CancellationToken ct = default) =>
        await _db.Categories.AddAsync(category, ct);

    public void Update(Category category) =>
        _db.Categories.Update(category);
}
public class SizeRepository : ISizeRepository
{
    private readonly BtqmsDbContext _db;
    public SizeRepository(BtqmsDbContext db) => _db = db;

    public async Task<Size?> GetByIdAsync(int id, CancellationToken ct = default) =>
        await _db.Sizes.FindAsync(new object[] { id }, ct);

    public async Task<IEnumerable<Size>> GetAllAsync(CancellationToken ct = default) =>
        await _db.Sizes
            .OrderBy(c => c.SortOrder)
            .ToListAsync(ct);

    public async Task AddAsync(Size size, CancellationToken ct = default) =>
        await _db.Sizes.AddAsync(size, ct);

    public void Update(Size size) =>
        _db.Sizes.Update(size);
}

// ── SystemSettingsRepository ──────────────────────────────────────────────────
public class SystemSettingsRepository : ISystemSettingsRepository
{
    private readonly BtqmsDbContext _db;

    public SystemSettingsRepository(BtqmsDbContext db) => _db = db;

    public async Task<string?> GetValueAsync(string key, CancellationToken ct = default)
    {
        var setting = await _db.SystemSettings
            .FirstOrDefaultAsync(s => s.SettingKey == key, ct);
        return setting?.SettingValue;
    }

    public async Task<Dictionary<string, string?>> GetAllAsync(
        CancellationToken ct = default)
    {
        var settings = await _db.SystemSettings.ToListAsync(ct);
        return settings.ToDictionary(s => s.SettingKey, s => s.SettingValue);
    }

    public async Task SetValueAsync(string key, string? value,
        int updatedBy, CancellationToken ct = default)
    {
        var setting = await _db.SystemSettings
            .FirstOrDefaultAsync(s => s.SettingKey == key, ct);

        if (setting == null)
        {
            await _db.SystemSettings.AddAsync(
                SystemSetting.Create(key, value, updatedBy), ct);
        }
        else
        {
            setting.Update(value, updatedBy);
            _db.SystemSettings.Update(setting);
        }
    }

    public async Task SetManyAsync(Dictionary<string, string?> settings,
        int updatedBy, CancellationToken ct = default)
    {
        foreach (var kv in settings)
            await SetValueAsync(kv.Key, kv.Value, updatedBy, ct);
    }
}

// ── NotificationLogRepository ─────────────────────────────────────────────────
public class NotificationLogRepository : INotificationLogRepository
{
    private readonly BtqmsDbContext _db;

    public NotificationLogRepository(BtqmsDbContext db) => _db = db;

    public async Task LogAsync(NotificationLog log, CancellationToken ct = default) =>
        await _db.NotificationLogs.AddAsync(log, ct);

    public async Task<IEnumerable<NotificationLog>> GetByTxnIdAsync(int txnId,
        CancellationToken ct = default) =>
        await _db.NotificationLogs
            .Where(l => l.RelatedTxnId == txnId)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(ct);

    public async Task<IEnumerable<NotificationLog>> GetRecentAsync(int take = 50,
        CancellationToken ct = default) =>
        await _db.NotificationLogs
            .OrderByDescending(l => l.CreatedAt)
            .Take(take)
            .ToListAsync(ct);
}
