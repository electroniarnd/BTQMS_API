using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

// ── Suppliers Controller ──────────────────────────────────────────────────────
[Route("api/suppliers")]
[Authorize]
public class SuppliersController : BmsBaseController
{
    private readonly ISupplierService                  _supplierSvc;
    private readonly IValidator<CreateSupplierRequest> _validator;

    public SuppliersController(ISupplierService supplierSvc,
        IValidator<CreateSupplierRequest> validator)
    {
        _supplierSvc = supplierSvc;
        _validator   = validator;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] bool activeOnly = true, CancellationToken ct = default)
    {
        var result = await _supplierSvc.GetAllAsync(activeOnly, ct);
        return Ok(ApiResponse<List<SupplierListDto>>.Ok(result));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var result = await _supplierSvc.GetByIdAsync(id, ct);
        return Ok(ApiResponse<SupplierDetailDto>.Ok(result));
    }

    [HttpPost]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Create([FromBody] CreateSupplierRequest req, CancellationToken ct)
    {
        var validation = await _validator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var result = await _supplierSvc.CreateAsync(req, CurrentUserId, ct);
        return CreatedAtAction(nameof(GetById), new { id = result.SupplierId },
            ApiResponse<SupplierDetailDto>.Ok(result));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateSupplierRequest req, CancellationToken ct)
    {
        var result = await _supplierSvc.UpdateAsync(id, req, CurrentUserId, ct);
        return Ok(ApiResponse<SupplierDetailDto>.Ok(result));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Deactivate(int id, CancellationToken ct)
    {
        await _supplierSvc.DeactivateAsync(id, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok($"Supplier {id} deactivated."));
    }
}
