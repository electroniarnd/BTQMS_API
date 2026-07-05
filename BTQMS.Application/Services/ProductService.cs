using BTQMS.Application.DTOs;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;

// ── Product Service Interface ─────────────────────────────────────────────────
public interface IProductService
{
    Task<PagedResult<ProductListDto>>  GetAllAsync(ProductQueryParams query, CancellationToken ct = default);
    Task<ProductDetailDto>             GetByIdAsync(int productId, bool includeCost, CancellationToken ct = default);
    Task<VariantDetailDto>             GetByBarcodeAsync(string barcode, int branchId, CancellationToken ct = default);
    Task<ProductDetailDto>             CreateAsync(CreateProductRequest req, int userId, CancellationToken ct = default);
    Task<ProductDetailDto>             UpdateAsync(int productId, UpdateProductRequest req, int userId, CancellationToken ct = default);
    Task                               DeleteAsync(int productId, int userId, CancellationToken ct = default);
    Task<VariantDetailDto>             CreateVariantAsync(CreateVariantRequest req, int userId, CancellationToken ct = default);
    Task<VariantDetailDto>             UpdateVariantAsync(int variantId, UpdateVariantRequest req, int userId, CancellationToken ct = default);
    Task                               DeactivateVariantAsync(int variantId, int userId, CancellationToken ct = default);
    Task<List<CategoryDto>>            GetCategoriesAsync(CancellationToken ct = default);
    Task<List<SizeDto>>                GetSizesAsync(CancellationToken ct = default);
    Task<VariantDetailDto> GetVariantByIdAsync(int variantId, bool includeCost, CancellationToken ct = default);
    Task<PagedResult<VariantDetailDto>> GetAllVariantsAsync(int? categoryId, string? search, bool activeOnly, int page, int pageSize, bool includeCost, CancellationToken ct = default);


}

// ── Product Service Implementation ───────────────────────────────────────────
public class ProductService : IProductService
{
    private readonly IUnitOfWork             _uow;
    private readonly IBarcodeService         _barcodeSvc;
    private readonly ILogger<ProductService> _logger;

    public ProductService(IUnitOfWork uow, IBarcodeService barcodeSvc,
        ILogger<ProductService> logger)
    {
        _uow        = uow;
        _barcodeSvc = barcodeSvc;
        _logger     = logger;
    }

    // ── GET ALL (paged) ───────────────────────────────────────────────────────
    public async Task<PagedResult<ProductListDto>> GetAllAsync(
        ProductQueryParams query, CancellationToken ct = default)
    {
        var all = await _uow.Products.GetAllAsync(ct);

        var filtered = all.AsQueryable();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.ToLower();
            filtered = filtered.Where(p =>
                p.Name.ToLower().Contains(s) ||
                p.NameAr.Contains(s) ||
                p.Brand.ToLower().Contains(s) ||
                (p.Tags != null && p.Tags.ToLower().Contains(s)));
        }
        if (query.CategoryId.HasValue)
            filtered = filtered.Where(p => p.CategoryId == query.CategoryId.Value);
        if (!string.IsNullOrWhiteSpace(query.Brand))
            filtered = filtered.Where(p => p.Brand.ToLower().Contains(query.Brand.ToLower()));
        if (query.ActiveOnly == true)
            filtered = filtered.Where(p => p.IsActive);

        var total = filtered.Count();

        var items = filtered
            .OrderByDescending(p => p.CreatedAt)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToList();

        var dtos = new List<ProductListDto>();
        foreach (var p in items)
        {
            var product    = await _uow.Products.GetWithVariantsAsync(p.ProductId, ct);
            var variants   = product?.Variants ?? new List<ProductVariant>().AsReadOnly();
            var totalStock = 0;
            foreach (var v in variants.Where(v => v.IsActive))
            {
                var stock = await _uow.Stock.GetAsync(v.VariantId, 1, ct);
                totalStock += stock?.QtyAvailable ?? 0;
            }
            dtos.Add(MapToListDto(p, variants.Count, totalStock));
        }

        return new PagedResult<ProductListDto>(
            dtos, total, query.Page, query.PageSize,
            (int)Math.Ceiling((double)total / query.PageSize));
    }

    // ── GET BY ID ─────────────────────────────────────────────────────────────
    public async Task<ProductDetailDto> GetByIdAsync(int productId, bool includeCost,
        CancellationToken ct = default)
    {
        var product = await _uow.Products.GetWithVariantsAsync(productId, ct)
            ?? throw new NotFoundException("Product", productId);
        return await MapToDetailDtoAsync(product, includeCost, ct);
    }

    // ── GET BY BARCODE ────────────────────────────────────────────────────────
    public async Task<VariantDetailDto> GetByBarcodeAsync(string barcode, int branchId,
        CancellationToken ct = default)
    {
        var variant = await _uow.Variants.GetByBarcodeAsync(barcode, ct)
            ?? throw new NotFoundException("ProductVariant", barcode);

        if (!variant.IsActive)
            throw new BusinessRuleException(
                $"Variant '{barcode}' is not available for sale.", "VARIANT_INACTIVE");

        var stock = await _uow.Stock.GetAsync(variant.VariantId, branchId, ct);
        return await MapToVariantDtoAsync(variant, stock, variant.Size?.Label ?? "", true, ct);

    }

    // ── CREATE PRODUCT ────────────────────────────────────────────────────────
    // ── CREATE PRODUCT ────────────────────────────────────────────────────────────
    public async Task<ProductDetailDto> CreateAsync(CreateProductRequest req,
        int userId, CancellationToken ct = default)
    {
        // ── Step 1: Resolve CategoryId ─────────────────────────────────────────
        int categoryId;

        if (req.CategoryId.HasValue && req.CategoryId > 0)
        {
            // CategoryId explicitly provided — validate it exists
            var categories = await GetCategoriesAsync(ct);
            if (!categories.Any(c => c.CategoryId == req.CategoryId.Value))
                throw new NotFoundException("Category", req.CategoryId.Value);

            categoryId = req.CategoryId.Value;
        }
        else if (!string.IsNullOrWhiteSpace(req.Category))
        {
            // CategoryName provided — check if it already exists (case-insensitive)
            var categories = await GetCategoriesAsync(ct);
            var existing = categories.FirstOrDefault(c =>
                string.Equals(c.Name, req.Category.Trim(),
                    StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                // Already exists — use it
                categoryId = existing.CategoryId;
                _logger.LogInformation(
                    "Category '{Name}' already exists (Id={Id}) — using existing.",
                    req.Category, categoryId);
            }
            else
            {
                // Does not exist — auto-create it
                var maxSort = categories.Any() ? categories.Max(c => c.SortOrder) : 0;
                var newCat = new Category();
                SetProp(newCat, "Name", req.Category.Trim());
                SetProp(newCat, "NameAr", req.CategoryAr?.Trim() ?? "");
                SetProp(newCat, "SortOrder", maxSort + 10);
                SetProp(newCat, "IsActive", true);

                await _uow.Categories.AddAsync(newCat, ct);
                await _uow.SaveChangesAsync(ct);

                categoryId = newCat.CategoryId;
                _logger.LogInformation(
                    "Category '{Name}' (Id={Id}) auto-created during product create.",
                    req.Category, categoryId);

                await _uow.AuditLog.LogAsync(AuditLog.Create(
                    "Category.AutoCreate", "Category",
                    categoryId.ToString(), userId, null, null,
                    $"Name:{req.Category}, CreatedWithProduct:{req.Name}"), ct);
                await _uow.SaveChangesAsync(ct);
            }
        }
        else
        {
            throw new BusinessRuleException(
                "Either CategoryId or CategoryName must be provided.",
                "CATEGORY_REQUIRED");
        }

        // ── Step 2: Check duplicate product name ────────────────────────────────
        var exists = await _uow.Products.ExistsByNameAsync(req.Name, null, ct);
        if (exists)
            throw new BusinessRuleException(
                $"A product named '{req.Name}' already exists.",
                "DUPLICATE_PRODUCT_NAME");

        // ── Step 3: Create product ──────────────────────────────────────────────
        var product = Product.Create(
            req.Name,
            req.NameAr ?? "",
            categoryId,
            req.Brand ?? "",
            userId,
            req.Description,
            req.DescriptionAr,
            req.Season,
            req.Tags);

        await _uow.Products.AddAsync(product, ct);
        await _uow.SaveChangesAsync(ct);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Product.Create", "Product", product.ProductId.ToString(),
            userId, null, null,
            $"Name:{req.Name}, CategoryId:{categoryId}"), ct);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Product '{Name}' (Id={Id}) created in category {CategoryId} by user {UserId}",
            req.Name, product.ProductId, categoryId, userId);

        return await MapToDetailDtoAsync(product, true, ct);
    }

    // Helper to set private properties (already in ProductService)
    private static void SetProp(object obj, string name, object? value) =>
        obj.GetType().GetProperty(name)?.SetValue(obj, value);
    // ── UPDATE PRODUCT ────────────────────────────────────────────────────────
    public async Task<ProductDetailDto> UpdateAsync(int productId,
        UpdateProductRequest req, int userId, CancellationToken ct = default)
    {
        var product = await _uow.Products.GetWithVariantsAsync(productId, ct)
            ?? throw new NotFoundException("Product", productId);

        var exists = await _uow.Products.ExistsByNameAsync(req.Name, productId, ct);
        if (exists)
            throw new BusinessRuleException(
                $"Another product named '{req.Name}' already exists.",
                "DUPLICATE_PRODUCT_NAME");

        var oldValues = $"Name:{product.Name}, Active:{product.IsActive}";

        product.Update(
            req.Name,
            req.NameAr ?? "",
            req.Brand ?? "",
            req.Description,
            req.DescriptionAr,
            req.Season,
            req.Tags,
            userId);

        if (!req.IsActive) product.Deactivate(userId);

        _uow.Products.Update(product);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Product.Update", "Product", productId.ToString(),
            userId, null, oldValues,
            $"Name:{req.Name}, Active:{req.IsActive}"), ct);

        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation("Product {Id} updated by user {UserId}", productId, userId);
        return await MapToDetailDtoAsync(product, true, ct);
    }

    // ── SOFT DELETE ───────────────────────────────────────────────────────────
    public async Task DeleteAsync(int productId, int userId, CancellationToken ct = default)
    {
        var product = await _uow.Products.GetByIdAsync(productId, ct)
            ?? throw new NotFoundException("Product", productId);

        product.SoftDelete(userId);
        _uow.Products.Update(product);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Product.Delete", "Product", productId.ToString(), userId), ct);

        await _uow.SaveChangesAsync(ct);
        _logger.LogInformation("Product {Id} deleted by user {UserId}", productId, userId);
    }

    // ── CREATE VARIANT ────────────────────────────────────────────────────────
    public async Task<VariantDetailDto> CreateVariantAsync(CreateVariantRequest req,
        int userId, CancellationToken ct = default)
    {
        var product = await _uow.Products.GetByIdAsync(req.ProductId, ct)
            ?? throw new NotFoundException("Product", req.ProductId);


        string barcode;
        if (!string.IsNullOrWhiteSpace(req.Barcode))
        {
            if (!_barcodeSvc.IsValidEan13(req.Barcode))
                throw new BusinessRuleException(
                    $"Barcode '{req.Barcode}' is not a valid EAN-13 barcode.",
                    "INVALID_BARCODE");

            var barcodeExists = await _uow.Variants.BarcodeExistsAsync(req.Barcode, null, ct);
            if (barcodeExists)
                throw new BusinessRuleException(
                    $"Barcode '{req.Barcode}' is already assigned to another variant.",
                    "DUPLICATE_BARCODE");

            barcode = req.Barcode;
        }
        else
        {
            barcode = await _barcodeSvc.GenerateAsync(ct);
        }

        // ── Step 1: Resolve CategoryId ─────────────────────────────────────────
        int sizeId;

        if (req.SizeId.HasValue && req.SizeId > 0)
        {
            // SizeId explicitly provided — validate it exists
            var sizes = await GetSizesAsync(ct);
            if (!sizes.Any(c => c.SizeId == req.SizeId.Value))
                throw new NotFoundException("Size", req.SizeId.Value);

            sizeId = req.SizeId.Value;
        }
        else if (!string.IsNullOrWhiteSpace(req.SizeLabel))
        {
            // Size Label provided — check if it already exists (case-insensitive)
            var sizes = await GetSizesAsync(ct);
            var existing = sizes.FirstOrDefault(c =>
                string.Equals(c.Label, req.SizeLabel.Trim(),
                    StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                // Already exists — use it
                sizeId = existing.SizeId;
                _logger.LogInformation(
                    "Size '{Label}' already exists (Id={Id}) — using existing.",
                    req.SizeLabel, sizeId);
            }
            else
            {
                // Does not exist — auto-create it
                var maxSort = sizes.Any() ? sizes.Max(c => c.SortOrder) : 0;
                var newSize = new Size();
                SetProp(newSize, "Label", req.SizeLabel.Trim());
                SetProp(newSize, "SortOrder", maxSort + 10);
  
                await _uow.Sizes.AddAsync(newSize, ct);
                await _uow.SaveChangesAsync(ct);

                sizeId = newSize.SizeId;
                _logger.LogInformation(
                    "Size '{Label}' (Id={Id}) auto-created during product create.",
                    req.SizeLabel, sizeId);

                await _uow.AuditLog.LogAsync(AuditLog.Create(
                    "Size.AutoCreate", "Size",
                    sizeId.ToString(), userId, null, null,
                    $"Name:{req.SizeLabel}, CreatedWithProduct:{req.SizeLabel}"), ct);
                await _uow.SaveChangesAsync(ct);
            }
        }
        else
        {
            throw new BusinessRuleException(
                "Either SizeId or SizeLabel must be provided.",
                "SIZE_REQUIRED");
        }
        var variant = ProductVariant.Create(
            req.ProductId, req.Color, req.ColorAr ?? "",
            req.ColorHex, req.SizeId ?? 1, req.SizeLabel, barcode,
            req.CostPrice, req.SellingPrice,
            (int?)req.MaxDiscountPct, req.ReorderLevel, userId);

        await _uow.Variants.AddAsync(variant, ct);
        await _uow.SaveChangesAsync(ct);

        var stock = StockLevel.Create(variant.VariantId, 1);
        await _uow.Stock.AddAsync(stock, ct);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Variant.Create", "ProductVariant", variant.VariantId.ToString(),
            userId, null, null,
            $"Product:{req.ProductId}, Barcode:{barcode}, Color:{req.Color}"), ct);

        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Variant {Barcode} created for product {ProductId} by user {UserId}",
            barcode, req.ProductId, userId);

        return await MapToVariantDtoAsync(variant, stock, "", true, ct);
    }

    // ── UPDATE VARIANT ────────────────────────────────────────────────────────
    public async Task<VariantDetailDto> UpdateVariantAsync(int variantId,
        UpdateVariantRequest req, int userId, CancellationToken ct = default)
    {
        var variant = await _uow.Variants.GetByIdAsync(variantId, ct)
            ?? throw new NotFoundException("ProductVariant", variantId);

        var oldCost = variant.CostPrice;
        variant.UpdateCostPrice(req.CostPrice, userId);
        if (!req.IsActive) variant.Deactivate(userId);

        _uow.Variants.Update(variant);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Variant.Update", "ProductVariant", variantId.ToString(),
            userId, null,
            $"Cost:{oldCost}, Active:{variant.IsActive}",
            $"Cost:{req.CostPrice}, Active:{req.IsActive}"), ct);

        await _uow.SaveChangesAsync(ct);

        var stock = await _uow.Stock.GetAsync(variantId, 1, ct);
        return await MapToVariantDtoAsync(variant, stock, "", true, ct);
    }

    // ── DEACTIVATE VARIANT ────────────────────────────────────────────────────
    public async Task DeactivateVariantAsync(int variantId, int userId,
        CancellationToken ct = default)
    {
        var variant = await _uow.Variants.GetByIdAsync(variantId, ct)
            ?? throw new NotFoundException("ProductVariant", variantId);

        variant.Deactivate(userId);
        _uow.Variants.Update(variant);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Variant.Deactivate", "ProductVariant", variantId.ToString(), userId), ct);

        await _uow.SaveChangesAsync(ct);
    }

    // ── LOOKUPS ───────────────────────────────────────────────────────────────
    public async Task<List<CategoryDto>> GetCategoriesAsync(CancellationToken ct = default)
    {
        var cats = await _uow.Categories.GetAllAsync(ct);
        return cats.Select(c => new CategoryDto(
            c.CategoryId, c.Name, c.NameAr, c.SortOrder))
            .OrderBy(c => c.SortOrder).ToList();
    }
    public async Task<List<SizeDto>> GetSizesAsync(CancellationToken ct = default)
    {
        var sizes = await _uow.Products.GetSizesAsync(ct);
        return sizes.Select(s => new SizeDto(
            s.SizeId, s.Label, s.ScaleName, s.SortOrder))
            .OrderBy(s => s.SortOrder).ToList();
    }
    // ── GET VARIANT BY ID ─────────────────────────────────────────────────────
    public async Task<VariantDetailDto> GetVariantByIdAsync(int variantId,
        bool includeCost, CancellationToken ct = default)
    {
        var variant = await _uow.Variants.GetByIdAsync(variantId, ct)
            ?? throw new NotFoundException("ProductVariant", variantId);
        var stock = await _uow.Stock.GetAsync(variantId, 1, ct);
        return await MapToVariantDtoAsync(variant, stock, variant.Size?.Label ?? "", includeCost, ct);
    }

    // ── GET ALL VARIANTS (paged flat list) ────────────────────────────────────
    public async Task<PagedResult<VariantDetailDto>> GetAllVariantsAsync(
        int? categoryId, string? search, bool activeOnly,
        int page, int pageSize, bool includeCost,
        CancellationToken ct = default)
    {
        var products = await _uow.Products.GetAllAsync(ct);

        if (activeOnly) products = products.Where(p => p.IsActive);
        if (categoryId.HasValue) products = products.Where(p => p.CategoryId == categoryId.Value);

        var allVariants = new List<VariantDetailDto>();

        foreach (var product in products)
        {
            var full = await _uow.Products.GetWithVariantsAsync(product.ProductId, ct);
            if (full == null) continue;

            foreach (var v in full.Variants.Where(v => !activeOnly || v.IsActive))
            {
                if (!string.IsNullOrWhiteSpace(search))
                {
                    var s = search.ToLower();
                    if (!full.Name.ToLower().Contains(s) &&
                        !v.Color.ToLower().Contains(s) &&
                        !v.Barcode.Contains(s) &&
                        !full.Brand.ToLower().Contains(s))
                        continue;
                }
                var stock = await _uow.Stock.GetAsync(v.VariantId, 1, ct);
                allVariants.Add(await MapToVariantDtoAsync(v, stock, v.Size?.Label ?? "", includeCost, ct));
            }
        }

        var total = allVariants.Count;
        var paged = allVariants.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new PagedResult<VariantDetailDto>(paged, total, page, pageSize,
            (int)Math.Ceiling((double)total / pageSize));
    }
    // ── Mappers ───────────────────────────────────────────────────────────────
    private static ProductListDto MapToListDto(Product p, int variantCount, int totalStock) =>
        new(p.ProductId, p.Name, p.NameAr,
            p.Category?.Name ?? "", p.Category?.NameAr ?? "",
            p.Brand, p.Season, p.IsActive,
            variantCount, totalStock, p.CreatedAt);

    private async Task<ProductDetailDto> MapToDetailDtoAsync(Product product,
        bool includeCost, CancellationToken ct)
    {
        var full = await _uow.Products.GetWithVariantsAsync(product.ProductId, ct)
                   ?? product;

        var variantDtos = new List<VariantDetailDto>();
        foreach (var v in full.Variants)
        {
            var stock = await _uow.Stock.GetAsync(v.VariantId, 1, ct);
            variantDtos.Add(await MapToVariantDtoAsync(v, stock, v.Size?.Label ?? "", includeCost, ct));
        }

        return new ProductDetailDto(
            full.ProductId, full.Name, full.NameAr,
            full.CategoryId, full.Category?.Name ?? "",
            full.Brand, full.Description, full.DescriptionAr,
            full.Season, full.Tags, full.IsActive, variantDtos);
    }

    private async Task<VariantDetailDto> MapToVariantDtoAsync(
        ProductVariant v, StockLevel? stock, string sizeLabel,
        bool includeCost, CancellationToken ct= default)
    {
        var qty = stock?.QtyAvailable ?? 0;
        var onHand = stock?.QtyOnHand ?? 0;
        var status = qty == 0 ? "Out" : qty <= v.ReorderLevel ? "Low" : "OK";

        // Load images
        var images = await _uow.ProductImages.GetByVariantAsync(v.VariantId, ct);
        var imageList = images.OrderBy(i => i.SortOrder).ToList();
        var imageCount = imageList.Count;
        var primaryUrl = imageList.FirstOrDefault(i => i.IsPrimary)?.BlobUrl
                      ?? imageList.FirstOrDefault()?.BlobUrl;

        return new VariantDetailDto(
            v.VariantId, v.ProductId,
            v.Color, v.ColorAr, v.ColorHex,
            sizeLabel, v.SizeId,
            v.Barcode,
            includeCost ? v.CostPrice : 0,
            v.SellingPrice,
            v.MaxDiscountPct,
            v.ReorderLevel,
            onHand, qty, status,
            v.IsActive,
            imageCount,        // ← ADD
            primaryUrl);       // ← ADD
    }
}
