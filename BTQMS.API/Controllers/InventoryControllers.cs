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

// ── Purchase Orders Controller ────────────────────────────────────────────────
[Route("api/purchase-orders")]
[Authorize]
public class PurchaseOrdersController : BmsBaseController
{
    private readonly IPurchaseOrderService       _poSvc;
    private readonly IValidator<CreatePORequest> _validator;

    public PurchaseOrdersController(IPurchaseOrderService poSvc,
        IValidator<CreatePORequest> validator)
    {
        _poSvc     = poSvc;
        _validator = validator;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? status, [FromQuery] int? supplierId, CancellationToken ct = default)
    {
        var result = await _poSvc.GetAllAsync(status, supplierId, ct);
        return Ok(ApiResponse<List<POListDto>>.Ok(result));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var result = await _poSvc.GetByIdAsync(id, ct);
        return Ok(ApiResponse<PODetailDto>.Ok(result));
    }

    [HttpPost]
    [Authorize(Roles = "Owner,Manager,Clerk")]
    public async Task<IActionResult> Create([FromBody] CreatePORequest req, CancellationToken ct)
    {
        var validation = await _validator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var result = await _poSvc.CreateAsync(req, CurrentUserId, ct);
        return CreatedAtAction(nameof(GetById), new { id = result.POId },
            ApiResponse<PODetailDto>.Ok(result));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdatePORequest req, CancellationToken ct)
    {
        var result = await _poSvc.UpdateAsync(id, req, CurrentUserId, ct);
        return Ok(ApiResponse<PODetailDto>.Ok(result));
    }

    [HttpPut("{id:int}/submit")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Submit(int id, CancellationToken ct)
    {
        var result = await _poSvc.SubmitAsync(id, CurrentUserId, ct);
        return Ok(ApiResponse<PODetailDto>.Ok(result));
    }

    [HttpPut("{id:int}/cancel")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Cancel(int id, [FromBody] CancelPORequest req, CancellationToken ct)
    {
        await _poSvc.CancelAsync(id, req.Reason, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok($"PO {id} cancelled."));
    }
}

public record CancelPORequest(string Reason);

// ── GRN Controller ────────────────────────────────────────────────────────────
[Route("api/grn")]
[Authorize]
public class GRNControllerV2 : BmsBaseController
{
    private readonly IGRNService                  _grnSvc;
    private readonly IValidator<CreateGRNRequest> _validator;

    public GRNControllerV2(IGRNService grnSvc, IValidator<CreateGRNRequest> validator)
    {
        _grnSvc    = grnSvc;
        _validator = validator;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? status, [FromQuery] int? poId, CancellationToken ct = default)
    {
        var result = await _grnSvc.GetAllAsync(status, poId, ct);
        return Ok(ApiResponse<List<GRNListDto>>.Ok(result));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var result = await _grnSvc.GetByIdAsync(id, ct);
        return Ok(ApiResponse<GRNDetailDto>.Ok(result));
    }

    [HttpPost]
    [Authorize(Roles = "Owner,Manager,Clerk")]
    public async Task<IActionResult> Create([FromBody] CreateGRNRequest req, CancellationToken ct)
    {
        var validation = await _validator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var result = await _grnSvc.CreateAsync(req, CurrentUserId, ct);
        return CreatedAtAction(nameof(GetById), new { id = result.GRNId },
            ApiResponse<GRNDetailDto>.Ok(result));
    }

    [HttpPut("{id:int}/confirm")]
    [Authorize(Roles = "Owner,Manager,Clerk")]
    public async Task<IActionResult> Confirm(int id, CancellationToken ct)
    {
        var result = await _grnSvc.ConfirmAsync(id, CurrentUserId, ct);
        return Ok(ApiResponse<GRNDetailDto>.Ok(result));
    }

    [HttpGet("{id:int}/labels")]
    [Authorize(Roles = "Owner,Manager,Clerk")]
    public async Task<IActionResult> GetLabels(int id, CancellationToken ct)
    {
        var result = await _grnSvc.GetLabelsAsync(id, ct);
        return Ok(ApiResponse<List<LabelDto>>.Ok(result));
    }
}
