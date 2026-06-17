using BTQMS.Domain.Exceptions;

namespace BTQMS.Domain.Entities;

// ── Stocktake Session Status ─────────────────────────────────────────────────
public enum StocktakeStatus { InProgress, PendingApproval, Approved, Cancelled }

// ── StocktakeSession ──────────────────────────────────────────────────────────
public class StocktakeSession
{
    public int             SessionId     { get; private set; }
    public string          SessionNumber { get; private set; } = "";
    public int             BranchId      { get; private set; }
    public int?            CategoryId    { get; private set; }   // null = all categories
    public StocktakeStatus Status        { get; private set; } = StocktakeStatus.InProgress;
    public int             CreatedBy     { get; private set; }
    public int?            ApprovedBy    { get; private set; }
    public DateTime        CreatedAt     { get; private set; } = DateTime.UtcNow;
    public DateTime?       ApprovedAt    { get; private set; }
    public string?         Notes         { get; private set; }

    private readonly List<StocktakeLine> _lines = new();
    public IReadOnlyCollection<StocktakeLine> Lines => _lines.AsReadOnly();

    public static StocktakeSession Create(string sessionNumber, int branchId,
        int? categoryId, int createdBy) =>
        new()
        {
            SessionNumber = sessionNumber,
            BranchId      = branchId,
            CategoryId    = categoryId,
            CreatedBy     = createdBy
        };

    public void AddLine(StocktakeLine line) => _lines.Add(line);

    /// <summary>Record a counted quantity for a variant in this session.</summary>
    public void RecordCount(int variantId, int countedQty)
    {
        if (Status != StocktakeStatus.InProgress)
            throw new BusinessRuleException(
                "Cannot record counts on a session that is not in progress.",
                "STOCKTAKE_NOT_IN_PROGRESS");

        var line = _lines.FirstOrDefault(l => l.VariantId == variantId)
            ?? throw new NotFoundException("StocktakeLine", variantId);

        line.RecordCount(countedQty);
    }

    /// <summary>Move session to PendingApproval — all lines must be counted.</summary>
    public void SubmitForApproval()
    {
        if (Status != StocktakeStatus.InProgress)
            throw new BusinessRuleException(
                "Only an in-progress session can be submitted.",
                "STOCKTAKE_NOT_IN_PROGRESS");

        if (_lines.Any(l => !l.IsCounted))
            throw new BusinessRuleException(
                $"{_lines.Count(l => !l.IsCounted)} items have not been counted yet.",
                "STOCKTAKE_INCOMPLETE");

        Status = StocktakeStatus.PendingApproval;
    }

    /// <summary>Approve session — caller applies stock adjustments separately.</summary>
    public void Approve(int approvedBy, string? notes)
    {
        if (Status != StocktakeStatus.PendingApproval)
            throw new BusinessRuleException(
                "Only a session pending approval can be approved.",
                "STOCKTAKE_INVALID_STATUS");

        Status     = StocktakeStatus.Approved;
        ApprovedBy = approvedBy;
        ApprovedAt = DateTime.UtcNow;
        Notes      = notes;
    }

    public void Cancel()
    {
        if (Status == StocktakeStatus.Approved)
            throw new BusinessRuleException(
                "Cannot cancel an already-approved session.",
                "STOCKTAKE_ALREADY_APPROVED");
        Status = StocktakeStatus.Cancelled;
    }

    public int TotalItems     => _lines.Count;
    public int CountedItems   => _lines.Count(l => l.IsCounted);
    public int VarianceItems  => _lines.Count(l => l.IsCounted && l.Variance != 0);
}

// ── StocktakeLine ──────────────────────────────────────────────────────────────
public class StocktakeLine
{
    public int   LineId     { get; private set; }
    public int   SessionId  { get; private set; }
    public int   VariantId  { get; private set; }
    public int   SystemQty  { get; private set; }   // Qty at time session started
    public int?  CountedQty { get; private set; }
    public bool  IsCounted  { get; private set; }

    public int?  Variance => IsCounted ? CountedQty - SystemQty : null;

    public static StocktakeLine Create(int sessionId, int variantId, int systemQty) =>
        new() { SessionId = sessionId, VariantId = variantId, SystemQty = systemQty };

    public void RecordCount(int countedQty)
    {
        if (countedQty < 0)
            throw new DomainException("Counted quantity cannot be negative.");
        CountedQty = countedQty;
        IsCounted  = true;
    }
}
