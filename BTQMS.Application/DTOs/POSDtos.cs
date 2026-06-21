using FluentValidation;

namespace BTQMS.Application.DTOs;

// ── POS Transaction DTOs ───────────────────────────────────────────────────────
public record POSVariantDto(
    int      VariantId,
    int      ProductId,
    string   ProductName,
    string   ProductNameAr,
    string   Color,
    string   ColorAr,
    string?  ColorHex,
    string   Size,
    string   Barcode,
    decimal  SellingPrice,
    decimal? MaxDiscountPct,
    int      QtyAvailable,
    string   StockStatus       // OK | Low | Out
);

public record CreateTransactionRequest(
    int    BranchId,
    int    CashierId,
    int?   CustomerId,
    List<CartLineRequest> Lines,
    bool   IsOffline     = false,
    string? TempReceiptNo = null
);

public record CartLineRequest(
    int     VariantId,
    int     Qty,
    decimal DiscountPct
);

public record TransactionSummaryDto(
    int      TxnId,
    string   ReceiptNumber,
    string   Status,
    int      BranchId,
    int      CashierId,
    int?     CustomerId,
    string?  CustomerName,
    decimal  SubTotal,
    decimal  DiscountTotal,
    decimal  VATAmount,
    decimal  GrandTotal,
    bool     IsOffline,
    DateTime CreatedAt,
    DateTime? CompletedAt
);

public record TransactionDetailDto(
    int      TxnId,
    string   ReceiptNumber,
    string   Status,
    int      BranchId,
    int      CashierId,
    string   CashierName,
    int?     CustomerId,
    string?  CustomerName,
    int?     CustomerLoyaltyPoints,
    decimal  SubTotal,
    decimal  DiscountTotal,
    decimal  VATAmount,
    decimal  GrandTotal,
    string?  Notes,
    string?  VoidReason,
    bool     IsOffline,
    DateTime CreatedAt,
    DateTime? CompletedAt,
    List<TransactionLineDetailDto> Lines,
    List<PaymentDetailDto>         Payments
);

public record TransactionLineDetailDto(
    int     LineId,
    int     VariantId,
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

public record PaymentDetailDto(
    int     PaymentId,
    string  Method,
    decimal Amount,
    string? Reference,
    DateTime PaidAt
);

// ── Payment request ───────────────────────────────────────────────────────────
public record ProcessPaymentRequest(List<PaymentRequest> Payments);

public record PaymentRequest(
    string  Method,       // Cash | Mada | Card | GiftVoucher | StoreCredit | Online
    decimal Amount,
    string? Reference     // Card auth code, voucher number
);

// ── Completed sale receipt ────────────────────────────────────────────────────
public record CompletedSaleDto(
    int      TxnId,
    string   ReceiptNumber,
    decimal  GrandTotal,
    decimal  VATAmount,
    decimal  Change,              // Cash overpayment
    int      LoyaltyPointsEarned,
    int?     NewLoyaltyBalance,
    string   ZatcaQrCode,         // Base64 TLV
    string?  ReceiptPdfUrl,
    bool     IsOffline
);

public record TransactionLineDto(int LineId, int VariantId, string ProductName,
    string Color, string Size, int Qty, decimal UnitPrice,
    decimal DiscountPct, decimal DiscountAmt, decimal LineTotal);
public record TransactionDto(int TxnId, string ReceiptNumber, string Status,
    decimal SubTotal, decimal DiscountTotal, decimal VATAmount, decimal GrandTotal,
    List<TransactionLineDto> Lines, DateTime CreatedAt);

// ── Hold and recall ───────────────────────────────────────────────────────────
public record HeldTransactionDto(
    int      TxnId,
    string   ReceiptNumber,
    int?     CustomerId,
    string?  CustomerName,
    decimal  GrandTotal,
    int      ItemCount,
    DateTime HeldAt
);

// ── Void transaction ──────────────────────────────────────────────────────────
public record VoidTransactionRequest(string Reason);

// ── Return / Exchange ─────────────────────────────────────────────────────────
public record CreateReturnRequest(
    string               OriginalReceiptNumber,
    List<ReturnLineRequest> Lines,
    string               ReturnMethod,   // Refund | Exchange | StoreCredit
    string?              Notes
);

public record ReturnLineRequest(
    int OriginalLineId,
    int VariantId,
    int ReturnQty
);

public record ReturnResultDto(
    int      ReturnTxnId,
    string   ReturnReceiptNumber,
    decimal  RefundAmount,
    decimal  RefundVAT,
    string   ReturnMethod,
    List<TransactionLineDetailDto> ReturnedLines
);

// ── End of Day ────────────────────────────────────────────────────────────────
public record EODSummaryDto(
    int      BranchId,
    DateOnly Date,
    string   ShiftCashierId,
    decimal  OpeningFloat,
    decimal  CashSales,
    decimal  MadaSales,
    decimal  CardSales,
    decimal  OtherSales,
    decimal  GrossSales,
    decimal  TotalDiscounts,
    decimal  VATCollected,
    decimal  NetSales,
    int      TransactionCount,
    int      VoidCount,
    int      ReturnCount,
    decimal  ExpectedCash,
    decimal  DeclaredCash,
    decimal  CashVariance,
    string?  VarianceNotes,
    List<EODPaymentBreakdownDto> PaymentBreakdown
);

public record EODPaymentBreakdownDto(
    string  Method,
    int     Count,
    decimal Amount
);

public record CloseShiftRequest(
    int      BranchId,
    decimal  OpeningFloat,
    decimal  DeclaredCash,
    string?  VarianceNotes
);

public record EODReportDto(
    EODSummaryDto           Summary,
    List<TransactionSummaryDto> Transactions,
    List<TransactionSummaryDto> Voids,
    List<TransactionSummaryDto> Returns
);

// ── Validators ────────────────────────────────────────────────────────────────
public class CreateTransactionValidator : AbstractValidator<CreateTransactionRequest>
{
    public CreateTransactionValidator()
    {
        RuleFor(x => x.BranchId)
            .GreaterThan(0).WithMessage("A valid branch is required.");

        RuleFor(x => x.CashierId)
            .GreaterThan(0).WithMessage("A valid cashier is required.");

        RuleFor(x => x.Lines)
            .NotEmpty().WithMessage("A transaction must have at least one line.");

        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.VariantId)
                .GreaterThan(0).WithMessage("Each line must reference a valid variant.");
            line.RuleFor(l => l.Qty)
                .GreaterThan(0).WithMessage("Quantity must be greater than zero.");
            line.RuleFor(l => l.DiscountPct)
                .InclusiveBetween(0, 100).WithMessage("Discount must be between 0 and 100.");
        });
    }
}

public class ProcessPaymentValidator : AbstractValidator<ProcessPaymentRequest>
{
    private static readonly string[] ValidMethods =
        { "Cash", "Mada", "Card", "GiftVoucher", "StoreCredit", "Online" };

    public ProcessPaymentValidator()
    {
        RuleFor(x => x.Payments)
            .NotEmpty().WithMessage("At least one payment is required.");

        RuleForEach(x => x.Payments).ChildRules(p =>
        {
            p.RuleFor(x => x.Method)
                .Must(m => ValidMethods.Contains(m))
                .WithMessage($"Payment method must be one of: {string.Join(", ", ValidMethods)}");
            p.RuleFor(x => x.Amount)
                .GreaterThan(0).WithMessage("Payment amount must be greater than zero.");
        });
    }
}

public class CreateReturnValidator : AbstractValidator<CreateReturnRequest>
{
    private static readonly string[] ValidMethods = { "Refund", "Exchange", "StoreCredit" };

    public CreateReturnValidator()
    {
        RuleFor(x => x.OriginalReceiptNumber)
            .NotEmpty().WithMessage("Original receipt number is required.");

        RuleFor(x => x.Lines)
            .NotEmpty().WithMessage("At least one return line is required.");

        RuleFor(x => x.ReturnMethod)
            .Must(m => ValidMethods.Contains(m))
            .WithMessage($"Return method must be one of: {string.Join(", ", ValidMethods)}");

        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.ReturnQty)
                .GreaterThan(0).WithMessage("Return quantity must be greater than zero.");
        });
    }
}
