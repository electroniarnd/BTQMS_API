using FluentValidation;

namespace BTQMS.Application.DTOs;

// ── Stock Dashboard DTOs ───────────────────────────────────────────────────────
public record StockDashboardDto(
    int     TotalSKUs,
    decimal StockValueAtCost,
    int     LowStockCount,
    int     OutOfStockCount,
    List<StockLevelDetailDto> Items
);

public record StockLevelDetailDto(
    int     VariantId,
    int     ProductId,
    string  ProductName,
    string  ProductNameAr,
    string  Category,
    string  Color,
    string  Size,
    string  Barcode,
    decimal CostPrice,        // 0 for Cashier/Clerk
    decimal SellingPrice,
    int     QtyOnHand,
    int     QtyReserved,
    int     QtyAvailable,
    int     ReorderLevel,
    string  StockStatus,      // OK | Low | Out
    DateTime LastUpdated
);

// ── Stock Adjustment DTOs ──────────────────────────────────────────────────────
public record StockAdjustmentDto(
    int      AdjId,
    int      VariantId,
    string   ProductName,
    string   Color,
    string   Size,
    string   Barcode,
    string   ReasonCode,
    string   ReasonLabel,
    int      QtyBefore,
    int      QtyAfter,
    int      Delta,
    string?  Notes,
    int?     AuthorisedBy,
    string?  AuthorisedByName,
    string   CreatedByName,
    DateTime CreatedAt
);

public record CreateStockAdjustmentRequest(
    int     VariantId,
    int     BranchId,
    string  ReasonCode,     // ADJ-01 .. ADJ-07
    int     NewQty,
    string? Notes
);

// ── Stocktake DTOs ──────────────────────────────────────────────────────────────
public record StocktakeSessionDto(
    int     SessionId,
    string  SessionNumber,
    int     BranchId,
    string  Status,         // InProgress | PendingApproval | Approved | Cancelled
    int     TotalItems,
    int     CountedItems,
    int     VarianceItems,
    int     CreatedBy,
    string  CreatedByName,
    int?    ApprovedBy,
    string? ApprovedByName,
    DateTime CreatedAt,
    DateTime? ApprovedAt,
    List<StocktakeLineDto> Lines
);

public record StocktakeLineDto(
    int     LineId,
    int     VariantId,
    string  ProductName,
    string  Color,
    string  Size,
    string  Barcode,
    int     SystemQty,
    int?    CountedQty,
    int?    Variance,
    bool    IsCounted
);

public record StartStocktakeRequest(
    int       BranchId,
    int?      CategoryId   // null = all categories
);

public record RecordStocktakeCountRequest(
    List<StocktakeCountLineRequest> Lines
);

public record StocktakeCountLineRequest(
    int VariantId,
    int CountedQty
);

public record ApproveStocktakeRequest(
    string? Notes
);

// ── Low stock alert DTO ───────────────────────────────────────────────────────
public record LowStockAlertDto(
    int     VariantId,
    string  ProductName,
    string  Color,
    string  Size,
    string  Barcode,
    int     QtyOnHand,
    int     ReorderLevel,
    int     SuggestedOrderQty,   // ReorderLevel * 2 - QtyOnHand
    string  Severity             // Critical (0) | Low (<=reorder)
);

// ── Validators ────────────────────────────────────────────────────────────────
public class CreateStockAdjustmentValidator : AbstractValidator<CreateStockAdjustmentRequest>
{
    private static readonly string[] ValidReasonCodes =
    {
        "ADJ-01", "ADJ-02", "ADJ-03", "ADJ-04", "ADJ-05", "ADJ-06", "ADJ-07"
    };

    public CreateStockAdjustmentValidator()
    {
        RuleFor(x => x.VariantId)
            .GreaterThan(0).WithMessage("A valid variant must be specified.");

        RuleFor(x => x.BranchId)
            .GreaterThan(0).WithMessage("A valid branch must be specified.");

        RuleFor(x => x.ReasonCode)
            .NotEmpty().WithMessage("A reason code is required.")
            .Must(code => ValidReasonCodes.Contains(code))
            .WithMessage($"Reason code must be one of: {string.Join(", ", ValidReasonCodes)}");

        RuleFor(x => x.NewQty)
            .GreaterThanOrEqualTo(0).WithMessage("New quantity cannot be negative.");

        RuleFor(x => x.Notes)
            .MaximumLength(500);
    }
}

public class RecordStocktakeCountValidator : AbstractValidator<RecordStocktakeCountRequest>
{
    public RecordStocktakeCountValidator()
    {
        RuleFor(x => x.Lines)
            .NotEmpty().WithMessage("At least one count line is required.");

        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.VariantId)
                .GreaterThan(0).WithMessage("Each line must reference a valid variant.");
            line.RuleFor(l => l.CountedQty)
                .GreaterThanOrEqualTo(0).WithMessage("Counted quantity cannot be negative.");
        });
    }
}

// ── Reason code reference (for FE dropdowns) ──────────────────────────────────
public static class StockAdjustmentReasons
{
    public static readonly Dictionary<string, (string Label, string LabelAr, bool RequiresAuth)> All = new()
    {
        ["ADJ-01"] = ("Damaged in store",         "تالف في المتجر",          false),
        ["ADJ-02"] = ("Stocktake variance",        "فرق الجرد",                true),
        ["ADJ-03"] = ("Supplier return",           "إرجاع للمورد",             false),
        ["ADJ-04"] = ("Found / recovered item",    "عثر عليه / مسترجع",        false),
        ["ADJ-05"] = ("GRN error reversal",        "تصحيح خطأ استلام",         true),
        ["ADJ-06"] = ("Customer return — damaged", "إرجاع عميل - تالف",        false),
        ["ADJ-07"] = ("Internal transfer",         "تحويل داخلي",              false),
    };
}
