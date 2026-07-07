using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

// ── Notifications Controller ──────────────────────────────────────────────────
[Route("api/notifications")]
[Authorize]
public class NotificationsController : BmsBaseController
{
    private readonly INotificationService           _notifSvc;
    private readonly BTQMS.Domain.Interfaces.INotificationLogRepository _logRepo;

    public NotificationsController(
        INotificationService notifSvc,
        BTQMS.Domain.Interfaces.INotificationLogRepository logRepo)
    {
        _notifSvc = notifSvc;
        _logRepo  = logRepo;
    }

    /// <summary>
    /// Send receipt notification after a sale — SMS bill summary and/or email PDF.
    /// Called from POS after payment is completed.
    /// </summary>
    [HttpPost("receipt/{txnId:int}")]
    public async Task<IActionResult> SendReceipt(int txnId,
        [FromBody] SendReceiptNotificationRequest req,
        CancellationToken ct)
    {
        var result = await _notifSvc.SendSaleReceiptAsync(
            txnId,
            req.SendEmail ? req.ToEmail : null,
            req.SendSMS   ? req.ToPhone : null,
            req.CustomerName ?? "Customer",
            ct);

        return Ok(ApiResponse<NotificationResultDto>.Ok(MapResult(result)));
    }

    /// <summary>
    /// Send a custom notification — used for manual sends from the settings screen.
    /// </summary>
    [HttpPost("send")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Send(
        [FromBody] SendNotificationRequest req, CancellationToken ct)
    {
        var channels = req.Channels
            .Select(c => Enum.TryParse<NotificationChannel>(c, out var ch) ? ch : (NotificationChannel?)null)
            .Where(c => c.HasValue)
            .Select(c => c!.Value)
            .ToList();

        if (!channels.Any())
            return BadRequest(ApiResponse<object>.Fail(
                "INVALID_CHANNEL",
                "At least one valid channel (Email, SMS, WhatsApp) must be specified."));

        var request = new NotificationRequest
        {
            Type     = req.Type,
            Channels = channels,
            ToEmail  = req.ToEmail,
            ToPhone  = req.ToPhone,
            ToName   = req.ToName,
            Subject  = req.Subject,
            Body     = req.Body
        };

        var result = await _notifSvc.SendAsync(request, ct);
        return Ok(ApiResponse<NotificationResultDto>.Ok(MapResult(result)));
    }

    /// <summary>
    /// Send low stock alert email to owner/manager.
    /// </summary>
    [HttpPost("low-stock-alert")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> SendLowStockAlert(
        [FromBody] LowStockAlertRequest req, CancellationToken ct)
    {
        var result = await _notifSvc.SendLowStockAlertAsync(
            req.ToEmail, req.VariantNames, ct);
        return Ok(ApiResponse<NotificationResultDto>.Ok(MapResult(result)));
    }

    /// <summary>
    /// Send EOD summary email to owner.
    /// </summary>
    [HttpPost("eod-summary")]
    [Authorize(Roles = "Owner,Manager,Cashier")]
    public async Task<IActionResult> SendEODSummary(
        [FromBody] EODSummaryNotificationRequest req, CancellationToken ct)
    {
        var result = await _notifSvc.SendEODSummaryAsync(
            req.ToEmail, req.GrossSales,
            req.TransactionCount, req.Date, ct);
        return Ok(ApiResponse<NotificationResultDto>.Ok(MapResult(result)));
    }

    /// <summary>
    /// Get recent notification logs — Owner/Manager only.
    /// </summary>
    [HttpGet("logs")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> GetLogs(
        [FromQuery] int take = 50, CancellationToken ct = default)
    {
        var logs = await _logRepo.GetRecentAsync(take, ct);
        var dtos = logs.Select(l => new NotificationLogDto(
            l.LogId, l.Type.ToString(), l.Channel.ToString(),
            l.ToAddress, l.Subject, l.IsSuccess,
            l.ErrorMessage, l.CreatedAt)).ToList();
        return Ok(ApiResponse<List<NotificationLogDto>>.Ok(dtos));
    }

    /// <summary>
    /// Get notification logs for a specific transaction.
    /// </summary>
    [HttpGet("logs/transaction/{txnId:int}")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> GetByTransaction(int txnId, CancellationToken ct)
    {
        var logs = await _logRepo.GetByTxnIdAsync(txnId, ct);
        var dtos = logs.Select(l => new NotificationLogDto(
            l.LogId, l.Type.ToString(), l.Channel.ToString(),
            l.ToAddress, l.Subject, l.IsSuccess,
            l.ErrorMessage, l.CreatedAt)).ToList();
        return Ok(ApiResponse<List<NotificationLogDto>>.Ok(dtos));
    }

    // ── Helpers ───────────────────────────────────────────────────────────────
    private static NotificationResultDto MapResult(NotificationResult r) =>
        new(r.Success, r.Results.Select(c => new ChannelResultDto(
            c.Channel.ToString(), c.IsSuccess,
            c.MessageId, c.Error, c.SentAt)).ToList());
}

public record LowStockAlertRequest(string ToEmail, List<string> VariantNames);
public record EODSummaryNotificationRequest(
    string ToEmail, decimal GrossSales, int TransactionCount, DateOnly Date);
