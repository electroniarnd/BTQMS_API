using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace BTQMS.Infrastructure.Services;



public class ReceiptAppService : IReceiptAppService
{
    private readonly IUnitOfWork              _uow;
    private readonly IZatcaService             _zatcaSvc;
    private readonly IQrImageService           _qrImageSvc;
    private readonly ReceiptPdfGenerator       _pdfGenerator;
    private readonly IEmailService             _emailSvc;
    private readonly IConfiguration            _config;
    private readonly ILogger<ReceiptAppService> _logger;

    public ReceiptAppService(
        IUnitOfWork uow, IZatcaService zatcaSvc, IQrImageService qrImageSvc,
        ReceiptPdfGenerator pdfGenerator, IEmailService emailSvc,
        IConfiguration config, ILogger<ReceiptAppService> logger)
    {
        _uow          = uow;
        _zatcaSvc     = zatcaSvc;
        _qrImageSvc   = qrImageSvc;
        _pdfGenerator = pdfGenerator;
        _emailSvc     = emailSvc;
        _config       = config;
        _logger       = logger;
    }

    // ── GET RECEIPT DATA ──────────────────────────────────────────────────────
    public async Task<ReceiptDto> GetReceiptAsync(string receiptNumber,
        CancellationToken ct = default)
    {
        var txn = await _uow.Transactions.GetByReceiptNumberAsync(receiptNumber, ct)
            ?? throw new NotFoundException("Transaction", receiptNumber);

        return await BuildReceiptDto(txn, ct);
    }
    public async Task<ReceiptDto> GetReceiptAsync(int id,
    CancellationToken ct = default)
    {
        var txn = await _uow.Transactions.GetByReceiptNumberAsync(id, ct)
            ?? throw new NotFoundException("Transaction Id", id);

        return await BuildReceiptDto(txn, ct);
    }
    // ── GENERATE PDF ──────────────────────────────────────────────────────────
    public async Task<byte[]> GetReceiptPdfAsync(string receiptNumber,
        CancellationToken ct = default)
    {
        var receipt = await GetReceiptAsync(receiptNumber, ct);
        var qrImage = _qrImageSvc.GenerateQrImage(receipt.ZatcaQrCode);
        return _pdfGenerator.Generate(receipt, qrImage);
    }

    // ── SEND RECEIPT (Email / Print) ──────────────────────────────────────────
    public async Task<ReceiptSendResultDto> SendReceiptAsync(SendReceiptRequest req,
        CancellationToken ct = default)
    {
        var receipt = await GetReceiptAsync(req.ReceiptNumber, ct);

        if (req.Channel is "Email" or "Both")
        {
            if (string.IsNullOrWhiteSpace(req.Email))
                throw new BusinessRuleException(
                    "Email address is required to send receipt by email.",
                    "EMAIL_REQUIRED");

            try
            {
                var pdfBytes = await GetReceiptPdfAsync(req.ReceiptNumber, ct);
                await _emailSvc.SendReceiptEmailAsync(
                    req.Email, receipt.ReceiptNumber, receipt.GrandTotal, pdfBytes, ct);

                await _uow.AuditLog.LogAsync(AuditLog.Create(
                    "Receipt.EmailSent", "Transaction", receipt.ReceiptNumber,
                    null, null, null, $"To:{req.Email}"), ct);
                await _uow.SaveChangesAsync(ct);

                _logger.LogInformation("Receipt {Receipt} emailed to {Email}",
                    receipt.ReceiptNumber, req.Email);

                return new ReceiptSendResultDto(true, "Email", req.Email, null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to email receipt {Receipt}", req.ReceiptNumber);
                return new ReceiptSendResultDto(false, "Email", req.Email, ex.Message);
            }
        }

        // Print channel — frontend handles actual print via browser/thermal printer
        // We just confirm the receipt data is ready
        return new ReceiptSendResultDto(true, "Print", null, null);
    }

    // ── Builder ───────────────────────────────────────────────────────────────
    private async Task<ReceiptDto> BuildReceiptDto(Transaction txn, CancellationToken ct)
    {
        var withLines = await _uow.Transactions.GetWithLinesAsync(txn.TxnId, ct) ?? txn;
        var cashier   = await _uow.Users.GetByIdAsync(withLines.CashierId, ct);
        Customer? customer = null;
        if (withLines.CustomerId.HasValue)
            customer = await _uow.Customers.GetByIdAsync(withLines.CustomerId.Value, ct);

        var lineDtos = new List<ReceiptLineDto>();
        foreach (var line in withLines.Lines)
        {
            var variant = await _uow.Variants.GetByIdAsync(line.VariantId, ct);
            lineDtos.Add(new ReceiptLineDto(
                variant?.Product?.Name   ?? "",
                variant?.Product?.NameAr ?? "",
                variant?.Color ?? "", variant?.Size?.Label ?? "", variant?.Barcode ?? "",
                line.Qty, line.UnitPrice, line.DiscountPct,
                line.DiscountAmt, line.LineTotal, line.VATAmount));
        }

        var paymentDtos = withLines.Payments.Select(p => new ReceiptPaymentDto(
            p.Method.ToString(), p.Amount, p.Reference,
            p.Reference?.Length >= 4 ? p.Reference[^4..] : null)).ToList();

        var cashTendered = withLines.Payments
            .Where(p => p.Method == BTQMS.Domain.Enums.PaymentMethod.Cash)
            .Sum(p => p.Amount);
        var change = Math.Max(0, cashTendered - withLines.GrandTotal);

        //var sellerName = _config["BTQMS:BoutiqueName"]   ?? "BTQMS Boutique";
        //var sellerNameAr = _config["BTQMS:BoutiqueNameAr"] ?? "بوتيك";
        //var vatRegNo   = _config["BTQMS:VATRegistrationNumber"] ?? "";

        var sellerName = await _uow.Settings.GetValueAsync("BoutiqueName", ct) ?? "BTQMS Boutique";
        var sellerNameAr = await _uow.Settings.GetValueAsync("BoutiqueNameAr", ct) ?? "بوتيك";
        var vatRegNo = await _uow.Settings.GetValueAsync("VATRegistrationNumber", ct) ?? "";

        var qrCode = _zatcaSvc.GenerateQrCode(
            sellerName, vatRegNo,
            withLines.CompletedAt ?? withLines.CreatedAt,
            withLines.GrandTotal, withLines.VATAmount);

        //var returnDays = _config["BTQMS:ReturnPolicyDays"] ?? "7";
        var returnDays = await _uow.Settings.GetValueAsync("ReturnPolicyDays", ct) ?? "7";
        var footerEn = await _uow.Settings.GetValueAsync("ReceiptFooterEn", ct);
        var footerAr = await _uow.Settings.GetValueAsync("ReceiptFooterAr", ct);
        return new ReceiptDto(
            withLines.TxnId, withLines.ReceiptNumber,
            sellerName, sellerNameAr, vatRegNo,
            new DateTimeOffset(withLines.CompletedAt ?? withLines.CreatedAt, TimeSpan.Zero),
            cashier?.FullName ?? "", customer?.FullName, customer?.Phone,
            lineDtos, paymentDtos,
            withLines.SubTotal, withLines.DiscountTotal, withLines.VATAmount, withLines.GrandTotal,
            cashTendered, change, qrCode, null,
          //  $"Exchange or store credit within {returnDays} days with receipt. No cash refunds on sale items.",
          //  $"استبدال أو رصيد المتجر خلال {returnDays} أيام مع الإيصال. لا استرداد نقدي على السلع المخفضة.",
          footerEn ?? $"Exchange or store credit within {returnDays} days with receipt.",
          footerAr ?? $"استبدال أو رصيد المتجر خلال {returnDays} أيام مع الإيصال.",
            withLines.IsOffline,
            withLines.Status == BTQMS.Domain.Enums.TransactionStatus.Returned);
    }
}

// ── Email Service Interface ───────────────────────────────────────────────────
public interface IEmailService
{
    Task SendReceiptEmailAsync(string toEmail, string receiptNumber,
        decimal amount, byte[] pdfAttachment, CancellationToken ct = default);
}

// ── Azure Communication Services Email Implementation ─────────────────────────
public class AzureEmailService : IEmailService
{
    private readonly IConfiguration            _config;
    private readonly ILogger<AzureEmailService> _logger;

    public AzureEmailService(IConfiguration config, ILogger<AzureEmailService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task SendReceiptEmailAsync(string toEmail, string receiptNumber,
        decimal amount, byte[] pdfAttachment, CancellationToken ct = default)
    {
        var connectionString = _config["Azure:CommunicationServices:ConnectionString"];
        var senderEmail       = _config["Azure:CommunicationServices:SenderEmail"]
            ?? "receipts@boutique.sa";

        if (string.IsNullOrWhiteSpace(connectionString) ||
            connectionString.StartsWith("REPLACE_WITH"))
        {
            _logger.LogWarning(
                "Azure Communication Services not configured — email not sent for {Receipt}",
                receiptNumber);
            return;
        }

        try
        {
            var emailClient = new Azure.Communication.Email.EmailClient(connectionString);

            var subject = $"Your Receipt {receiptNumber} — SAR {amount:F2}";
            var htmlBody = $@"
                <div style='font-family: Arial, sans-serif; max-width: 480px; margin: 0 auto;'>
                    <h2 style='color: #AD1457;'>Thank you for your purchase!</h2>
                    <p>Receipt: <strong>{receiptNumber}</strong></p>
                    <p>Total: <strong>SAR {amount:F2}</strong></p>
                    <p>Your receipt is attached as a PDF.</p>
                    <hr style='border: none; border-top: 1px solid #eee; margin: 20px 0;' />
                    <p style='font-size: 12px; color: #888;'>
                        شكراً لزيارتكم — Thank you for shopping with us
                    </p>
                </div>";

            var emailMessage = new Azure.Communication.Email.EmailMessage(
                senderAddress: senderEmail,
                content: new Azure.Communication.Email.EmailContent(subject)
                {
                    Html = htmlBody
                },
                recipients: new Azure.Communication.Email.EmailRecipients(
                    new[] { new Azure.Communication.Email.EmailAddress(toEmail) }));

            emailMessage.Attachments.Add(new Azure.Communication.Email.EmailAttachment(
                $"{receiptNumber}.pdf",
                "application/pdf",
                new BinaryData(pdfAttachment)));

            await emailClient.SendAsync(
                Azure.WaitUntil.Started, emailMessage, ct);

            _logger.LogInformation("Receipt email sent to {Email} for {Receipt}",
                toEmail, receiptNumber);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send receipt email for {Receipt}", receiptNumber);
            throw;
        }
    }
}
