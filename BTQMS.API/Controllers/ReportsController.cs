using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

[Route("api/reports")]
[Authorize(Roles = "Owner,Manager")]
public class ReportsControllerV2 : BmsBaseController
{
    private readonly IReportsService _reportsSvc;

    public ReportsControllerV2(IReportsService reportsSvc)
        => _reportsSvc = reportsSvc;

    // ── SALES SUMMARY ─────────────────────────────────────────────────────────

    /// <summary>
    /// Full sales summary — gross sales, discounts, VAT, profit,
    /// daily breakdown, payment methods, top products and categories.
    /// </summary>
    [HttpGet("sales-summary")]
    public async Task<IActionResult> SalesSummary(
        [FromQuery] DateOnly  from,
        [FromQuery] DateOnly  to,
        [FromQuery] int       branchId   = 1,
        [FromQuery] int?      categoryId = null,
        [FromQuery] int?      cashierId  = null,
        [FromQuery] int       topN       = 10,
        CancellationToken ct = default)
    {
        ValidateDateRange(from, to);
        var q      = new ReportQueryParams(from, to, branchId, categoryId, cashierId, topN);
        var result = await _reportsSvc.GetSalesSummaryAsync(q, ct);
        return Ok(ApiResponse<SalesSummaryReportDto>.Ok(result));
    }

    /// <summary>Shortcut — today's sales summary.</summary>
    [HttpGet("sales-summary/today")]
    public async Task<IActionResult> SalesSummaryToday(
        [FromQuery] int branchId = 1, CancellationToken ct = default)
    {
        var today  = DateOnly.FromDateTime(DateTime.UtcNow);
        var q      = new ReportQueryParams(today, today, branchId);
        var result = await _reportsSvc.GetSalesSummaryAsync(q, ct);
        return Ok(ApiResponse<SalesSummaryReportDto>.Ok(result));
    }

    /// <summary>Shortcut — this month's sales summary.</summary>
    [HttpGet("sales-summary/this-month")]
    public async Task<IActionResult> SalesSummaryThisMonth(
        [FromQuery] int branchId = 1, CancellationToken ct = default)
    {
        var now    = DateTime.UtcNow;
        var from   = new DateOnly(now.Year, now.Month, 1);
        var to     = DateOnly.FromDateTime(now);
        var q      = new ReportQueryParams(from, to, branchId);
        var result = await _reportsSvc.GetSalesSummaryAsync(q, ct);
        return Ok(ApiResponse<SalesSummaryReportDto>.Ok(result));
    }

    // ── VAT REPORT ────────────────────────────────────────────────────────────

    /// <summary>
    /// VAT report for ZATCA filing — total sales incl. VAT, VAT collected,
    /// net sales, daily breakdown.
    /// </summary>
    [HttpGet("vat")]
    public async Task<IActionResult> VATReport(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery] int      branchId = 1,
        CancellationToken ct = default)
    {
        ValidateDateRange(from, to);
        var q      = new ReportQueryParams(from, to, branchId);
        var result = await _reportsSvc.GetVATReportAsync(q, ct);
        return Ok(ApiResponse<VATReportDto>.Ok(result));
    }

    /// <summary>VAT report for current month — most common ZATCA filing period.</summary>
    [HttpGet("vat/this-month")]
    public async Task<IActionResult> VATThisMonth(
        [FromQuery] int branchId = 1, CancellationToken ct = default)
    {
        var now    = DateTime.UtcNow;
        var from   = new DateOnly(now.Year, now.Month, 1);
        var to     = DateOnly.FromDateTime(now);
        var q      = new ReportQueryParams(from, to, branchId);
        var result = await _reportsSvc.GetVATReportAsync(q, ct);
        return Ok(ApiResponse<VATReportDto>.Ok(result));
    }

    // ── GROSS PROFIT ──────────────────────────────────────────────────────────

    /// <summary>
    /// Gross profit report — revenue vs cost of goods sold,
    /// GP% and breakdown by category.
    /// </summary>
    [HttpGet("profit")]
    public async Task<IActionResult> GrossProfit(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery] int      branchId = 1,
        CancellationToken ct = default)
    {
        ValidateDateRange(from, to);
        var q      = new ReportQueryParams(from, to, branchId);
        var result = await _reportsSvc.GetGrossProfitAsync(q, ct);
        return Ok(ApiResponse<GrossProfitReportDto>.Ok(result));
    }

    // ── STOCK REPORTS ─────────────────────────────────────────────────────────

    /// <summary>
    /// Stock on hand — all variants with quantities, values at cost and retail,
    /// stock status (OK / Low / Out).
    /// </summary>
    [HttpGet("stock-on-hand")]
    public async Task<IActionResult> StockOnHand(
        [FromQuery] int branchId = 1, CancellationToken ct = default)
    {
        var result = await _reportsSvc.GetStockOnHandAsync(branchId, ct);
        return Ok(ApiResponse<StockOnHandReportDto>.Ok(result));
    }

    /// <summary>
    /// Slow movers — variants with stock on hand that haven't sold
    /// within the threshold period.
    /// Severity: Slow (threshold days), Stagnant (90+ days), Dead (180+ days).
    /// </summary>
    [HttpGet("slow-movers")]
    public async Task<IActionResult> SlowMovers(
        [FromQuery] int branchId      = 1,
        [FromQuery] int daysThreshold = 30,
        CancellationToken ct = default)
    {
        if (daysThreshold < 1) daysThreshold = 30;
        var result = await _reportsSvc.GetSlowMoversAsync(branchId, daysThreshold, ct);
        return Ok(ApiResponse<List<SlowMoverReportDto>>.Ok(result));
    }

    // ── CUSTOMER REPORT ───────────────────────────────────────────────────────

    /// <summary>
    /// Customer sales report — total customers, new vs returning,
    /// top spenders by value.
    /// </summary>
    [HttpGet("customers")]
    public async Task<IActionResult> CustomerSales(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery] int      branchId = 1,
        [FromQuery] int      topN     = 10,
        CancellationToken ct = default)
    {
        ValidateDateRange(from, to);
        var q      = new ReportQueryParams(from, to, branchId, TopN: topN);
        var result = await _reportsSvc.GetCustomerSalesAsync(q, ct);
        return Ok(ApiResponse<CustomerSalesReportDto>.Ok(result));
    }

    // ── BY CASHIER ────────────────────────────────────────────────────────────

    /// <summary>
    /// Sales by cashier — included in sales summary but also exposed
    /// as a standalone endpoint for the management screen.
    /// </summary>
    [HttpGet("by-cashier")]
    public async Task<IActionResult> ByCashier(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery] int      branchId = 1,
        CancellationToken ct = default)
    {
        ValidateDateRange(from, to);
        var q      = new ReportQueryParams(from, to, branchId);
        var result = await _reportsSvc.GetSalesSummaryAsync(q, ct);
        return Ok(ApiResponse<List<CashierSalesDto>>.Ok(result.ByCashier));
    }

    // ── Helper ────────────────────────────────────────────────────────────────
    private static void ValidateDateRange(DateOnly from, DateOnly to)
    {
        if (from > to)
            throw new BTQMS.Domain.Exceptions.BusinessRuleException(
                "'from' date must be before or equal to 'to' date.",
                "INVALID_DATE_RANGE");

        if (to.DayNumber - from.DayNumber > 366)
            throw new BTQMS.Domain.Exceptions.BusinessRuleException(
                "Date range cannot exceed 366 days.",
                "DATE_RANGE_TOO_LARGE");
    }
}
