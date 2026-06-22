using FluentValidation;

namespace BTQMS.Application.DTOs;

// ── Payment Gateway DTOs ──────────────────────────────────────────────────────
public record PaymentGatewayRequest(
    int      TxnId,
    string   Method,            // Mada | Card
    decimal  Amount,
    string   CurrencyCode,      // SAR
    string   MerchantReference, // ReceiptNumber
    string?  CardHolderName,
    string?  DeviceId           // POS terminal device ID
);

public record PaymentGatewayResponse(
    bool    IsApproved,
    string  AuthCode,           // Bank authorisation code
    string? RRN,                // Retrieval Reference Number
    string? CardLast4,
    string? CardScheme,         // Visa | Mastercard | Mada
    string? DeclineReason,
    string  GatewayReference
);

public record PaymentStatusDto(
    int     PaymentId,
    string  Method,
    decimal Amount,
    string  Status,             // Approved | Declined | Pending | Refunded
    string? AuthCode,
    string? CardLast4,
    string? CardScheme,
    string? Reference,
    DateTime PaidAt
);

public record RefundPaymentRequest(
    int    PaymentId,
    string Reason
);

// ── Receipt DTOs ──────────────────────────────────────────────────────────────
public record ReceiptDto(
    int      TxnId,
    string   ReceiptNumber,
    string   BoutiqueName,
    string   BoutiqueNameAr,
    string   VATRegistrationNumber,
    DateTimeOffset TransactionDate,
    string   CashierName,
    string?  CustomerName,
    string?  CustomerPhone,
    List<ReceiptLineDto>    Lines,
    List<ReceiptPaymentDto> Payments,
    decimal  SubTotal,
    decimal  DiscountTotal,
    decimal  VATAmount,
    decimal  GrandTotal,
    decimal  CashTendered,
    decimal  Change,
    string   ZatcaQrCode,
    string?  ReceiptPdfUrl,
    string   ReturnPolicyEn,
    string   ReturnPolicyAr,
    bool     IsOffline,
    bool     IsReturn
);

public record ReceiptLineDto(
    string  ProductName,
    string  ProductNameAr,
    string  Color,
    string  Size,
    string  Barcode,
    int     Qty,
    decimal UnitPrice,
    decimal DiscountPct,
    decimal DiscountAmt,
    decimal LineTotal,
    decimal VATAmount
);

public record ReceiptPaymentDto(
    string  Method,
    decimal Amount,
    string? AuthCode,
    string? CardLast4
);

public record SendReceiptRequest(
    string  ReceiptNumber,
    string? Email,
    string? Phone,       // For WhatsApp / SMS (Phase 2)
    string  Channel      // Email | Print | Both
);

public record ReceiptSendResultDto(
    bool    Success,
    string  Channel,
    string? SentTo,
    string? ErrorMessage
);

// ── ZATCA DTOs ────────────────────────────────────────────────────────────────
public record ZatcaQrDto(
    string SellerName,
    string VATNumber,
    string InvoiceDate,
    string Total,
    string VATAmount,
    string Base64QR        // The TLV Base64 string for QR code
);

public record ZatcaInvoiceDto(
    string ReceiptNumber,
    string SellerName,
    string VATNumber,
    DateTimeOffset InvoiceDate,
    decimal Total,
    decimal VATAmount,
    string  QRCode,
    string  InvoiceType    // Simplified (B2C) | Standard (B2B)
);

// ── Validators ────────────────────────────────────────────────────────────────
public class SendReceiptValidator : AbstractValidator<SendReceiptRequest>
{
    private static readonly string[] ValidChannels = { "Email", "Print", "Both" };

    public SendReceiptValidator()
    {
        RuleFor(x => x.ReceiptNumber)
            .NotEmpty().WithMessage("Receipt number is required.");

        RuleFor(x => x.Channel)
            .Must(c => ValidChannels.Contains(c))
            .WithMessage($"Channel must be one of: {string.Join(", ", ValidChannels)}");

        RuleFor(x => x.Email)
            .EmailAddress().When(x =>
                !string.IsNullOrWhiteSpace(x.Email) &&
                (x.Channel == "Email" || x.Channel == "Both"))
            .WithMessage("Email address is not valid.");

        RuleFor(x => x.Email)
            .NotEmpty().When(x => x.Channel == "Email" || x.Channel == "Both")
            .WithMessage("Email is required when channel is Email or Both.");
    }
}
