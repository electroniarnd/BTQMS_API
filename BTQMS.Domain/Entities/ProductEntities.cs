using BTQMS.Domain.Exceptions;

namespace BTQMS.Domain.Entities;

// ── Base entity ───────────────────────────────────────────────────────────────
public abstract class BaseEntity
{
    public DateTime CreatedAt { get; protected set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; protected set; } = DateTime.UtcNow;
    public int CreatedBy      { get; protected set; }
    public int UpdatedBy      { get; protected set; }
    protected void Touch(int userId) { UpdatedAt = DateTime.UtcNow; UpdatedBy = userId; }
}

// ── Branch ────────────────────────────────────────────────────────────────────
public class Branch
{
    public int    BranchId  { get; private set; }
    public string Name      { get; private set; } = "";
    public string NameAr    { get; private set; } = "";
    public string? Address  { get; private set; }
    public string? Phone    { get; private set; }
    public bool   IsActive  { get; private set; } = true;
    public static Branch Create(string name, string nameAr) =>
        new() { Name = name, NameAr = nameAr };
}

// ── Category ──────────────────────────────────────────────────────────────────
public class Category
{
    public int    CategoryId { get; private set; }
    public string Name       { get; private set; } = "";
    public string NameAr     { get; private set; } = "";
    public int    SortOrder  { get; private set; }
    public bool   IsActive   { get; private set; } = true;
}

// ── Size ──────────────────────────────────────────────────────────────────────
public class Size
{
    public int    SizeId    { get; private set; }
    public string Label     { get; private set; } = "";
    public int    SortOrder { get; private set; }
    public string ScaleName { get; private set; } = "Standard";
    public bool   IsActive  { get; private set; } = true;
}

// ── Product ───────────────────────────────────────────────────────────────────
public class Product : BaseEntity
{
    public int     ProductId      { get; private set; }
    public string  Name           { get; private set; } = "";
    public string  NameAr         { get; private set; } = "";
    public int     CategoryId     { get; private set; }
    public string  Brand          { get; private set; } = "";
    public string? Description    { get; private set; }
    public string? DescriptionAr  { get; private set; }
    public string? Season         { get; private set; }
    public string? Tags           { get; private set; }
    public bool    IsActive       { get; private set; } = true;
    public bool    IsDeleted      { get; private set; } = false;

    // Navigation
    public Category?  Category { get; private set; }
    private readonly List<ProductVariant> _variants = new();
    public IReadOnlyCollection<ProductVariant> Variants => _variants.AsReadOnly();

    public static Product Create(
        string  name,
        string  nameAr,
        int     categoryId,
        string  brand,
        int     createdBy,
        string? description   = null,
        string? descriptionAr = null,
        string? season        = null,
        string? tags          = null) =>
        new()
        {
            Name          = name,
            NameAr        = nameAr,
            CategoryId    = categoryId,
            Brand         = brand,
            CreatedBy     = createdBy,
            UpdatedBy     = createdBy,
            Description   = description,
            DescriptionAr = descriptionAr,
            Season        = season,
            Tags          = tags
        };

    public void Update(
        string  name,
        string  nameAr,
        string  brand,
        string? description,
        string? descriptionAr,
        string? season,
        string? tags,
        int     userId)
    {
        Name          = name;
        NameAr        = nameAr;
        Brand         = brand;
        Description   = description;
        DescriptionAr = descriptionAr;
        Season        = season;
        Tags          = tags;
        Touch(userId);
    }

    public void Deactivate(int userId) { IsActive = false; Touch(userId); }
    public void SoftDelete(int userId) { IsDeleted = true; IsActive = false; Touch(userId); }
}

// ── ProductVariant ────────────────────────────────────────────────────────────
public class ProductVariant : BaseEntity
{
    public int      VariantId      { get; private set; }
    public int      ProductId      { get; private set; }
    public string   Color          { get; private set; } = "";
    public string   ColorAr        { get; private set; } = "";
    public string?  ColorHex       { get; private set; }
    public int      SizeId         { get; private set; }
    public string   Barcode        { get; private set; } = "";
    public decimal  CostPrice      { get; private set; }
    public decimal  SellingPrice   { get; private set; }
    public decimal? MaxDiscountPct { get; private set; }
    public int      ReorderLevel   { get; private set; } = 3;
    public bool     IsActive       { get; private set; } = true;
    public bool     IsDeleted      { get; private set; } = false;

    // Navigation
    public Product?    Product { get; private set; }
    public Size?       Size    { get; private set; }
    public StockLevel? Stock   { get; private set; }

    public static ProductVariant Create(
        int      productId,
        string   color,
        string   colorAr,
        string?  colorHex,
        int      sizeId,
        string?  label,
        string   barcode,
        decimal  costPrice,
        decimal  sellingPrice,
        int?     maxDiscountPct,
        int      reorderLevel,
        int      createdBy) =>
        new()
        {
            ProductId      = productId,
            Color          = color,
            ColorAr        = colorAr,
            ColorHex       = colorHex,
            SizeId         = sizeId,
            Barcode        = barcode,
            CostPrice      = costPrice,
            SellingPrice   = sellingPrice,
            MaxDiscountPct = maxDiscountPct,
            ReorderLevel   = reorderLevel,
            CreatedBy      = createdBy,
            UpdatedBy      = createdBy
        };

    public decimal GetEffectivePrice(decimal discountPct)
    {
        var cap = MaxDiscountPct ?? 100m;
        var effective = Math.Min(discountPct, cap);
        return Math.Round(SellingPrice * (1 - effective / 100m), 2);
    }

    public static decimal ExtractVAT(decimal priceInclVat) =>
        Math.Round(priceInclVat / 1.15m * 0.15m, 2);

    public void UpdateCostPrice(decimal newCost, int userId)
    {
        if (newCost < 0) throw new DomainException("Cost price cannot be negative.");
        CostPrice = newCost;
        Touch(userId);
    }

    public void Deactivate(int userId) { IsActive = false; Touch(userId); }
}
public class ProductVariantImage
{
    public int ImageId { get; private set; }
    public int VariantId { get; private set; }
    public string BlobUrl { get; private set; } = "";
    public string BlobName { get; private set; } = "";   // for deletion
    public int SortOrder { get; private set; }
    public bool IsPrimary { get; private set; }
    public DateTime UploadedAt { get; private set; } = DateTime.UtcNow;
    public int UploadedBy { get; private set; }

    public static ProductVariantImage Create(int variantId, string blobUrl,
        string blobName, int sortOrder, bool isPrimary, int uploadedBy) =>
        new()
        {
            VariantId = variantId,
            BlobUrl = blobUrl,
            BlobName = blobName,
            SortOrder = sortOrder,
            IsPrimary = isPrimary,
            UploadedBy = uploadedBy
        };

    public void SetPrimary(bool isPrimary) => IsPrimary = isPrimary;
    public void UpdateSortOrder(int sortOrder) => SortOrder = sortOrder;
}
// ── StockLevel ────────────────────────────────────────────────────────────────
public class StockLevel
{
    public int      VariantId    { get; private set; }
    public int      BranchId     { get; private set; }
    public int      QtyOnHand    { get; private set; }
    public int      QtyReserved  { get; private set; }
    public int      QtyAvailable => QtyOnHand - QtyReserved;
    public DateTime LastUpdated  { get; private set; } = DateTime.UtcNow;

    public static StockLevel Create(int variantId, int branchId) =>
        new() { VariantId = variantId, BranchId = branchId };

    public void Receive(int qty)
    {
        if (qty <= 0) throw new DomainException("Received quantity must be positive.");
        QtyOnHand  += qty;
        LastUpdated = DateTime.UtcNow;
    }

    public void Sell(int qty)
    {
        if (qty > QtyAvailable)
            throw new InsufficientStockException(VariantId, qty, QtyAvailable);
        QtyOnHand  -= qty;
        LastUpdated = DateTime.UtcNow;
    }

    public void Return(int qty)
    {
        QtyOnHand  += qty;
        LastUpdated = DateTime.UtcNow;
    }

    public void Adjust(int newQty)
    {
        if (newQty < 0) throw new DomainException("Stock quantity cannot be negative.");
        QtyOnHand  = newQty;
        LastUpdated = DateTime.UtcNow;
    }

    public void Reserve(int qty)
    {
        if (qty > QtyAvailable)
            throw new InsufficientStockException(VariantId, qty, QtyAvailable);
        QtyReserved += qty;
        LastUpdated  = DateTime.UtcNow;
    }
}
