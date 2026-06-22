using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Infrastructure.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

// ── Receipts Controller V2 ────────────────────────────────────────────────────
[Route("api/receipts")]
[Authorize]
public class ReceiptsControllerV2 : BmsBaseController
{
    private readonly IReceiptAppService                _receiptSvc;
    private readonly IValidator<SendReceiptRequest>    _sendValidator;

    public ReceiptsControllerV2(IReceiptAppService receiptSvc,
        IValidator<SendReceiptRequest> sendValidator)
    {
        _receiptSvc    = receiptSvc;
        _sendValidator = sendValidator;
    }

    /// <summary>Get full receipt data by receipt number.</summary>
    [HttpGet("{receiptNumber}")]
    public async Task<IActionResult> Get(string receiptNumber, CancellationToken ct)
    {
        var result = await _receiptSvc.GetReceiptAsync(receiptNumber, ct);
        return Ok(ApiResponse<ReceiptDto>.Ok(result));
    }

    /// <summary>
    /// Download receipt as PDF — 80mm thermal-style layout with ZATCA QR code.
    /// </summary>
    [HttpGet("{receiptNumber}/pdf")]
    public async Task<IActionResult> GetPdf(string receiptNumber, CancellationToken ct)
    {
        var pdfBytes = await _receiptSvc.GetReceiptPdfAsync(receiptNumber, ct);
        return File(pdfBytes, "application/pdf", $"{receiptNumber}.pdf");
    }

    /// <summary>
    /// Send receipt via email (and/or confirm print readiness).
    /// </summary>
    [HttpPost("{receiptNumber}/send")]
    public async Task<IActionResult> Send(string receiptNumber,
        [FromBody] SendReceiptRequestBody body, CancellationToken ct)
    {
        var req = new SendReceiptRequest(
            receiptNumber, body.Email, body.Phone, body.Channel);

        var validation = await _sendValidator.ValidateAsync(req, ct);
        if (!validation.IsValid)
            return BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR",
                string.Join("; ", validation.Errors.Select(e => e.ErrorMessage))));

        var result = await _receiptSvc.SendReceiptAsync(req, ct);
        return Ok(ApiResponse<ReceiptSendResultDto>.Ok(result));
    }

    /// <summary>Legacy email endpoint — kept for backward compatibility.</summary>
    [HttpPost("{receiptNumber}/email")]
    public async Task<IActionResult> SendEmail(string receiptNumber,
        [FromQuery] string email, CancellationToken ct)
    {
        var req    = new SendReceiptRequest(receiptNumber, email, null, "Email");
        var result = await _receiptSvc.SendReceiptAsync(req, ct);
        return Ok(ApiResponse<ReceiptSendResultDto>.Ok(result));
    }
}

public record SendReceiptRequestBody(string? Email, string? Phone, string Channel);

// ── Payment Gateway Controller ────────────────────────────────────────────────
[Route("api/payments")]
[Authorize]
public class PaymentsController : BmsBaseController
{
    private readonly IPaymentGatewayService _gatewaySvc;

    public PaymentsController(IPaymentGatewayService gatewaySvc)
        => _gatewaySvc = gatewaySvc;

    /// <summary>
    /// Authorize a card/Mada payment through the configured gateway provider.
    /// In Phase 1 (manual terminal mode), this validates the cashier-entered
    /// auth code from the standalone Mada terminal slip.
    /// </summary>
    [HttpPost("authorize")]
    public async Task<IActionResult> Authorize(
        [FromBody] PaymentGatewayRequest req, CancellationToken ct)
    {
        var result = await _gatewaySvc.AuthorizePaymentAsync(req, ct);

        if (!result.IsApproved)
            return UnprocessableEntity(ApiResponse<PaymentGatewayResponse>.Fail(
                "PAYMENT_DECLINED",
                result.DeclineReason ?? "Payment was declined."));

        return Ok(ApiResponse<PaymentGatewayResponse>.Ok(result));
    }

    /// <summary>Refund a card payment via the gateway. Manager/Owner only.</summary>
    [HttpPost("refund")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Refund(
        [FromBody] GatewayRefundRequest req, CancellationToken ct)
    {
        var success = await _gatewaySvc.RefundPaymentAsync(
            req.GatewayReference, req.Amount, ct);

        if (!success)
            return UnprocessableEntity(ApiResponse<object>.Fail(
                "REFUND_FAILED", "The refund could not be processed."));

        return Ok(ApiResponse<string>.Ok("Refund processed successfully."));
    }
}

public record GatewayRefundRequest(string GatewayReference, decimal Amount);
