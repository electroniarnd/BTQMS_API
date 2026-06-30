using FluentValidation;

namespace BTQMS.Application.DTOs;

// ── Extended Product DTOs (Sprint 1) ─────────────────────────────────────────

public record ProductListDto(
    int     ProductId,
    string  Name,
    string  NameAr,
    string  Category,
    string  CategoryAr,
    string  Brand,
    string? Season,
    bool    IsActive,
    int     VariantCount,
    int     TotalStock,
    DateTime CreatedAt
);

public record ProductDetailDto(
    int     ProductId,
    string  Name,
    string  NameAr,
    int     CategoryId,
    string  Category,
    string  Brand,
    string? Description,
    string? DescriptionAr,
    string? Season,
    string? Tags,
    bool    IsActive,
    List<VariantDetailDto> Variants
);

public record VariantDetailDto(
    int      VariantId,
    int      ProductId,
    string   Color,
    string   ColorAr,
    string?  ColorHex,
    string   SizeLabel,
    int      SizeId,
    string   Barcode,
    decimal  CostPrice,       // Visible to Manager/Owner only
    decimal  SellingPrice,
    decimal? MaxDiscountPct,
    int      ReorderLevel,
    int      QtyOnHand,
    int      QtyAvailable,
    string   StockStatus,     // OK | Low | Out
    bool     IsActive
);

public record CategoryDto(int CategoryId, string Name, string NameAr, int SortOrder);
public record SizeDto(int SizeId, string Label, string ScaleName, int SortOrder);

// ── Create/Update requests ────────────────────────────────────────────────────

public record CreateProductRequest(
    string Name,
    string NameAr,
    int? CategoryId,      // optional if CategoryName supplied
    string? Category,    // if supplied and not found, auto-create
    string? CategoryAr,  // Arabic name for auto-created category
    string Brand,
    string? Description,
    string? DescriptionAr,
    string? Season,
    string? Tags
);

public record UpdateProductRequest(
    string  Name,
    string  NameAr,
    int     CategoryId,
    string  Brand,
    string? Description,
    string? DescriptionAr,
    string? Season,
    string? Tags,
    bool    IsActive
);

public record CreateVariantRequest(
    int      ProductId,
    string   Color,
    string   ColorAr,
    string?  ColorHex,
    int?      SizeId,
    string?  SizeLabel,        // optional if SizeId supplied
    string?  Barcode,        // null = auto-generate
    decimal  CostPrice,
    decimal  SellingPrice,
    decimal? MaxDiscountPct,
    int      ReorderLevel
);

public record UpdateVariantRequest(
    string   Color,
    string   ColorAr,
    string?  ColorHex,
    decimal  CostPrice,
    decimal  SellingPrice,
    decimal? MaxDiscountPct,
    int      ReorderLevel,
    bool     IsActive
);

// ── Paged list ────────────────────────────────────────────────────────────────

public record PagedResult<T>(
    List<T> Items,
    int     TotalCount,
    int     Page,
    int     PageSize,
    int     TotalPages
);

public record ProductQueryParams(
    string? Search      = null,
    int?    CategoryId  = null,
    string? Brand       = null,
    bool?   ActiveOnly  = true,
    int     Page        = 1,
    int     PageSize    = 50
);

// ── Validators ────────────────────────────────────────────────────────────────

public class CreateProductValidator : AbstractValidator<CreateProductRequest>
{
    public CreateProductValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Product name is required.")
            .MaximumLength(120);

        RuleFor(x => x.NameAr)
            .MaximumLength(120);

        // Either CategoryId or CategoryName must be supplied
        RuleFor(x => x)
            .Must(x => x.CategoryId.HasValue && x.CategoryId > 0
                    || !string.IsNullOrWhiteSpace(x.Category))
            .WithMessage("Either CategoryId or Category must be provided.")
            .OverridePropertyName("Category");

        RuleFor(x => x.Brand)
            .MaximumLength(60);

        RuleFor(x => x.Description)
            .MaximumLength(2000).When(x => x.Description != null);

        RuleFor(x => x.Tags)
            .MaximumLength(500).When(x => x.Tags != null);
    }
}

public class CreateVariantValidator : AbstractValidator<CreateVariantRequest>
{
    public CreateVariantValidator()
    {
        RuleFor(x => x.ProductId)
            .GreaterThan(0).WithMessage("ProductId is required.");

        RuleFor(x => x.Color)
            .NotEmpty().WithMessage("Color is required.")
            .MaximumLength(60);

        RuleFor(x => x.ColorHex)
            .Matches("^#[0-9A-Fa-f]{6}$")
            .When(x => x.ColorHex != null)
            .WithMessage("Color hex must be in format #RRGGBB.");

//        RuleFor(x => x.SizeId)
//            .GreaterThan(0).WithMessage("A valid size must be selected.");
         RuleFor(x => x)
        .Must(x => x.SizeId.HasValue && x.SizeId > 0
                || !string.IsNullOrWhiteSpace(x.SizeLabel))
        .WithMessage("Either SizeId or Sizey must be provided.")
        .OverridePropertyName("Category");

        RuleFor(x => x.Barcode)
            .MaximumLength(30)
            .Matches("^[0-9]{8,13}$")
            .When(x => x.Barcode != null)
            .WithMessage("Barcode must be 8–13 digits if provided.");

        RuleFor(x => x.CostPrice)
            .GreaterThanOrEqualTo(0).WithMessage("Cost price cannot be negative.");

        RuleFor(x => x.SellingPrice)
            .GreaterThan(0).WithMessage("Selling price must be greater than zero.");

        RuleFor(x => x.MaxDiscountPct)
            .InclusiveBetween(0, 100)
            .When(x => x.MaxDiscountPct.HasValue)
            .WithMessage("Max discount must be between 0 and 100.");

        RuleFor(x => x.ReorderLevel)
            .GreaterThanOrEqualTo(0).WithMessage("Reorder level cannot be negative.");
    }
}
