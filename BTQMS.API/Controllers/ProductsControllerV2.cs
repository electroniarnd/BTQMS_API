using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

[Route("api/products")]
[Authorize]
public class ProductsControllerV2 : BmsBaseController
{
    private readonly IProductService                 _productSvc;
    private readonly IValidator<CreateProductRequest> _createValidator;
    private readonly IValidator<CreateVariantRequest> _variantValidator;

    public ProductsControllerV2(
        IProductService productSvc,
        IValidator<CreateProductRequest> createValidator,
        IValidator<CreateVariantRequest> variantValidator)
    {
        _productSvc       = productSvc;
        _createValidator  = createValidator;
        _variantValidator = variantValidator;
    }

    // ── GET /api/products ─────────────────────────────────────────────────────
    /// <summary>Get paginated list of products with optional filters.</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search,
        [FromQuery] int?    categoryId,
        [FromQuery] string? brand,
        [FromQuery] bool    activeOnly = true,
        [FromQuery] int     page       = 1,
        [FromQuery] int     pageSize   = 50,
        CancellationToken ct = default)
    {
        if (page < 1)     page     = 1;
        if (pageSize < 1) pageSize = 50;
        if (pageSize > 200) pageSize = 200;

        var query  = new ProductQueryParams(search, categoryId, brand, activeOnly, page, pageSize);
        var result = await _productSvc.GetAllAsync(query, ct);
        return Ok(ApiResponse<PagedResult<ProductListDto>>.Ok(result));
    }

    // ── GET /api/products/{id} ────────────────────────────────────────────────
    /// <summary>Get full product detail including all variants.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        // Only Manager/Owner see cost price
        var includeCost = CurrentUserRole is "Owner" or "Manager";
        var result      = await _productSvc.GetByIdAsync(id, includeCost, ct);
        return Ok(ApiResponse<ProductDetailDto>.Ok(result));
    }

    // ── GET /api/products/by-barcode/{barcode} ────────────────────────────────
    /// <summary>Look up a variant by barcode — primary POS scan endpoint.</summary>
    [HttpGet("by-barcode/{barcode}")]
    public async Task<IActionResult> GetByBarcode(string barcode, CancellationToken ct)
    {
        var branchId    = CurrentBranchId;
        var includeCost = CurrentUserRole is "Owner" or "Manager";
        var result      = await _productSvc.GetByBarcodeAsync(barcode, branchId, ct);

        // Hide cost from cashiers
        var dto = includeCost ? result : result with { CostPrice = 0 };
        return Ok(ApiResponse<VariantDetailDto>.Ok(dto));
    }

    // ── POST /api/products ────────────────────────────────────────────────────
    /// <summary>Create a new product master record.</summary>
    [HttpPost]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Create(
        [FromBody] CreateProductRequest req, CancellationToken ct)
    {
        var validation = await _createValidator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail(
                "VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var result = await _productSvc.CreateAsync(req, CurrentUserId, ct);
        return CreatedAtAction(nameof(GetById), new { id = result.ProductId },
            ApiResponse<ProductDetailDto>.Ok(result));
    }

    // ── PUT /api/products/{id} ────────────────────────────────────────────────
    /// <summary>Update product master record.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Update(int id,
        [FromBody] UpdateProductRequest req, CancellationToken ct)
    {
        var result = await _productSvc.UpdateAsync(id, req, CurrentUserId, ct);
        return Ok(ApiResponse<ProductDetailDto>.Ok(result));
    }

    // ── DELETE /api/products/{id} ─────────────────────────────────────────────
    /// <summary>Soft-delete a product (sets IsDeleted = true).</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Owner")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await _productSvc.DeleteAsync(id, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok($"Product {id} deleted."));
    }

    // ── POST /api/products/variants ───────────────────────────────────────────
    /// <summary>Add a new variant (color/size combination) to a product.</summary>
    [HttpPost("variants")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> CreateVariant(
        [FromBody] CreateVariantRequest req, CancellationToken ct)
    {
        var validation = await _variantValidator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail(
                "VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var result = await _productSvc.CreateVariantAsync(req, CurrentUserId, ct);
        return CreatedAtAction(nameof(GetById), new { id = result.ProductId },
            ApiResponse<VariantDetailDto>.Ok(result));
    }

    // ── PUT /api/products/variants/{variantId} ────────────────────────────────
    /// <summary>Update variant pricing and discount settings.</summary>
    [HttpPut("variants/{variantId:int}")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> UpdateVariant(int variantId,
        [FromBody] UpdateVariantRequest req, CancellationToken ct)
    {
        var result = await _productSvc.UpdateVariantAsync(variantId, req, CurrentUserId, ct);
        return Ok(ApiResponse<VariantDetailDto>.Ok(result));
    }

    // ── DELETE /api/products/variants/{variantId} ─────────────────────────────
    /// <summary>Deactivate a variant — hides it from POS and online store.</summary>
    [HttpDelete("variants/{variantId:int}")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> DeactivateVariant(int variantId, CancellationToken ct)
    {
        await _productSvc.DeactivateVariantAsync(variantId, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok($"Variant {variantId} deactivated."));
    }

    // ── GET /api/products/categories ──────────────────────────────────────────
    /// <summary>Get all active categories (seeded: Evening, Casual, Formal, Abaya etc.).</summary>
    [HttpGet("categories")]
    public async Task<IActionResult> GetCategories(CancellationToken ct)
    {
        var result = await _productSvc.GetCategoriesAsync(ct);
        return Ok(ApiResponse<List<CategoryDto>>.Ok(result));
    }

    // ── GET /api/products/sizes ───────────────────────────────────────────────
    /// <summary>Get all active sizes (seeded: XS, S, M, L, XL, XXL, XXXL).</summary>
    [HttpGet("sizes")]
    public async Task<IActionResult> GetSizes(CancellationToken ct)
    {
        var result = await _productSvc.GetSizesAsync(ct);
        return Ok(ApiResponse<List<SizeDto>>.Ok(result));
    }
}
