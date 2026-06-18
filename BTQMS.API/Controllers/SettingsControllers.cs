using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

// ── Settings Controller ───────────────────────────────────────────────────────
[Route("api/settings")]
[Authorize]
public class SettingsControllerV2 : BmsBaseController
{
    private readonly ISettingsService                        _settingsSvc;
    private readonly IValidator<UpdateSystemSettingsRequest> _settingsValidator;

    public SettingsControllerV2(ISettingsService settingsSvc,
        IValidator<UpdateSystemSettingsRequest> settingsValidator)
    {
        _settingsSvc       = settingsSvc;
        _settingsValidator = settingsValidator;
    }

    /// <summary>Get current system settings.</summary>
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var result = await _settingsSvc.GetAsync(ct);
        return Ok(ApiResponse<SystemSettingsDto>.Ok(result));
    }

    /// <summary>Update system settings. Owner only.</summary>
    [HttpPut]
    [Authorize(Roles = "Owner")]
    public async Task<IActionResult> Update(
        [FromBody] UpdateSystemSettingsRequest req, CancellationToken ct)
    {
        var validation = await _settingsValidator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var result = await _settingsSvc.UpdateAsync(req, CurrentUserId, ct);
        return Ok(ApiResponse<SystemSettingsDto>.Ok(result));
    }

    /// <summary>Get all branches.</summary>
    [HttpGet("branches")]
    public async Task<IActionResult> GetBranches(CancellationToken ct)
    {
        var result = await _settingsSvc.GetBranchesAsync(ct);
        return Ok(ApiResponse<List<BranchDto>>.Ok(result));
    }

    /// <summary>Create a new branch. Owner only.</summary>
    [HttpPost("branches")]
    [Authorize(Roles = "Owner")]
    public async Task<IActionResult> CreateBranch(
        [FromBody] CreateBranchRequest req, CancellationToken ct)
    {
        var result = await _settingsSvc.CreateBranchAsync(req, CurrentUserId, ct);
        return Ok(ApiResponse<BranchDto>.Ok(result));
    }

    /// <summary>
    /// Get stock adjustment reason codes — reference for FE dropdowns.
    /// Same as /api/stock/adjustment-reasons but accessible from settings.
    /// </summary>
    [HttpGet("adjustment-reasons")]
    public IActionResult GetAdjustmentReasons()
    {
        var reasons = StockAdjustmentReasons.All.Select(kv => new
        {
            Code         = kv.Key,
            Label        = kv.Value.Label,
            LabelAr      = kv.Value.LabelAr,
            RequiresAuth = kv.Value.RequiresAuth
        });
        return Ok(ApiResponse<object>.Ok(reasons));
    }
}