using BTQMS.Domain.Enums;
using BTQMS.Domain.Exceptions;

namespace BTQMS.Domain.Entities;

// ── Supplier ──────────────────────────────────────────────────────────────────
public class Supplier
{
    public int     SupplierId       { get; private set; }
    public string  Name             { get; private set; } = "";
    public string  NameAr           { get; private set; } = "";
    public string? ContactName      { get; private set; }
    public string? Phone            { get; private set; }
    public string? Email            { get; private set; }
    public string? Address          { get; private set; }
    public int     PaymentTermsDays { get; private set; } = 30;
    public bool    IsActive         { get; private set; } = true;
    public DateTime CreatedAt       { get; private set; } = DateTime.UtcNow;

    public static Supplier Create(string name, string? contactName, string? phone, string? email) =>
        new() { Name = name, ContactName = contactName, Phone = phone, Email = email };
    public string? Notes { get; private set; }
}

// ── PurchaseOrder ─────────────────────────────────────────────────────────────
public class PurchaseOrder
{
    public int        POId         { get; private set; }
    public string     PONumber     { get; private set; } = "";
    public int        SupplierId   { get; private set; }
    public int        BranchId     { get; private set; }
    public POStatus   Status       { get; private set; } = POStatus.Draft;
    public string?    Notes        { get; private set; }
    public DateOnly?  ExpectedDate { get; private set; }
    public DateTime?  SubmittedAt  { get; private set; }
    public DateTime   CreatedAt    { get; private set; } = DateTime.UtcNow;
    public DateTime   UpdatedAt    { get; private set; } = DateTime.UtcNow;
    public int        CreatedBy    { get; private set; }

    // Navigation
    public Supplier?  Supplier { get; private set; }
    private readonly List<POLine> _lines = new();
    public IReadOnlyCollection<POLine> Lines => _lines.AsReadOnly();

    public static PurchaseOrder Create(string poNumber, int supplierId, int branchId, int createdBy) =>
        new() { PONumber = poNumber, SupplierId = supplierId, BranchId = branchId, CreatedBy = createdBy };

    public void Submit()
    {
        if (Status != POStatus.Draft)
            throw new BusinessRuleException("Only Draft POs can be submitted.", "PO_INVALID_STATUS");
        if (!_lines.Any())
            throw new BusinessRuleException("Cannot submit a PO with no lines.", "PO_NO_LINES");
        Status      = POStatus.Submitted;
        SubmittedAt = DateTime.UtcNow;
        UpdatedAt   = DateTime.UtcNow;
    }

    public void Cancel(string reason)
    {
        if (Status == POStatus.FullyReceived || Status == POStatus.Closed)
            throw new BusinessRuleException("Cannot cancel a received or closed PO.", "PO_CANNOT_CANCEL");
        Status    = POStatus.Cancelled;
        UpdatedAt = DateTime.UtcNow;
    }

    public void UpdateReceiveStatus()
    {
        Status = _lines.All(l => l.ReceivedQty >= l.OrderedQty)
            ? POStatus.FullyReceived
            : POStatus.PartiallyReceived;
        UpdatedAt = DateTime.UtcNow;
    }

    public void AddLine(POLine line) => _lines.Add(line);
}

// ── POLine ────────────────────────────────────────────────────────────────────
public class POLine
{
    public int     POLineId    { get; private set; }
    public int     POId        { get; private set; }
    public int     VariantId   { get; private set; }
    public int     OrderedQty  { get; private set; }
    public int     ReceivedQty { get; private set; }
    public decimal UnitCost    { get; private set; }

    public static POLine Create(int poId, int variantId, int orderedQty, decimal unitCost) =>
        new() { POId = poId, VariantId = variantId, OrderedQty = orderedQty, UnitCost = unitCost };

    public void UpdateReceived(int qty) => ReceivedQty += qty;
}

// ── GRN ───────────────────────────────────────────────────────────────────────
public class GRN
{
    public int       GRNId       { get; private set; }
    public string    GRNNumber   { get; private set; } = "";
    public int?      POId        { get; private set; }
    public int       BranchId    { get; private set; }
    public GRNStatus Status      { get; private set; } = GRNStatus.Pending;
    public string?   Notes       { get; private set; }
    public int?      ConfirmedBy { get; private set; }
    public DateTime? ConfirmedAt { get; private set; }
    public DateTime  CreatedAt   { get; private set; } = DateTime.UtcNow;
    public int       CreatedBy   { get; private set; }

    private readonly List<GRNLine> _lines = new();
    public IReadOnlyCollection<GRNLine> Lines => _lines.AsReadOnly();

    public static GRN Create(string grnNumber, int branchId, int createdBy, int? poId = null) =>
        new() { GRNNumber = grnNumber, BranchId = branchId, CreatedBy = createdBy, POId = poId };

    public void AddLine(GRNLine line) => _lines.Add(line);

    public void Confirm(int confirmedBy)
    {
        if (Status != GRNStatus.Pending)
            throw new BusinessRuleException("GRN is already confirmed.", "GRN_ALREADY_CONFIRMED");
        Status      = GRNStatus.Confirmed;
        ConfirmedBy = confirmedBy;
        ConfirmedAt = DateTime.UtcNow;
    }
}

// ── GRNLine ───────────────────────────────────────────────────────────────────
public class GRNLine
{
    public int     GRNLineId     { get; private set; }
    public int     GRNId         { get; private set; }
    public int     VariantId     { get; private set; }
    public int     ReceivedQty   { get; private set; }
    public decimal UnitCost      { get; private set; }
    public bool    IsDiscrepancy { get; private set; }

    public static GRNLine Create(int grnId, int variantId, int receivedQty,
        decimal unitCost, bool isDiscrepancy = false) =>
        new() { GRNId = grnId, VariantId = variantId, ReceivedQty = receivedQty,
                UnitCost = unitCost, IsDiscrepancy = isDiscrepancy };
}

// ── StockAdjustment ───────────────────────────────────────────────────────────
public class StockAdjustment
{
    public int StockAdjustmentId { get; private set; }
    public int      VariantId    { get; private set; }
    public int      BranchId     { get; private set; }
    public string   ReasonCode   { get; private set; } = "";
    public int      QtyBefore    { get; private set; }
    public int      QtyAfter     { get; private set; }
    public int      Delta        => QtyAfter - QtyBefore;
    public string?  Notes        { get; private set; }
    public int?     AuthorisedBy { get; private set; }
    public int      CreatedBy    { get; private set; }
    public DateTime CreatedAt    { get; private set; } = DateTime.UtcNow;

    public static StockAdjustment Create(int variantId, int branchId, string reasonCode,
        int qtyBefore, int qtyAfter, string? notes, int? authorisedBy, int createdBy) =>
        new()
        {
            VariantId = variantId, BranchId = branchId, ReasonCode = reasonCode,
            QtyBefore = qtyBefore, QtyAfter = qtyAfter, Notes = notes,
            AuthorisedBy = authorisedBy, CreatedBy = createdBy
        };
}

// ── User ──────────────────────────────────────────────────────────────────────
public class User
{
    public int      UserId         { get; private set; }
    public string   FullName       { get; private set; } = "";
    public string   FullNameAr     { get; private set; } = "";
    public string   Email          { get; private set; } = "";
    public string   PasswordHash   { get; private set; } = "";
    public UserRole Role           { get; private set; }
    public int      BranchId       { get; private set; }
    public bool     IsActive       { get; private set; } = true;
    public int      FailedAttempts { get; private set; }
    public DateTime? LockoutUntil  { get; private set; }
    public DateTime? LastLoginAt   { get; private set; }
    public DateTime  CreatedAt     { get; private set; } = DateTime.UtcNow;

    public bool IsLockedOut => LockoutUntil.HasValue && LockoutUntil > DateTime.UtcNow;

    public decimal DiscountCap => Role switch
    {
        UserRole.Owner   => 100m,
        UserRole.Manager => 50m,
        UserRole.Cashier => 10m,
        _                => 0m
    };

    public void RecordLogin()
    {
        FailedAttempts = 0;
        LockoutUntil   = null;
        LastLoginAt    = DateTime.UtcNow;
    }

    public void RecordFailedLogin(int maxAttempts = 5, int lockoutMinutes = 15)
    {
        FailedAttempts++;
        if (FailedAttempts >= maxAttempts)
            LockoutUntil = DateTime.UtcNow.AddMinutes(lockoutMinutes);
    }

    public void Deactivate() => IsActive = false;
}

// ── AuditLog ──────────────────────────────────────────────────────────────────
public class AuditLog
{
    public long     LogId      { get; private set; }
    public int?     UserId     { get; private set; }
    public string?  UserName   { get; private set; }
    public string   Action     { get; private set; } = "";
    public string   EntityType { get; private set; } = "";
    public string?  EntityId   { get; private set; }
    public string?  OldValue   { get; private set; }
    public string?  NewValue   { get; private set; }
    public string?  IPAddress  { get; private set; }
    public string?  UserAgent  { get; private set; }
    public DateTime CreatedAt  { get; private set; } = DateTime.UtcNow;

    public static AuditLog Create(string action, string entityType, string? entityId = null,
        int? userId = null, string? userName = null, string? oldValue = null,
        string? newValue = null, string? ipAddress = null) =>
        new()
        {
            Action = action, EntityType = entityType, EntityId = entityId,
            UserId = userId, UserName = userName, OldValue = oldValue,
            NewValue = newValue, IPAddress = ipAddress
        };
}
