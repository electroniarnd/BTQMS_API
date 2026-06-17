using BTQMS.Domain.Enums;
using BTQMS.Domain.Exceptions;

namespace BTQMS.Domain.Entities;

// ── Customer ──────────────────────────────────────────────────────────────────
public class Customer
{
    public int      CustomerId    { get; private set; }
    public string   FullName      { get; private set; } = "";
    public string   FullNameAr    { get; private set; } = "";
    public string   Phone         { get; private set; } = "";
    public string?  Email         { get; private set; }
    public int      LoyaltyPoints { get; private set; }
    public DateTime? PointsExpiry { get; private set; }
    public decimal  TotalSpend    { get; private set; }
    public bool     IsActive      { get; private set; } = true;
    public DateTime CreatedAt     { get; private set; } = DateTime.UtcNow;

    public static Customer Create(string fullName, string fullNameAr, string phone, string? email = null) =>
        new() { FullName = fullName, FullNameAr = fullNameAr, Phone = phone, Email = email };

    public void EarnPoints(int points, int monthsExpiry = 12)
    {
        LoyaltyPoints += points;
        PointsExpiry   = DateTime.UtcNow.AddMonths(monthsExpiry).Date;
    }

    public void RedeemPoints(int points)
    {
        if (points > LoyaltyPoints)
            throw new BusinessRuleException(
                $"Cannot redeem {points} points — balance is {LoyaltyPoints}.",
                "INSUFFICIENT_POINTS");
        LoyaltyPoints -= points;
    }

    public void AddSpend(decimal amount) => TotalSpend += amount;
}

// ── Transaction ───────────────────────────────────────────────────────────────
public class Transaction
{
    public int                  TxnId         { get; private set; }
    public string               ReceiptNumber { get; private set; } = "";
    public int                  BranchId      { get; private set; }
    public int                  CashierId     { get; private set; }
    public int?                 CustomerId    { get; private set; }
    public TransactionChannel   Channel       { get; private set; } = TransactionChannel.InStore;
    public TransactionStatus    Status        { get; private set; } = TransactionStatus.Open;
    public decimal              SubTotal      { get; private set; }
    public decimal              DiscountTotal { get; private set; }
    public decimal              VATAmount     { get; private set; }
    public decimal              GrandTotal    { get; private set; }
    public string?              Notes         { get; private set; }
    public string?              VoidReason    { get; private set; }
    public int?                 VoidedBy      { get; private set; }
    public bool                 IsOffline     { get; private set; }
    public string?              TempReceiptNo { get; private set; }
    public DateTime             CreatedAt     { get; private set; } = DateTime.UtcNow;
    public DateTime?            CompletedAt   { get; private set; }

    private readonly List<TransactionLine> _lines    = new();
    private readonly List<Payment>         _payments = new();
    public IReadOnlyCollection<TransactionLine> Lines    => _lines.AsReadOnly();
    public IReadOnlyCollection<Payment>         Payments => _payments.AsReadOnly();

    public static Transaction Create(string receiptNumber, int branchId, int cashierId,
        int? customerId = null, bool isOffline = false, string? tempReceiptNo = null) =>
        new()
        {
            ReceiptNumber = receiptNumber, BranchId = branchId,
            CashierId = cashierId, CustomerId = customerId,
            Status = TransactionStatus.InProgress,
            IsOffline = isOffline, TempReceiptNo = tempReceiptNo
        };

    public void AddLine(TransactionLine line)
    {
        if (Status is TransactionStatus.Completed or TransactionStatus.Voided)
            throw new BusinessRuleException(
                "Cannot modify a completed or voided transaction.", "TXN_ALREADY_COMPLETED");
        _lines.Add(line);
        RecalculateTotals();
    }

    public void RemoveLine(int lineId)
    {
        var line = _lines.FirstOrDefault(l => l.LineId == lineId)
            ?? throw new NotFoundException("TransactionLine", lineId);
        _lines.Remove(line);
        RecalculateTotals();
    }

    public void AddPayment(Payment payment)
    {
        _payments.Add(payment);
    }

    public void Complete()
    {
        var paid = _payments.Sum(p => p.Amount);
        if (paid < GrandTotal)
            throw new BusinessRuleException(
                $"Payment total {paid:F2} is less than grand total {GrandTotal:F2}.",
                "PAYMENT_INSUFFICIENT");
        Status      = TransactionStatus.Completed;
        CompletedAt = DateTime.UtcNow;
    }

    public void Void(string reason, int voidedBy)
    {
        if (Status == TransactionStatus.Completed)
            throw new BusinessRuleException(
                "Completed transactions cannot be voided — process a return instead.",
                "TXN_ALREADY_COMPLETED");
        Status     = TransactionStatus.Voided;
        VoidReason = reason;
        VoidedBy   = voidedBy;
    }

    public void Hold()   => Status = TransactionStatus.Held;
    public void Resume() => Status = TransactionStatus.InProgress;

    public void AssignPermanentReceiptNumber(string receiptNumber)
    {
        TempReceiptNo  = null;
        ReceiptNumber  = receiptNumber;
    }

    private void RecalculateTotals()
    {
        SubTotal      = _lines.Sum(l => l.UnitPrice * l.Qty);
        DiscountTotal = _lines.Sum(l => l.DiscountAmt);
        var net       = SubTotal - DiscountTotal;
        VATAmount     = Math.Round(net / 1.15m * 0.15m, 2);
        GrandTotal    = net;
    }
}

// ── TransactionLine ───────────────────────────────────────────────────────────
public class TransactionLine
{
    public int     LineId      { get; private set; }
    public int     TxnId       { get; private set; }
    public int     VariantId   { get; private set; }
    public int     Qty         { get; private set; }
    public decimal UnitPrice   { get; private set; }
    public decimal DiscountPct { get; private set; }
    public decimal DiscountAmt { get; private set; }
    public decimal LineTotal   { get; private set; }
    public decimal VATAmount   { get; private set; }

    // Navigation
    public ProductVariant? Variant { get; private set; }

    public static TransactionLine Create(int txnId, int variantId, int qty,
        decimal unitPrice, decimal discountPct)
    {
        if (qty <= 0) throw new DomainException("Quantity must be greater than zero.");
        var discountAmt = Math.Round(unitPrice * qty * discountPct / 100m, 2);
        var lineTotal   = Math.Round(unitPrice * qty - discountAmt, 2);
        var vat         = Math.Round(lineTotal / 1.15m * 0.15m, 2);
        return new()
        {
            TxnId       = txnId,
            VariantId   = variantId,
            Qty         = qty,
            UnitPrice   = unitPrice,
            DiscountPct = discountPct,
            DiscountAmt = discountAmt,
            LineTotal   = lineTotal,
            VATAmount   = vat
        };
    }
}

// ── Payment ───────────────────────────────────────────────────────────────────
public class Payment
{
    public int           PaymentId  { get; private set; }
    public int           TxnId      { get; private set; }
    public PaymentMethod Method     { get; private set; }
    public decimal       Amount     { get; private set; }
    public string?       Reference  { get; private set; }
    public DateTime      PaidAt     { get; private set; } = DateTime.UtcNow;

    public static Payment Create(int txnId, PaymentMethod method,
        decimal amount, string? reference = null)
    {
        if (amount <= 0) throw new DomainException("Payment amount must be positive.");
        return new() { TxnId = txnId, Method = method, Amount = amount, Reference = reference };
    }
}
