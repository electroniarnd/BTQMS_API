using FluentValidation;

namespace BTQMS.Application.DTOs;

// ── Supplier DTOs ─────────────────────────────────────────────────────────────
public record SupplierListDto(
    int     SupplierId,
    string  Name,
    string  NameAr,
    string? ContactName,
    string? Phone,
    string? Email,
    int     PaymentTermsDays,
    bool    IsActive,
    int     TotalOrders
);

public record SupplierDetailDto(
    int     SupplierId,
    string  Name,
    string  NameAr,
    string? ContactName,
    string? Phone,
    string? Email,
    string? Address,
    int     PaymentTermsDays,
    string? Notes,
    bool    IsActive,
    DateTime CreatedAt
);

public record CreateSupplierRequest(
    string  Name,
    string  NameAr,
    string? ContactName,
    string? Phone,
    string? Email,
    string? Address,
    int     PaymentTermsDays,
    string? Notes
);

public record UpdateSupplierRequest(
    string  Name,
    string  NameAr,
    string? ContactName,
    string? Phone,
    string? Email,
    string? Address,
    int     PaymentTermsDays,
    string? Notes,
    bool    IsActive
);

// ── Purchase Order DTOs ───────────────────────────────────────────────────────
public record POListDto(
    int      POId,
    string   PONumber,
    int      SupplierId,
    string   SupplierName,
    string   Status,
    int      TotalLines,
    decimal  TotalValue,
    DateOnly? ExpectedDate,
    DateTime  CreatedAt
);

public record PODetailDto(
    int      POId,
    string   PONumber,
    int      SupplierId,
    string   SupplierName,
    int      BranchId,
    string   Status,
    string?  Notes,
    DateOnly? ExpectedDate,
    DateTime? SubmittedAt,
    DateTime  CreatedAt,
    List<POLineDto> Lines
);

public record POLineDto(
    int     POLineId,
    int     VariantId,
    string  ProductName,
    string  Color,
    string  Size,
    string  Barcode,
    int     OrderedQty,
    int     ReceivedQty,
    int     PendingQty,
    decimal UnitCost,
    decimal LineValue
);

public record CreatePORequest(
    int       SupplierId,
    int       BranchId,
    string?   Notes,
    DateOnly? ExpectedDate,
    List<CreatePOLineRequest> Lines
);

public record CreatePOLineRequest(
    int     VariantId,
    int     OrderedQty,
    decimal UnitCost
);

public record UpdatePORequest(
    string?   Notes,
    DateOnly? ExpectedDate,
    List<CreatePOLineRequest> Lines
);

// ── GRN DTOs ─────────────────────────────────────────────────────────────────
public record GRNListDto(
    int      GRNId,
    string   GRNNumber,
    int?     POId,
    string?  PONumber,
    int      BranchId,
    string   Status,
    int      TotalLines,
    int      TotalReceived,
    bool     HasDiscrepancies,
    DateTime CreatedAt
);

public record GRNDetailDto(
    int      GRNId,
    string   GRNNumber,
    int?     POId,
    string?  PONumber,
    int      BranchId,
    string   Status,
    string?  Notes,
    int?     ConfirmedBy,
    string?  ConfirmedByName,
    DateTime? ConfirmedAt,
    DateTime  CreatedAt,
    List<GRNLineDetailDto>  Lines,
    List<DiscrepancyDto>    Discrepancies
);

public record GRNLineDetailDto(
    int     GRNLineId,
    int     VariantId,
    string  ProductName,
    string  Color,
    string  Size,
    string  Barcode,
    int     ReceivedQty,
    int?    OrderedQty,
    decimal UnitCost,
    decimal LineValue,
    bool    IsDiscrepancy
);

public record CreateGRNRequest(
    int?    POId,
    int     BranchId,
    string? Notes,
    List<GRNLineRequest> Lines
);

public record GRNLineRequest(
    int     VariantId,
    int     ReceivedQty,
    decimal UnitCost
);

// ── Label printing ────────────────────────────────────────────────────────────
public record LabelDto(
    int    VariantId,
    string ProductName,
    string Color,
    string Size,
    string Barcode,
    decimal SellingPrice,
    int    Qty   // how many labels to print
);

// ── Validators ────────────────────────────────────────────────────────────────
public class CreateSupplierValidator : AbstractValidator<CreateSupplierRequest>
{
    public CreateSupplierValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Supplier name is required.")
            .MaximumLength(120);

        RuleFor(x => x.NameAr)
            .MaximumLength(120);

        RuleFor(x => x.Email)
            .EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email))
            .WithMessage("Email is not valid.");

        RuleFor(x => x.Phone)
            .MaximumLength(20);

        RuleFor(x => x.PaymentTermsDays)
            .GreaterThanOrEqualTo(0).WithMessage("Payment terms cannot be negative.")
            .LessThanOrEqualTo(365).WithMessage("Payment terms cannot exceed 365 days.");
    }
}

public class CreatePOValidator : AbstractValidator<CreatePORequest>
{
    public CreatePOValidator()
    {
        RuleFor(x => x.SupplierId)
            .GreaterThan(0).WithMessage("A valid supplier must be selected.");

        RuleFor(x => x.BranchId)
            .GreaterThan(0).WithMessage("A valid branch must be selected.");

        RuleFor(x => x.Lines)
            .NotEmpty().WithMessage("A purchase order must have at least one line.")
            .Must(l => l.Count <= 200).WithMessage("A PO cannot have more than 200 lines.");

        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.VariantId)
                .GreaterThan(0).WithMessage("Each line must reference a valid variant.");
            line.RuleFor(l => l.OrderedQty)
                .GreaterThan(0).WithMessage("Ordered quantity must be greater than zero.");
            line.RuleFor(l => l.UnitCost)
                .GreaterThanOrEqualTo(0).WithMessage("Unit cost cannot be negative.");
        });
    }
}

public class CreateGRNValidator : AbstractValidator<CreateGRNRequest>
{
    public CreateGRNValidator()
    {
        RuleFor(x => x.BranchId)
            .GreaterThan(0).WithMessage("A valid branch must be selected.");

        RuleFor(x => x.Lines)
            .NotEmpty().WithMessage("A GRN must have at least one line.");

        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.VariantId)
                .GreaterThan(0).WithMessage("Each line must reference a valid variant.");
            line.RuleFor(l => l.ReceivedQty)
                .GreaterThan(0).WithMessage("Received quantity must be greater than zero.");
            line.RuleFor(l => l.UnitCost)
                .GreaterThanOrEqualTo(0).WithMessage("Unit cost cannot be negative.");
        });
    }
}
