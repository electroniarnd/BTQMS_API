using BTQMS.Application.Services;
using BTQMS.Domain.Interfaces;
using BTQMS.Domain.Notifications;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;


// ── Notification Service Interface ───────────────────────────────────────────
// Single entry point — routes to correct providers based on request.Channels
public interface INotificationService
{
    // Send to one or more channels
    Task<NotificationResult> SendAsync(NotificationRequest request, CancellationToken ct = default);

    // Convenience methods for common scenarios
    Task<NotificationResult> SendSaleReceiptAsync(
        int txnId, string? toEmail, string? toPhone,
        string customerName, CancellationToken ct = default);

    Task<NotificationResult> SendLowStockAlertAsync(
        string toEmail, List<string> variantNames,
        CancellationToken ct = default);

    Task<NotificationResult> SendEODSummaryAsync(
        string toEmail, decimal grossSales,
        int transactionCount, DateOnly date,
        CancellationToken ct = default);
}

// ── Notification Service Implementation ──────────────────────────────────────
public class NotificationService : INotificationService
{
    private readonly IEnumerable<INotificationProvider> _providers;
    private readonly INotificationLogRepository         _logRepo;
    private readonly IReceiptAppService                 _receiptSvc;
    private readonly Microsoft.Extensions.Logging.ILogger<NotificationService> _logger;

    public NotificationService(
        IEnumerable<INotificationProvider> providers,
        INotificationLogRepository logRepo,
        IReceiptAppService receiptSvc,
        Microsoft.Extensions.Logging.ILogger<NotificationService> logger)
    {
        _providers  = providers;
        _logRepo    = logRepo;
        _receiptSvc = receiptSvc;
        _logger     = logger;
    }

    // ── SEND ──────────────────────────────────────────────────────────────────
    public async Task<NotificationResult> SendAsync(
        NotificationRequest request, CancellationToken ct = default)
    {
        var results = new List<ChannelResult>();

        foreach (var channel in request.Channels)
        {
            var provider = _providers
                .FirstOrDefault(p => p.Channel == channel && p.IsEnabled);

            if (provider == null)
            {
                _logger.LogWarning(
                    "No enabled provider found for channel {Channel}", channel);
                results.Add(new ChannelResult
                {
                    Channel   = channel,
                    IsSuccess = false,
                    Error     = $"No enabled provider for channel {channel}"
                });
                continue;
            }

            try
            {
                var result = await provider.SendAsync(request, ct);
                results.Add(result);

                // Log to DB
                await _logRepo.LogAsync(NotificationLog.Create(
                    request.Type, channel,
                    channel == NotificationChannel.Email ? request.ToEmail : request.ToPhone,
                    request.Subject,
                    result.IsSuccess, result.MessageId, result.Error), ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Failed to send {Type} via {Channel}", request.Type, channel);

                results.Add(new ChannelResult
                {
                    Channel   = channel,
                    IsSuccess = false,
                    Error     = ex.Message
                });

                await _logRepo.LogAsync(NotificationLog.Create(
                    request.Type, channel,
                    channel == NotificationChannel.Email ? request.ToEmail : request.ToPhone,
                    request.Subject,
                    false, null, ex.Message), ct);
            }
        }

        return new NotificationResult
        {
            Success = results.Any(r => r.IsSuccess),
            Results = results
        };
    }

    // ── SALE RECEIPT ──────────────────────────────────────────────────────────
    // SMS: short bill summary
    // Email: full PDF receipt as attachment
    public async Task<NotificationResult> SendSaleReceiptAsync(
        int txnId, string? toEmail, string? toPhone,
        string customerName, CancellationToken ct = default)
    {
        var channels  = new List<NotificationChannel>();
        byte[]? pdf   = null;
        string? receiptNumber = null;
        decimal? grandTotal   = null;

        // Determine which channels to use
        if (!string.IsNullOrWhiteSpace(toEmail))
            channels.Add(NotificationChannel.Email);
        if (!string.IsNullOrWhiteSpace(toPhone))
            channels.Add(NotificationChannel.SMS);

        if (!channels.Any()) return new NotificationResult { Success = true };

        // Get receipt data
        try
        {
//            string s1 = $"TXN-{txnId}";
            string s1 = $"REC-20260706-0003";

            var receipt    = await _receiptSvc.GetReceiptAsync(s1, ct);
            receiptNumber  = receipt.ReceiptNumber;
            grandTotal     = receipt.GrandTotal;

            if (channels.Contains(NotificationChannel.Email))
                pdf = await _receiptSvc.GetReceiptPdfAsync(receiptNumber, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load receipt for TxnId {TxnId}", txnId);
        }

        var smsBody = BuildSMSBody(customerName, receiptNumber, grandTotal);
        var emailSubject = $"Your Receipt {receiptNumber} — SAR {grandTotal:F2}";
        var emailBody    = BuildEmailBody(customerName, receiptNumber, grandTotal);

        var request = new NotificationRequest
        {
            Type           = NotificationType.SaleReceipt,
            Channels       = channels,
            ToEmail        = toEmail,
            ToPhone        = toPhone,
            ToName         = customerName,
            Subject        = emailSubject,
            Body           = channels.Contains(NotificationChannel.SMS) ? smsBody : emailBody,
            Attachment     = pdf,
            AttachmentName = receiptNumber != null ? $"{receiptNumber}.pdf" : null,
            Metadata       = new Dictionary<string, string>
            {
                ["TxnId"]         = txnId.ToString(),
                ["ReceiptNumber"] = receiptNumber ?? ""
            }
        };

        return await SendAsync(request, ct);
    }

    // ── EOD SUMMARY ───────────────────────────────────────────────────────────
    public async Task<NotificationResult> SendEODSummaryAsync(
        string toEmail, decimal grossSales,
        int transactionCount, DateOnly date, CancellationToken ct = default)
    {
        var body = $@"
            <h2>End of Day Summary — {date:dd MMM yyyy}</h2>
            <table>
                <tr><td>Gross Sales</td><td><strong>SAR {grossSales:F2}</strong></td></tr>
                <tr><td>Transactions</td><td><strong>{transactionCount}</strong></td></tr>
                <tr><td>Avg Basket</td><td><strong>SAR {(transactionCount > 0 ? grossSales / transactionCount : 0):F2}</strong></td></tr>
            </table>";

        var request = new NotificationRequest
        {
            Type     = NotificationType.DailyEODSummary,
            Channels = new List<NotificationChannel> { NotificationChannel.Email },
            ToEmail  = toEmail,
            Subject  = $"EOD Report — {date:dd MMM yyyy} — SAR {grossSales:F2}",
            Body     = body
        };

        return await SendAsync(request, ct);
    }

    // ── SMS Body Builder ──────────────────────────────────────────────────────
    private static string BuildSMSBody(string? customerName,
        string? receiptNumber, decimal? total) =>
        $"Dear {customerName ?? "Customer"}, " +
        $"thank you for shopping with us! " +
        $"Receipt: {receiptNumber ?? "-"} | " +
        $"Total: SAR {total:F2}. " +
        $"شكراً لزيارتكم";

    // ── Email Body Builder ────────────────────────────────────────────────────
    private static string BuildEmailBody(string? customerName,
        string? receiptNumber, decimal? total) => $@"
        <div style='font-family:Arial,sans-serif;max-width:480px;margin:0 auto;'>
            <h2 style='color:#AD1457;'>Thank you for your purchase!</h2>
            <p>Dear {customerName ?? "Customer"},</p>
            <p>Your receipt <strong>{receiptNumber}</strong> is attached.</p>
            <p>Total paid: <strong>SAR {total:F2}</strong></p>
            <hr style='border:none;border-top:1px solid #eee;margin:20px 0;'/>
            <p style='font-size:12px;color:#888;'>
                شكراً لزيارتكم — Thank you for shopping with us
            </p>
        </div>";

    public Task<NotificationResult> SendLowStockAlertAsync(string toEmail, List<string> variantNames, CancellationToken ct = default)
    {
        throw new NotImplementedException();
    }
}
