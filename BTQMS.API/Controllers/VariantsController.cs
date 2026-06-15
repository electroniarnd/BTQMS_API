using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Interfaces;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

// ── Product Variants Controller ───────────────────────────────────────────────
[Route("api/variants")]
[Authorize]
public class VariantsController : BmsBaseController
{
    private readonly IProductService _productSvc;

    public VariantsController(IProductService productSvc)
        => _productSvc = productSvc;

    /// <summary>
    /// Get all variants for a specific product.
    /// </summary>
    [HttpGet("by-product/{productId:int}")]
    public async Task<IActionResult> GetByProduct(int productId, CancellationToken ct)
    {
        var includeCost = CurrentUserRole is "Owner" or "Manager";
        var product     = await _productSvc.GetByIdAsync(productId, includeCost, ct);
        return Ok(ApiResponse<List<VariantDetailDto>>.Ok(product.Variants));
    }

    /// <summary>
    /// Get a single variant by ID.
    /// </summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var includeCost = CurrentUserRole is "Owner" or "Manager";
        var variant     = await _productSvc.GetVariantByIdAsync(id, includeCost, ct);
        return Ok(ApiResponse<VariantDetailDto>.Ok(variant));
    }

    /// <summary>
    /// Get all active variants — used for POS product grid and stock screens.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int?    categoryId,
        [FromQuery] string? search,
        [FromQuery] bool    activeOnly = true,
        [FromQuery] int     page       = 1,
        [FromQuery] int     pageSize   = 100,
        CancellationToken ct = default)
    {
        var includeCost = CurrentUserRole is "Owner" or "Manager";
        var result      = await _productSvc.GetAllVariantsAsync(
            categoryId, search, activeOnly, page, pageSize, includeCost, ct);
        return Ok(ApiResponse<PagedResult<VariantDetailDto>>.Ok(result));
    }
}