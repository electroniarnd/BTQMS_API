using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

[Route("api/pos")]
[Authorize]
public class POSController : BmsBaseController
{
    private readonly IPOSService                          _posSvc;
    private readonly IValidator<CreateTransactionRequest> _txnValidator;
    private readonly IValidator<ProcessPaymentRequest>    _payValidator;
    private readonly IValidator<CreateReturnRequest>      _retValidator;
    private readonly BTQMS.Domain.Interfaces.IUnitOfWork  _uow;

    public POSController(
        IPOSService                          posSvc,
        IValidator<CreateTransactionRequest> txnValidator,
        IValidator<ProcessPaymentRequest>    payValidator,
        IValidator<CreateReturnRequest>      retValidator,
        BTQMS.Domain.Interfaces.IUnitOfWork  uow)
    {
        _posSvc       = posSvc;
        _txnValidator = txnValidator;
        _payValidator = payValidator;
        _retValidator = retValidator;
        _uow          = uow;
    }

    // ── BARCODE SCAN ──────────────────────────────────────────────────────────

    /// <summary>
    /// Scan a barcode — returns variant details and live stock quantity.
    /// Called on every USB HID scanner input at POS.
    /// </summary>
    [HttpGet("barcode/{barcode}")]
    public async Task<IActionResult> GetByBarcode(string barcode,
        [FromQuery] int? branchId, CancellationToken ct)
    {
        var result = await _posSvc.GetByBarcodeAsync(
            barcode, branchId ?? CurrentBranchId, ct);
        return Ok(ApiResponse<POSVariantDto>.Ok(result));
    }

    // ── TRANSACTIONS ──────────────────────────────────────────────────────────

    /// <summary>
    /// Open a new sale transaction.
    /// Validates stock, enforces discount caps by role.
    /// </summary>
    [HttpPost("transactions")]
    public async Task<IActionResult> CreateTransaction(
        [FromBody] CreateTransactionRequest req, CancellationToken ct)
    {
        var validation = await _txnValidator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var result = await _posSvc.CreateTransactionAsync(req, CurrentUserId, ct);
        return CreatedAtAction(nameof(GetTransaction),
            new { txnId = result.TxnId },
            ApiResponse<TransactionDetailDto>.Ok(result));
    }

    /// <summary>Get a transaction by ID with all lines and payments.</summary>
    [HttpGet("transactions/{txnId:int}")]
    public async Task<IActionResult> GetTransaction(int txnId, CancellationToken ct)
    {
        var result = await _posSvc.GetTransactionAsync(txnId, ct);
        return Ok(ApiResponse<TransactionDetailDto>.Ok(result));
    }

    /// <summary>
    /// Process payment and complete a sale.
    /// Decrements stock, earns loyalty points, generates ZATCA QR and receipt PDF.
    /// </summary>
    [HttpPost("transactions/{txnId:int}/payment")]
    public async Task<IActionResult> ProcessPayment(int txnId,
        [FromBody] ProcessPaymentRequest req, CancellationToken ct)
    {
        var validation = await _payValidator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var result = await _posSvc.ProcessPaymentAsync(txnId, req, CurrentUserId, ct);
        return Ok(ApiResponse<CompletedSaleDto>.Ok(result));
    }

    /// <summary>Hold a transaction — saves it so another can be started.</summary>
    [HttpPut("transactions/{txnId:int}/hold")]
    public async Task<IActionResult> Hold(int txnId, CancellationToken ct)
    {
        var result = await _posSvc.HoldTransactionAsync(txnId, ct);
        return Ok(ApiResponse<TransactionDetailDto>.Ok(result));
    }

    /// <summary>Recall a held transaction.</summary>
    [HttpPut("transactions/{txnId:int}/recall")]
    public async Task<IActionResult> Recall(int txnId, CancellationToken ct)
    {
        var result = await _posSvc.RecallTransactionAsync(txnId, ct);
        return Ok(ApiResponse<TransactionDetailDto>.Ok(result));
    }

    /// <summary>Get all currently held transactions for a branch.</summary>
    [HttpGet("transactions/held")]
    public async Task<IActionResult> GetHeld(
        [FromQuery] int? branchId, CancellationToken ct)
    {
        var result = await _posSvc.GetHeldTransactionsAsync(
            branchId ?? CurrentBranchId, ct);
        return Ok(ApiResponse<List<HeldTransactionDto>>.Ok(result));
    }

    /// <summary>
    /// Void an open or in-progress transaction.
    /// Manager/Owner only. Completed transactions require a return instead.
    /// </summary>
    [HttpPost("transactions/{txnId:int}/void")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Void(int txnId,
        [FromBody] VoidTransactionRequest req, CancellationToken ct)
    {
        await _posSvc.VoidTransactionAsync(txnId, req.Reason, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok("Transaction voided."));
    }

    // ── RETURNS ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Process a return against a completed transaction.
    /// Returns stock to shelf, reverses loyalty points, calculates refund.
    /// Must be within return policy window (default 7 days).
    /// </summary>
    [HttpPost("returns")]
    [Authorize(Roles = "Owner,Manager,Cashier")]
    public async Task<IActionResult> ProcessReturn(
        [FromBody] CreateReturnRequest req, CancellationToken ct)
    {
        var validation = await _retValidator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var result = await _posSvc.ProcessReturnAsync(req, CurrentUserId, ct);
        return Ok(ApiResponse<ReturnResultDto>.Ok(result));
    }

    // ── END OF DAY ────────────────────────────────────────────────────────────

    /// <summary>
    /// Get EOD summary for a branch and date.
    /// Shows sales breakdown, payment methods, void/return counts.
    /// </summary>
    [HttpGet("eod")]
    [Authorize(Roles = "Owner,Manager,Cashier")]
    public async Task<IActionResult> GetEODSummary(
        [FromQuery] int?     branchId,
        [FromQuery] DateOnly? date,
        CancellationToken ct = default)
    {
        var result = await _posSvc.GetEODSummaryAsync(
            branchId ?? CurrentBranchId,
            date ?? DateOnly.FromDateTime(DateTime.UtcNow), ct);
        return Ok(ApiResponse<EODReportDto>.Ok(result));
    }

    /// <summary>
    /// Close the shift — records declared cash, calculates variance, prints Z-report.
    /// </summary>
    [HttpPost("eod/close-shift")]
    [Authorize(Roles = "Owner,Manager,Cashier")]
    public async Task<IActionResult> CloseShift(
        [FromBody] CloseShiftRequest req, CancellationToken ct)
    {
        var result = await _posSvc.CloseShiftAsync(req, CurrentUserId, ct);
        return Ok(ApiResponse<EODReportDto>.Ok(result));
    }

    // ── RECEIPT ───────────────────────────────────────────────────────────────

    /// <summary>Get receipt by receipt number — for reprint.</summary>
    [HttpGet("receipt/{receiptNumber}")]
    public async Task<IActionResult> GetReceipt(string receiptNumber, CancellationToken ct)
    {
        var txn = await _uow.Transactions.GetByReceiptNumberAsync(receiptNumber, ct)
            ?? throw new BTQMS.Domain.Exceptions.NotFoundException(
                "Transaction", receiptNumber);

        var result = await _posSvc.GetTransactionAsync(txn.TxnId, ct);
        return Ok(ApiResponse<TransactionDetailDto>.Ok(result));
    }

}
