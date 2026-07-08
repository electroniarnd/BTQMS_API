using BTQMS.Application.DTOs;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Enums;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using BTQMS.Domain.Notifications;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;

// ── VAT helper ────────────────────────────────────────────────────────────────
public static class VatHelper
{
    private const decimal VAT_RATE = 0.15m;
    /// <summary>Extract VAT from a VAT-inclusive price (Saudi 15%).</summary>
    public static decimal Extract(decimal inclPrice) =>
        Math.Round(inclPrice / (1 + VAT_RATE) * VAT_RATE, 2);
    /// <summary>Extract net from a VAT-inclusive price.</summary>
    public static decimal Net(decimal inclPrice) =>
        Math.Round(inclPrice / (1 + VAT_RATE), 2);
    /// <summary>Add VAT to a net (ex-VAT) price.</summary>
    public static decimal AddTo(decimal netPrice) =>
        Math.Round(netPrice * (1 + VAT_RATE), 2);
}

// ── Receipt number generator ──────────────────────────────────────────────────
public interface IReceiptNumberService
{
    Task<string> GenerateAsync(int branchId, DateTime date, CancellationToken ct = default);
    string GenerateTemp(DateTime date, int sequence);
}

public class ReceiptNumberService : IReceiptNumberService
{
    private readonly IUnitOfWork _uow;
    public ReceiptNumberService(IUnitOfWork uow) => _uow = uow;

    public async Task<string> GenerateAsync(int branchId, DateTime date,
        CancellationToken ct = default)
    {
        var count = await _uow.Transactions.CountByDateAsync(branchId, date, ct);
        return $"REC-{date:yyyyMMdd}-{(count + 1):D4}";
    }

    public string GenerateTemp(DateTime date, int sequence) =>
        $"TMP-{date:yyyyMMdd}-{sequence:D4}";
}

// ── Discount service ──────────────────────────────────────────────────────────
public static class DiscountService
{
    /// <summary>
    /// Returns the effective discount % applying role cap and variant cap.
    /// Role cap: Owner=100%, Manager=50%, Cashier=10%, Clerk=0%.
    /// Variant cap: takes precedence if lower than role cap.
    /// </summary>
    public static decimal GetEffective(decimal requested, UserRole role,
        decimal? variantCap = null)
    {
        var roleCap = role switch
        {
            UserRole.Owner   => 100m,
            UserRole.Manager => 50m,
            UserRole.Cashier => 10m,
            _                => 0m
        };
        var effectiveCap = variantCap.HasValue
            ? Math.Min(roleCap, variantCap.Value)
            : roleCap;
        return Math.Min(requested, effectiveCap);
    }
}

// ── Weighted average cost service ─────────────────────────────────────────────
public static class CostService
{
    /// <summary>Calculate new weighted average cost after receiving new stock.</summary>
    public static decimal WeightedAvg(int existingQty, decimal existingCost,
        int newQty, decimal newCost)
    {
        var totalQty = existingQty + newQty;
        if (totalQty == 0) return newCost;
        return Math.Round(
            (existingQty * existingCost + newQty * newCost) / totalQty, 4);
    }
}

// ── POS Service ───────────────────────────────────────────────────────────────
/*
public interface IPosService
{
    Task<TransactionDto> CreateTransactionAsync(CreateTransactionRequest req, CancellationToken ct = default);
    Task<CompletedSaleDto> ProcessPaymentAsync(int txnId, ProcessPaymentRequest req, CancellationToken ct = default);
    Task VoidTransactionAsync(int txnId, string reason, int voidedBy, CancellationToken ct = default);
}

public class PosService : IPosService
{
    private readonly IUnitOfWork           _uow;
    private readonly IReceiptNumberService _receiptSvc;
    private readonly IZatcaService         _zatcaSvc;
    private readonly IReceiptService       _receiptPdfSvc;
    private readonly ILogger<PosService>   _logger;

    public PosService(IUnitOfWork uow, IReceiptNumberService receiptSvc,
        IZatcaService zatcaSvc, IReceiptService receiptPdfSvc,
        ILogger<PosService> logger)
    {
        _uow           = uow;
        _receiptSvc    = receiptSvc;
        _zatcaSvc      = zatcaSvc;
        _receiptPdfSvc = receiptPdfSvc;
        _logger        = logger;
    }

    public async Task<TransactionDto> CreateTransactionAsync(
        CreateTransactionRequest req, CancellationToken ct = default)
    {
        var receiptNo = req.IsOffline
            ? req.TempReceiptNo ?? _receiptSvc.GenerateTemp(DateTime.UtcNow, 0)
            : await _receiptSvc.GenerateAsync(req.BranchId, DateTime.UtcNow, ct);

        var txn = Transaction.Create(receiptNo, req.BranchId, req.CashierId,
            req.CustomerId, req.IsOffline, req.IsOffline ? receiptNo : null);

        // Validate and add each line — lock stock rows
        await _uow.BeginTransactionAsync();
        try
        {
            foreach (var lineReq in req.Lines)
            {
                var stock = await _uow.Stock.GetAsync(lineReq.VariantId, req.BranchId, ct)
                    ?? throw new NotFoundException("StockLevel", $"{lineReq.VariantId}:{req.BranchId}");

                var variant = await _uow.Variants.GetByIdAsync(lineReq.VariantId, ct)
                    ?? throw new NotFoundException("ProductVariant", lineReq.VariantId);

                if (!variant.IsActive)
                    throw new BusinessRuleException(
                        $"Variant {variant.Barcode} is not available for sale.",
                        "VARIANT_INACTIVE");

                if (stock.QtyAvailable < lineReq.Qty && !req.IsOffline)
                    throw new InsufficientStockException(
                        lineReq.VariantId, lineReq.Qty, stock.QtyAvailable);

                var line = TransactionLine.Create(0, lineReq.VariantId, lineReq.Qty,
                    variant.SellingPrice, lineReq.DiscountPct);
                txn.AddLine(line);
            }

            await _uow.Transactions.AddAsync(txn, ct);
            await _uow.SaveChangesAsync(ct);
            await _uow.CommitAsync();

            _logger.LogInformation("Transaction {Receipt} created for branch {Branch}",
                receiptNo, req.BranchId);

            return MapToDto(txn);
        }
        catch
        {
            await _uow.RollbackAsync();
            throw;
        }
    }
    
    public async Task<CompletedSaleDto> ProcessPaymentAsync(
        int txnId, ProcessPaymentRequest req, CancellationToken ct = default)
    {
        var txn = await _uow.Transactions.GetWithLinesAsync(txnId, ct)
            ?? throw new NotFoundException("Transaction", txnId);

        await _uow.BeginTransactionAsync();
        try
        {
            // Add payments
            foreach (var p in req.Payments)
            {
                var method = Enum.Parse<PaymentMethod>(p.Method);
                txn.AddPayment(Payment.Create(txnId, method, p.Amount, p.Reference));
            }

            // Complete transaction (validates payment total)
            txn.Complete();

            // Decrement stock
            foreach (var line in txn.Lines)
            {
                var stock = await _uow.Stock.GetAsync(line.VariantId, txn.BranchId, ct)!;
                stock!.Sell(line.Qty);
                _uow.Stock.Update(stock);
            }

            // Update loyalty if customer
            if (txn.CustomerId.HasValue)
            {
                var customer = await _uow.Customers.GetByIdAsync(txn.CustomerId.Value, ct);
                if (customer != null)
                {
                    var points = (int)Math.Floor(txn.GrandTotal);
                    customer.EarnPoints(points);
                    customer.AddSpend(txn.GrandTotal);
                }
            }

            _uow.Transactions.Update(txn);
            await _uow.SaveChangesAsync(ct);

            // Generate ZATCA QR + receipt PDF
            var qrCode = _zatcaSvc.GenerateQrCode(
                "Hind Boutique", "310198765400003",
                txn.CompletedAt ?? DateTime.UtcNow,
                txn.GrandTotal, txn.VATAmount);

            var pdfUrl = await _receiptPdfSvc.GenerateAsync(txn, qrCode, ct);

            // Audit log
            await _uow.AuditLog.LogAsync(AuditLog.Create(
                "Transaction.Complete", "Transaction", txn.ReceiptNumber,
                txn.CashierId, null, null, $"Total: SAR {txn.GrandTotal:F2}"), ct);

            await _uow.CommitAsync();

            var cashPaid  = req.Payments.Where(p => p.Method == "Cash").Sum(p => p.Amount);
            var change    = Math.Max(0, cashPaid - txn.GrandTotal);

            _logger.LogInformation("Sale completed: {Receipt} SAR {Total}",
                txn.ReceiptNumber, txn.GrandTotal);

            return new CompletedSaleDto(txn.TxnId, txn.ReceiptNumber, pdfUrl, qrCode, change);
        }
        catch
        {
            await _uow.RollbackAsync();
            throw;
        }
    }
    
    public async Task VoidTransactionAsync(int txnId, string reason,
        int voidedBy, CancellationToken ct = default)
    {
        var txn = await _uow.Transactions.GetWithLinesAsync(txnId, ct)
            ?? throw new NotFoundException("Transaction", txnId);

        txn.Void(reason, voidedBy);
        _uow.Transactions.Update(txn);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Transaction.Void", "Transaction", txn.ReceiptNumber,
            voidedBy, null, null, $"Reason: {reason}"), ct);

        await _uow.SaveChangesAsync(ct);
    }

    private static TransactionDto MapToDto(Transaction txn) =>
        new(txn.TxnId, txn.ReceiptNumber, txn.Status.ToString(),
            txn.SubTotal, txn.DiscountTotal, txn.VATAmount, txn.GrandTotal,
            txn.Lines.Select(l => new TransactionLineDto(
                l.LineId, l.VariantId, "", "", "", l.Qty,
                l.UnitPrice, l.DiscountPct, l.DiscountAmt, l.LineTotal
            )).ToList(),
            txn.CreatedAt);
}
*/

// ── GRN Service ───────────────────────────────────────────────────────────────
public interface IGrnService
{
    Task<GRNDto> CreateAsync(CreateGRNRequest req, CancellationToken ct = default);
    Task<GRNDto> ConfirmAsync(int grnId, int confirmedBy, CancellationToken ct = default);
}

public class GrnService : IGrnService
{
    private readonly IUnitOfWork         _uow;
    private readonly ILogger<GrnService> _logger;

    public GrnService(IUnitOfWork uow, ILogger<GrnService> logger)
    {
        _uow    = uow;
        _logger = logger;
    }

    public async Task<GRNDto> CreateAsync(CreateGRNRequest req, CancellationToken ct = default)
    {
        var grnNumber = await _uow.GRNs.GenerateGRNNumberAsync(ct);
        var grn       = GRN.Create(grnNumber, req.BranchId, 0 /* TODO: current user */, req.POId);

        PurchaseOrder? po = null;
        if (req.POId.HasValue)
            po = await _uow.PurchaseOrders.GetWithLinesAsync(req.POId.Value, ct);

        var discrepancies = new List<DiscrepancyDto>();

        foreach (var lineReq in req.Lines)
        {
            var variant = await _uow.Variants.GetByIdAsync(lineReq.VariantId, ct)
                ?? throw new NotFoundException("ProductVariant", lineReq.VariantId);

            // Check discrepancy against PO line
            var isDiscrepancy = false;
            if (po != null)
            {
                var poLine = po.Lines.FirstOrDefault(l => l.VariantId == lineReq.VariantId);
                if (poLine != null && lineReq.ReceivedQty != poLine.OrderedQty - poLine.ReceivedQty)
                {
                    isDiscrepancy = true;
                    discrepancies.Add(new DiscrepancyDto(
                        lineReq.VariantId, $"{variant.Color} / {variant.SizeId}",
                        poLine.OrderedQty, lineReq.ReceivedQty,
                        lineReq.ReceivedQty - (poLine.OrderedQty - poLine.ReceivedQty)));
                }
            }

            grn.AddLine(GRNLine.Create(0, lineReq.VariantId, lineReq.ReceivedQty,
                lineReq.UnitCost, isDiscrepancy));
        }

        await _uow.GRNs.AddAsync(grn, ct);
        await _uow.SaveChangesAsync(ct);

        return MapToDto(grn, discrepancies);
    }

    public async Task<GRNDto> ConfirmAsync(int grnId, int confirmedBy,
        CancellationToken ct = default)
    {
        var grn = await _uow.GRNs.GetWithLinesAsync(grnId, ct)
            ?? throw new NotFoundException("GRN", grnId);

        grn.Confirm(confirmedBy);

        await _uow.BeginTransactionAsync();
        try
        {
            foreach (var line in grn.Lines)
            {
                // Get or create stock level
                var stock = await _uow.Stock.GetAsync(line.VariantId, grn.BranchId, ct);
                if (stock == null)
                {
                    stock = StockLevel.Create(line.VariantId, grn.BranchId);
                    await _uow.Stock.AddAsync(stock, ct);
                }

                var oldQty  = stock.QtyOnHand;
                var variant = await _uow.Variants.GetByIdAsync(line.VariantId, ct)!;

                // Update weighted average cost
                var newCost = CostService.WeightedAvg(
                    oldQty, variant!.CostPrice, line.ReceivedQty, line.UnitCost);
                variant.UpdateCostPrice(newCost, confirmedBy);
                _uow.Variants.Update(variant);

                stock.Receive(line.ReceivedQty);
                _uow.Stock.Update(stock);
            }

            _uow.GRNs.Update(grn);
            await _uow.SaveChangesAsync(ct);
            await _uow.CommitAsync();

            _logger.LogInformation("GRN {GRNNumber} confirmed — {Lines} lines",
                grn.GRNNumber, grn.Lines.Count);

            return MapToDto(grn, new());
        }
        catch
        {
            await _uow.RollbackAsync();
            throw;
        }
    }

    private static GRNDto MapToDto(GRN grn, List<DiscrepancyDto> disc) =>
        new(grn.GRNId, grn.GRNNumber, grn.Status.ToString(), grn.POId,
            grn.Lines.Select(l => new GRNLineDto(
                l.GRNLineId, l.VariantId, "", l.ReceivedQty, l.UnitCost, l.IsDiscrepancy
            )).ToList(), disc);
}

// ── Interfaces for infrastructure services ────────────────────────────────────
public interface IZatcaService
{
    string GenerateQrCode(string sellerName, string vatNumber,
        DateTime invoiceDate, decimal total, decimal vatAmount);
}

public interface IReceiptService
{
    Task<string> GenerateAsync(Transaction txn, string zatcaQr,
        CancellationToken ct = default);
    Task SendEmailAsync(string receiptNumber, string toEmail,
        CancellationToken ct = default);
}
// ── Notification Provider Interface ──────────────────────────────────────────
// Each channel implements this — Email, SMS, WhatsApp etc.
public interface INotificationProvider
{
    NotificationChannel Channel { get; }
    bool IsEnabled { get; }
    Task<ChannelResult> SendAsync(NotificationRequest request, CancellationToken ct = default);
}
// ── Receipt Application Service ───────────────────────────────────────────────
public interface IReceiptAppService
{
    Task<ReceiptDto> GetReceiptAsync(string receiptNumber, CancellationToken ct = default);
    Task<ReceiptDto> GetReceiptAsync(int id, CancellationToken ct = default);
    Task<byte[]> GetReceiptPdfAsync(string receiptNumber, CancellationToken ct = default);
    Task<ReceiptSendResultDto> SendReceiptAsync(SendReceiptRequest req, CancellationToken ct = default);
}