using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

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
