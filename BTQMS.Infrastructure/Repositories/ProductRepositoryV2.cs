using BTQMS.Domain.Entities;
using BTQMS.Domain.Interfaces;
using BTQMS.Infrastructure.Data;
using BTQMS.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace BTQMS.Infrastructure.Repositories;

// ── Extended Product Repository (Sprint 1) ───────────────────────────────────
// Replaces the stub ProductRepository from Sprint 0
// Drop this file into BTQMS.Infrastructure/Repositories/

public class ProductRepositoryV2 : Repository<Product>, IProductRepository
{
    public ProductRepositoryV2(BtqmsDbContext db) : base(db) { }

    // ── Get product with all variants and their sizes ─────────────────────────
    public async Task<Product?> GetWithVariantsAsync(int productId,
        CancellationToken ct = default) =>
        await _db.Products
            .Include(p => p.Category)
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
                .ThenInclude(v => v.Size)
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
                .ThenInclude(v => v.Stock)
            .FirstOrDefaultAsync(p => p.ProductId == productId, ct);

    // ── Get all active products by category ───────────────────────────────────
    public async Task<IEnumerable<Product>> GetActiveByCategoryAsync(int categoryId,
        CancellationToken ct = default) =>
        await _db.Products
            .Include(p => p.Category)
            .Where(p => p.CategoryId == categoryId && p.IsActive && !p.IsDeleted)
            .OrderBy(p => p.Name)
            .ToListAsync(ct);

    // ── Check name uniqueness ─────────────────────────────────────────────────
    public async Task<bool> ExistsByNameAsync(string name, int? excludeId = null,
        CancellationToken ct = default) =>
        await _db.Products.AnyAsync(p =>
            p.Name.ToLower() == name.ToLower() &&
            !p.IsDeleted &&
            (excludeId == null || p.ProductId != excludeId), ct);

    // ── Get all with category (for list endpoint) ─────────────────────────────
    public override async Task<IEnumerable<Product>> GetAllAsync(
        CancellationToken ct = default) =>
        await _db.Products
            .Include(p => p.Category)
            .Where(p => !p.IsDeleted)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

    // ── Categories lookup ─────────────────────────────────────────────────────
    public async Task<IEnumerable<Category>> GetCategoriesAsync(
        CancellationToken ct = default) =>
        await _db.Categories
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder)
            .ToListAsync(ct);

    // ── Sizes lookup ──────────────────────────────────────────────────────────
    public async Task<IEnumerable<Size>> GetSizesAsync(
        CancellationToken ct = default) =>
        await _db.Sizes
            .Where(s => s.IsActive)
            .OrderBy(s => s.SortOrder)
            .ToListAsync(ct);

    // ── Search with pagination ────────────────────────────────────────────────
    public async Task<IEnumerable<Product>> SearchAsync(string? search,
        int? categoryId, string? brand, bool activeOnly,
        int skip, int take, CancellationToken ct = default)
    {
        var query = _db.Products
            .Include(p => p.Category)
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
            .Where(p => !p.IsDeleted);

        if (activeOnly)
            query = query.Where(p => p.IsActive);
        if (categoryId.HasValue)
            query = query.Where(p => p.CategoryId == categoryId.Value);
        if (!string.IsNullOrWhiteSpace(brand))
            query = query.Where(p => p.Brand.ToLower().Contains(brand.ToLower()));
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(p =>
                p.Name.ToLower().Contains(search.ToLower()) ||
                p.NameAr.Contains(search) ||
                p.Brand.ToLower().Contains(search.ToLower()) ||
                (p.Tags != null && p.Tags.ToLower().Contains(search.ToLower())));

        return await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip(skip).Take(take)
            .ToListAsync(ct);
    }

    // ── Count for pagination ──────────────────────────────────────────────────
    public async Task<int> CountAsync(string? search, int? categoryId,
        string? brand, bool activeOnly, CancellationToken ct = default)
    {
        var query = _db.Products.Where(p => !p.IsDeleted);
        if (activeOnly)    query = query.Where(p => p.IsActive);
        if (categoryId.HasValue) query = query.Where(p => p.CategoryId == categoryId.Value);
        if (!string.IsNullOrWhiteSpace(brand))
            query = query.Where(p => p.Brand.ToLower().Contains(brand.ToLower()));
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(p =>
                p.Name.ToLower().Contains(search.ToLower()) ||
                p.NameAr.Contains(search));
        return await query.CountAsync(ct);
    }
    public async Task<IEnumerable<Product>> GetAllAsync(CancellationToken ct = default, params Expression<Func<Product, object>>[] includes)
    {
        IQueryable<Product> query = _db.Set<Product>();

        foreach (var include in includes)
            query = query.Include(include);

        return await query.ToListAsync(ct);
    }
}

// ── Extended ProductVariant Repository (Sprint 1) ────────────────────────────
public class ProductVariantRepositoryV2 : Repository<ProductVariant>,
    IProductVariantRepository
{
    public ProductVariantRepositoryV2(BtqmsDbContext db) : base(db) { }

    public async Task<ProductVariant?> GetByIdAsync(int id,
    CancellationToken ct = default) =>
    await _db.ProductVariants
        .Include(v => v.Product).ThenInclude(p => p!.Category)
        .Include(v => v.Size)
        .Include(v => v.Stock)
        .FirstOrDefaultAsync(v => v.VariantId == id && !v.IsDeleted, ct);
    public async Task<ProductVariant?> GetByBarcodeAsync(string barcode,
        CancellationToken ct = default) =>
        await _db.ProductVariants
            .Include(v => v.Product).ThenInclude(p => p!.Category)
            .Include(v => v.Size)
            .Include(v => v.Stock)
            .FirstOrDefaultAsync(v => v.Barcode == barcode && !v.IsDeleted, ct);

    public async Task<ProductVariant?> GetWithStockAsync(int variantId, int branchId,
        CancellationToken ct = default) =>
        await _db.ProductVariants
            .Include(v => v.Size)
            .Include(v => v.Stock)
            .FirstOrDefaultAsync(v => v.VariantId == variantId && !v.IsDeleted, ct);

    public async Task<IEnumerable<ProductVariant>> GetLowStockAsync(int branchId,
        CancellationToken ct = default) =>
        await _db.ProductVariants
            .Include(v => v.Product)
            .Include(v => v.Size)
            .Include(v => v.Stock)
            .Where(v => v.IsActive && !v.IsDeleted &&
                        v.Stock != null &&
                        v.Stock.BranchId == branchId &&
                        v.Stock.QtyOnHand <= v.ReorderLevel)
            .OrderBy(v => v.Stock!.QtyOnHand)
            .ToListAsync(ct);

    public async Task<bool> BarcodeExistsAsync(string barcode, int? excludeId = null,
        CancellationToken ct = default) =>
        await _db.ProductVariants.AnyAsync(v =>
            v.Barcode == barcode &&
            !v.IsDeleted &&
            (excludeId == null || v.VariantId != excludeId), ct);
}
