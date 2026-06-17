using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

// ── Stock Controller V2 ────────────────────────────────────────────────────────
[Route("api/stock")]
[Authorize]
public class StockControllerV2 : BmsBaseController
{
    private readonly IStockService                          _stockSvc;
    private readonly IValidator<CreateStockAdjustmentRequest> _adjValidator;

    public StockControllerV2(IStockService stockSvc,
        IValidator<CreateStockAdjustmentRequest> adjValidator)
    {
        _stockSvc     = stockSvc;
        _adjValidator = adjValidator;
    }

    /// <summary>Stock dashboard — all variants with levels, status, and totals.</summary>
    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard(
        [FromQuery] int? branchId, CancellationToken ct)
    {
        var includeCost = CurrentUserRole is "Owner" or "Manager";
        var result = await _stockSvc.GetDashboardAsync(branchId ?? CurrentBranchId, includeCost, ct);
        return Ok(ApiResponse<StockDashboardDto>.Ok(result));
    }

    /// <summary>Get stock levels for a branch (raw list, no aggregation).</summary>
    [HttpGet("levels")]
    public async Task<IActionResult> GetLevels(
        [FromQuery] int? branchId, CancellationToken ct)
    {
        var includeCost = CurrentUserRole is "Owner" or "Manager";
        var result = await _stockSvc.GetDashboardAsync(branchId ?? CurrentBranchId, includeCost, ct);
        return Ok(ApiResponse<List<StockLevelDetailDto>>.Ok(result.Items));
    }

    /// <summary>Low stock alerts — sorted Critical (out of stock) first.</summary>
    [HttpGet("low-stock")]
    public async Task<IActionResult> GetLowStock(
        [FromQuery] int? branchId, CancellationToken ct)
    {
        var result = await _stockSvc.GetLowStockAlertsAsync(branchId ?? CurrentBranchId, ct);
        return Ok(ApiResponse<List<LowStockAlertDto>>.Ok(result));
    }

    /// <summary>Create a manual stock adjustment with a reason code.</summary>
    [HttpPost("adjustment")]
    [Authorize(Roles = "Owner,Manager,Clerk")]
    public async Task<IActionResult> CreateAdjustment(
        [FromBody] CreateStockAdjustmentRequest req, CancellationToken ct)
    {
        var validation = await _adjValidator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        // ADJ-02 (stocktake variance) and ADJ-05 (GRN error reversal) require
        // Owner/Manager — Clerk cannot use these reason codes
        var restrictedCodes = new[] { "ADJ-02", "ADJ-05" };
        if (restrictedCodes.Contains(req.ReasonCode) && CurrentUserRole == "Clerk")
            return StatusCode(403, ApiResponse<object>.Fail("FORBIDDEN_ROLE",
                $"Reason code {req.ReasonCode} requires Manager or Owner authorisation."));

        var result = await _stockSvc.CreateAdjustmentAsync(req, CurrentUserId, ct);
        return Ok(ApiResponse<StockAdjustmentDto>.Ok(result));
    }

    /// <summary>Get adjustment history — optionally filtered by variant.</summary>
    [HttpGet("adjustments")]
    public async Task<IActionResult> GetAdjustmentHistory(
        [FromQuery] int? variantId,
        [FromQuery] int? branchId,
        CancellationToken ct = default)
    {
        var result = await _stockSvc.GetAdjustmentHistoryAsync(
            variantId, branchId ?? CurrentBranchId, ct);
        return Ok(ApiResponse<List<StockAdjustmentDto>>.Ok(result));
    }

    /// <summary>Get the list of valid stock adjustment reason codes.</summary>
    [HttpGet("adjustment-reasons")]
    public IActionResult GetAdjustmentReasons()
    {
        var reasons = StockAdjustmentReasons.All.Select(kv => new
        {
            Code           = kv.Key,
            Label          = kv.Value.Label,
            LabelAr        = kv.Value.LabelAr,
            RequiresAuth   = kv.Value.RequiresAuth
        });
        return Ok(ApiResponse<object>.Ok(reasons));
    }
}

// ── Stocktake Controller ──────────────────────────────────────────────────────
[Route("api/stocktake")]
[Authorize]
public class StocktakeController : BmsBaseController
{
    private readonly IStocktakeService                       _stocktakeSvc;
    private readonly IValidator<RecordStocktakeCountRequest> _countValidator;

    public StocktakeController(IStocktakeService stocktakeSvc,
        IValidator<RecordStocktakeCountRequest> countValidator)
    {
        _stocktakeSvc   = stocktakeSvc;
        _countValidator = countValidator;
    }

    /// <summary>Start a new stocktake session — snapshots current stock levels.</summary>
    [HttpPost("start")]
    [Authorize(Roles = "Owner,Manager,Clerk")]
    public async Task<IActionResult> Start(
        [FromBody] StartStocktakeRequest req, CancellationToken ct)
    {
        var result = await _stocktakeSvc.StartAsync(req, CurrentUserId, ct);
        return CreatedAtAction(nameof(GetById), new { id = result.SessionId },
            ApiResponse<StocktakeSessionDto>.Ok(result));
    }

    /// <summary>Get a stocktake session with all lines.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var result = await _stocktakeSvc.GetByIdAsync(id, ct);
        return Ok(ApiResponse<StocktakeSessionDto>.Ok(result));
    }

    /// <summary>Get all stocktake sessions for a branch.</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int?    branchId,
        [FromQuery] string? status,
        CancellationToken ct = default)
    {
        var result = await _stocktakeSvc.GetAllAsync(branchId ?? CurrentBranchId, status, ct);
        return Ok(ApiResponse<List<StocktakeSessionDto>>.Ok(result));
    }

    /// <summary>
    /// Record counted quantities — can be called repeatedly during the count.
    /// </summary>
    [HttpPost("{id:int}/counts")]
    [Authorize(Roles = "Owner,Manager,Clerk")]
    public async Task<IActionResult> RecordCounts(int id,
        [FromBody] RecordStocktakeCountRequest req, CancellationToken ct)
    {
        var validation = await _countValidator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var result = await _stocktakeSvc.RecordCountsAsync(id, req, ct);
        return Ok(ApiResponse<StocktakeSessionDto>.Ok(result));
    }

    /// <summary>Submit session for manager approval — all items must be counted.</summary>
    [HttpPut("{id:int}/submit")]
    [Authorize(Roles = "Owner,Manager,Clerk")]
    public async Task<IActionResult> Submit(int id, CancellationToken ct)
    {
        var result = await _stocktakeSvc.SubmitForApprovalAsync(id, ct);
        return Ok(ApiResponse<StocktakeSessionDto>.Ok(result));
    }

    /// <summary>
    /// Approve session — applies ADJ-02 stock adjustments for every variance.
    /// Owner/Manager only.
    /// </summary>
    [HttpPut("{id:int}/approve")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Approve(int id,
        [FromBody] ApproveStocktakeRequest req, CancellationToken ct)
    {
        var result = await _stocktakeSvc.ApproveAsync(id, req, CurrentUserId, ct);
        return Ok(ApiResponse<StocktakeSessionDto>.Ok(result));
    }

    /// <summary>Cancel an in-progress or pending session.</summary>
    [HttpPut("{id:int}/cancel")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        await _stocktakeSvc.CancelAsync(id, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok($"Stocktake session {id} cancelled."));
    }
}
