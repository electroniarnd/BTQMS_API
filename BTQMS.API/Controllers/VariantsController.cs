using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

[Route("api/products")]
[Authorize]
public class VariantsController : BmsBaseController
{
    private readonly IProductService _productSvc;

    public VariantsController(IProductService productSvc)
        => _productSvc = productSvc;

    /// <summary>
    /// Get all variants — flat paged list.
    /// Used by: POS product grid, stock dashboard, offline cache sync.
    /// </summary>
    [HttpGet("variants")]
    public async Task<IActionResult> GetAll(
        [FromQuery] int?    categoryId,
        [FromQuery] string? search,
        [FromQuery] bool    activeOnly = true,
        [FromQuery] int     page       = 1,
        [FromQuery] int     pageSize   = 100,
        CancellationToken ct = default)
    {
        var includeCost = CurrentUserRole is "Owner" or "Manager";
        var result = await _productSvc.GetAllVariantsAsync(
            categoryId, search, activeOnly, page, pageSize, includeCost, ct);
        return Ok(ApiResponse<PagedResult<VariantDetailDto>>.Ok(result));
    }

    /// <summary>
    /// Get all variants for a specific product.
    /// Used by: product detail screen, edit product page.
    /// </summary>
    [HttpGet("{productId:int}/variants")]
    public async Task<IActionResult> GetByProduct(int productId, CancellationToken ct)
    {
        var includeCost = CurrentUserRole is "Owner" or "Manager";
        var product     = await _productSvc.GetByIdAsync(productId, includeCost, ct);
        return Ok(ApiResponse<List<VariantDetailDto>>.Ok(product.Variants));
    }

    /// <summary>
    /// Get a single variant by variant ID.
    /// Used by: stock adjustment screen, edit variant page.
    /// </summary>
    [HttpGet("variants/{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var includeCost = CurrentUserRole is "Owner" or "Manager";
        var result      = await _productSvc.GetVariantByIdAsync(id, includeCost, ct);
        return Ok(ApiResponse<VariantDetailDto>.Ok(result));
    }
}
