using BTQMS.Application.DTOs;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Enums;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;

// ── POS Service Interface ─────────────────────────────────────────────────────
public interface IPOSService
{
    Task<POSVariantDto>          GetByBarcodeAsync(string barcode, int branchId, CancellationToken ct = default);
    Task<TransactionDetailDto>   CreateTransactionAsync(CreateTransactionRequest req, int userId, CancellationToken ct = default);
    Task<TransactionDetailDto>   GetTransactionAsync(int txnId, CancellationToken ct = default);
    Task<CompletedSaleDto>       ProcessPaymentAsync(int txnId, ProcessPaymentRequest req, int userId, CancellationToken ct = default);
    Task<TransactionDetailDto>   HoldTransactionAsync(int txnId, CancellationToken ct = default);
    Task<TransactionDetailDto>   RecallTransactionAsync(int txnId, CancellationToken ct = default);
    Task                         VoidTransactionAsync(int txnId, string reason, int userId, CancellationToken ct = default);
    Task<List<HeldTransactionDto>> GetHeldTransactionsAsync(int branchId, CancellationToken ct = default);
    Task<ReturnResultDto>        ProcessReturnAsync(CreateReturnRequest req, int userId, CancellationToken ct = default);
    Task<EODReportDto>           GetEODSummaryAsync(int branchId, DateOnly date, CancellationToken ct = default);
    Task<EODReportDto>           CloseShiftAsync(CloseShiftRequest req, int userId, CancellationToken ct = default);
}

// ── POS Service Implementation ────────────────────────────────────────────────
public class POSService : IPOSService
{
    private readonly IUnitOfWork            _uow;
    private readonly IReceiptNumberService  _receiptSvc;
    private readonly IZatcaService          _zatcaSvc;
    private readonly IReceiptService        _receiptPdfSvc;
    private readonly IConfiguration        _config;
    private readonly ILogger<POSService>    _logger;
    private readonly INotificationService _notifSvc;
    private readonly IServiceScopeFactory _scopeFactory;

    private const int     LOYALTY_POINTS_PER_SAR = 1;
    private const int     LOYALTY_REDEEM_RATE     = 100;
    private const decimal LOYALTY_REDEEM_VALUE    = 10m;

    public POSService(IUnitOfWork uow, IReceiptNumberService receiptSvc,
        IZatcaService zatcaSvc, IReceiptService receiptPdfSvc,
        IConfiguration config, INotificationService notifSvc, IServiceScopeFactory scopeFactory, ILogger<POSService> logger)
    {
        _uow           = uow;
        _receiptSvc    = receiptSvc;
        _zatcaSvc      = zatcaSvc;
        _receiptPdfSvc = receiptPdfSvc;
        _scopeFactory  = scopeFactory;
        _config        = config;
        _notifSvc = notifSvc;
        _logger        = logger;
    }

    // ── BARCODE SCAN ──────────────────────────────────────────────────────────
    public async Task<POSVariantDto> GetByBarcodeAsync(string barcode, int branchId,
        CancellationToken ct = default)
    {
        var variant = await _uow.Variants.GetByBarcodeAsync(barcode, ct)
            ?? throw new NotFoundException("ProductVariant", barcode);

        if (!variant.IsActive)
            throw new BusinessRuleException(
                $"Variant '{barcode}' is not available for sale.", "VARIANT_INACTIVE");

        var stock  = await _uow.Stock.GetAsync(variant.VariantId, branchId, ct);
        var qty    = stock?.QtyAvailable ?? 0;
        var status = qty == 0 ? "Out" : qty <= variant.ReorderLevel ? "Low" : "OK";

        return new POSVariantDto(
            variant.VariantId, variant.ProductId,
            variant.Product?.Name   ?? "",
            variant.Product?.NameAr ?? "",
            variant.Color, variant.ColorAr, variant.ColorHex,
            variant.Size?.Label ?? "", variant.Barcode,
            variant.SellingPrice, variant.MaxDiscountPct,
            qty, status);
    }

    // ── CREATE TRANSACTION ────────────────────────────────────────────────────
    public async Task<TransactionDetailDto> CreateTransactionAsync(
        CreateTransactionRequest req, int userId, CancellationToken ct = default)
    {
        // Get user to check discount caps
        var cashier = await _uow.Users.GetByIdAsync(req.CashierId, ct)
            ?? throw new NotFoundException("User", req.CashierId);

        var receiptNo = req.IsOffline
            ? req.TempReceiptNo ?? _receiptSvc.GenerateTemp(DateTime.UtcNow, 0)
            : await _receiptSvc.GenerateAsync(req.BranchId, DateTime.UtcNow, ct);

        var txn = Transaction.Create(receiptNo, req.BranchId, req.CashierId,
            req.CustomerId, req.IsOffline, req.IsOffline ? receiptNo : null);

        await _uow.BeginTransactionAsync();
        try
        {
            foreach (var lineReq in req.Lines)
            {
                var variant = await _uow.Variants.GetByIdAsync(lineReq.VariantId, ct)
                    ?? throw new NotFoundException("ProductVariant", lineReq.VariantId);

                if (!variant.IsActive)
                    throw new BusinessRuleException(
                        $"Variant {variant.Barcode} is not available for sale.",
                        "VARIANT_INACTIVE");

                // Check stock (skip for offline — shadow stock checked client-side)
                if (!req.IsOffline)
                {
                    var stock = await _uow.Stock.GetAsync(lineReq.VariantId, req.BranchId, ct);
                    if ((stock?.QtyAvailable ?? 0) < lineReq.Qty)
                        throw new InsufficientStockException(
                            lineReq.VariantId, lineReq.Qty, stock?.QtyAvailable ?? 0);
                }

                // Enforce discount cap by role
                var effectiveDiscount = DiscountService.GetEffective(
                    lineReq.DiscountPct, cashier.Role, variant.MaxDiscountPct);

                var line = TransactionLine.Create(
                    0, lineReq.VariantId, lineReq.Qty,
                    variant.SellingPrice, effectiveDiscount);

                txn.AddLine(line);
            }

            await _uow.Transactions.AddAsync(txn, ct);
            await _uow.SaveChangesAsync(ct);
            await _uow.CommitAsync();

            _logger.LogInformation("Transaction {Receipt} opened by cashier {CashierId}",
                receiptNo, req.CashierId);

            return await MapToDetailAsync(txn, ct);
        }
        catch
        {
            await _uow.RollbackAsync();
            throw;
        }
    }

    // ── GET TRANSACTION ───────────────────────────────────────────────────────
    public async Task<TransactionDetailDto> GetTransactionAsync(int txnId,
        CancellationToken ct = default)
    {
        var txn = await _uow.Transactions.GetWithLinesAsync(txnId, ct)
            ?? throw new NotFoundException("Transaction", txnId);
        return await MapToDetailAsync(txn, ct);
    }

    // ── PROCESS PAYMENT ───────────────────────────────────────────────────────
    public async Task<CompletedSaleDto> ProcessPaymentAsync(int txnId,
        ProcessPaymentRequest req, int userId, CancellationToken ct = default)
    {
        var txn = await _uow.Transactions.GetWithLinesAsync(txnId, ct)
            ?? throw new NotFoundException("Transaction", txnId);

        if (txn.Status == TransactionStatus.Completed)
            throw new BusinessRuleException(
                "Transaction is already completed.", "TXN_ALREADY_COMPLETED");

        await _uow.BeginTransactionAsync();
        try
        {
            // Add payments
            foreach (var p in req.Payments)
            {
                var method = Enum.Parse<PaymentMethod>(p.Method);
                txn.AddPayment(Payment.Create(0, method, p.Amount, p.Reference));
            }

            // Complete — validates payment total >= grand total
            txn.Complete();

            // Decrement stock for each line
            foreach (var line in txn.Lines)
            {
                var stock = await _uow.Stock.GetAsync(line.VariantId, txn.BranchId, ct)
                    ?? throw new NotFoundException("StockLevel",
                        $"{line.VariantId}:{txn.BranchId}");
                stock.Sell(line.Qty);
                _uow.Stock.Update(stock);
            }

            // Loyalty points — 1 point per SAR spent
            int pointsEarned   = 0;
            int? newBalance    = null;
            var customer = null as Customer;
            if (txn.CustomerId.HasValue)
            {
                customer = await _uow.Customers.GetByIdAsync(txn.CustomerId.Value, ct);
                if (customer != null)
                {
                    pointsEarned = (int)Math.Floor(txn.GrandTotal * LOYALTY_POINTS_PER_SAR);
                    customer.EarnPoints(pointsEarned);
                    customer.AddSpend(txn.GrandTotal);
                    newBalance = customer.LoyaltyPoints;
                    _uow.Customers.Update(customer);
                }
            }

            _uow.Transactions.Update(txn);

            // Generate ZATCA QR
            var vatRegNo = _config["BTQMS:VATRegistrationNumber"] ?? "";
            var sellerName = _config["BTQMS:BoutiqueName"] ?? "BTQMS Boutique";
            var qrCode = _zatcaSvc.GenerateQrCode(
                sellerName, vatRegNo,
                txn.CompletedAt ?? DateTime.UtcNow,
                txn.GrandTotal, txn.VATAmount);

            // Generate receipt PDF
            var pdfUrl = await _receiptPdfSvc.GenerateAsync(txn, qrCode, ct);

            // Audit log
            await _uow.AuditLog.LogAsync(AuditLog.Create(
                "Transaction.Complete", "Transaction", txn.ReceiptNumber,
                userId, null, null,
                $"Total:SAR {txn.GrandTotal:F2}, VAT:SAR {txn.VATAmount:F2}, " +
                $"Points:{pointsEarned}"), ct);

            await _uow.SaveChangesAsync(ct);
            await _uow.CommitAsync();

            // ── Send receipt notification (fire and forget) ────────────────
            if (txn.CustomerId.HasValue && customer != null)
            {
                var email = customer.Email;
                var phone = customer.Phone;
                var name = customer.FullName;
                var id = txn.TxnId;
                _ = Task.Run(async () =>
                {
                    using var scope = _scopeFactory.CreateScope();
                    var notifSvclocal = scope.ServiceProvider
                        .GetRequiredService<INotificationService>();
                    try
                    {
                        await notifSvclocal.SendSaleReceiptAsync(
                            id, email, phone, name, CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex,
                            "Receipt notification failed for TxnId {TxnId} — sale still completed.", id);
                    }
                });
            }
            // Calculate cash change
            var cashPaid = req.Payments
                .Where(p => p.Method == "Cash")
                .Sum(p => p.Amount);
            var change = Math.Max(0, cashPaid - txn.GrandTotal);

            _logger.LogInformation(
                "Sale {Receipt} completed — SAR {Total}, {Points} loyalty pts",
                txn.ReceiptNumber, txn.GrandTotal, pointsEarned);

            return new CompletedSaleDto(
                txn.TxnId, txn.ReceiptNumber,
                txn.GrandTotal, txn.VATAmount,
                change, pointsEarned, newBalance,
                qrCode, pdfUrl, txn.IsOffline);
        }
        catch
        {
            await _uow.RollbackAsync();
            throw;
        }
    }

    // ── HOLD TRANSACTION ──────────────────────────────────────────────────────
    public async Task<TransactionDetailDto> HoldTransactionAsync(int txnId,
        CancellationToken ct = default)
    {
        var txn = await _uow.Transactions.GetWithLinesAsync(txnId, ct)
            ?? throw new NotFoundException("Transaction", txnId);

        txn.Hold();
        _uow.Transactions.Update(txn);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation("Transaction {Receipt} held", txn.ReceiptNumber);
        return await MapToDetailAsync(txn, ct);
    }

    // ── RECALL TRANSACTION ────────────────────────────────────────────────────
    public async Task<TransactionDetailDto> RecallTransactionAsync(int txnId,
        CancellationToken ct = default)
    {
        var txn = await _uow.Transactions.GetWithLinesAsync(txnId, ct)
            ?? throw new NotFoundException("Transaction", txnId);

        if (txn.Status != TransactionStatus.Held)
            throw new BusinessRuleException(
                "Only held transactions can be recalled.", "TXN_NOT_HELD");

        txn.Resume();
        _uow.Transactions.Update(txn);
        await _uow.SaveChangesAsync(ct);
        return await MapToDetailAsync(txn, ct);
    }

    // ── GET HELD TRANSACTIONS ─────────────────────────────────────────────────
    public async Task<List<HeldTransactionDto>> GetHeldTransactionsAsync(
        int branchId, CancellationToken ct = default)
    {
        var txns = await _uow.Transactions.GetByDateRangeAsync(
            branchId, DateTime.UtcNow.Date, DateTime.UtcNow, ct);

        var held = txns.Where(t => t.Status == TransactionStatus.Held);
        var dtos = new List<HeldTransactionDto>();

        foreach (var t in held)
        {
            var customer = t.CustomerId.HasValue
                ? await _uow.Customers.GetByIdAsync(t.CustomerId.Value, ct) : null;
            dtos.Add(new HeldTransactionDto(
                t.TxnId, t.ReceiptNumber, t.CustomerId,
                customer?.FullName, t.GrandTotal,
                t.Lines.Sum(l => l.Qty), t.CreatedAt));
        }
        return dtos;
    }

    // ── VOID TRANSACTION ──────────────────────────────────────────────────────
    public async Task VoidTransactionAsync(int txnId, string reason,
        int userId, CancellationToken ct = default)
    {
        var txn = await _uow.Transactions.GetWithLinesAsync(txnId, ct)
            ?? throw new NotFoundException("Transaction", txnId);

        txn.Void(reason, userId);
        _uow.Transactions.Update(txn);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Transaction.Void", "Transaction", txn.ReceiptNumber,
            userId, null, null, $"Reason: {reason}"), ct);

        await _uow.SaveChangesAsync(ct);
        _logger.LogInformation("Transaction {Receipt} voided. Reason: {Reason}",
            txn.ReceiptNumber, reason);
    }

    // ── PROCESS RETURN ────────────────────────────────────────────────────────
    public async Task<ReturnResultDto> ProcessReturnAsync(CreateReturnRequest req,
        int userId, CancellationToken ct = default)
    {
        // Find original transaction
        var original = await _uow.Transactions.GetByReceiptNumberAsync(
            req.OriginalReceiptNumber, ct)
            ?? throw new NotFoundException("Transaction", req.OriginalReceiptNumber);

        if (original.Status != TransactionStatus.Completed)
            throw new BusinessRuleException(
                "Returns can only be processed against completed transactions.",
                "TXN_NOT_COMPLETED");

        // Check return window (7 days)
        var returnDays = int.TryParse(_config["BTQMS:ReturnPolicyDays"], out var d) ? d : 7;
        if (original.CompletedAt.HasValue &&
            (DateTime.UtcNow - original.CompletedAt.Value).TotalDays > returnDays)
            throw new BusinessRuleException(
                $"Return period of {returnDays} days has expired.", "RETURN_EXPIRED");

        // Build return receipt number
        var returnReceiptNo = $"RET-{original.ReceiptNumber}";

        // Create return transaction
        var returnTxn = Transaction.Create(
            returnReceiptNo, original.BranchId, userId, original.CustomerId);

        decimal refundTotal = 0;
        var returnedLines   = new List<TransactionLineDetailDto>();

        await _uow.BeginTransactionAsync();
        try
        {
            foreach (var lineReq in req.Lines)
            {
                // Find original line
                var origLine = original.Lines
                    .FirstOrDefault(l => l.LineId == lineReq.OriginalLineId)
                    ?? throw new NotFoundException("TransactionLine", lineReq.OriginalLineId);

                if (lineReq.ReturnQty > origLine.Qty)
                    throw new BusinessRuleException(
                        $"Cannot return {lineReq.ReturnQty} — original quantity was {origLine.Qty}.",
                        "RETURN_QTY_EXCEEDED");

                // Negative qty line for return
                var returnLine = TransactionLine.Create(
                    0, origLine.VariantId, lineReq.ReturnQty,
                    origLine.UnitPrice, origLine.DiscountPct);

                refundTotal += returnLine.LineTotal;

                var variant = await _uow.Variants.GetByIdAsync(origLine.VariantId, ct);
                returnedLines.Add(new TransactionLineDetailDto(
                    0, origLine.VariantId,
                    variant?.Product?.Name   ?? "",
                    variant?.Product?.NameAr ?? "",
                    variant?.Color ?? "", variant?.Size?.Label ?? "",
                    variant?.Barcode ?? "",
                    lineReq.ReturnQty, origLine.UnitPrice, origLine.DiscountPct,
                    returnLine.DiscountAmt, returnLine.LineTotal, returnLine.VATAmount));

                // Return stock to shelf
                var stock = await _uow.Stock.GetAsync(origLine.VariantId, original.BranchId, ct);
                if (stock != null)
                {
                    stock.Return(lineReq.ReturnQty);
                    _uow.Stock.Update(stock);
                }
            }

            // Mark original as Returned
            SetProp(original, "Status", TransactionStatus.Returned);
            _uow.Transactions.Update(original);

            // Reverse loyalty points if customer
            if (original.CustomerId.HasValue)
            {
                var customer = await _uow.Customers.GetByIdAsync(original.CustomerId.Value, ct);
                if (customer != null)
                {
                    var pointsToReverse = (int)Math.Floor(refundTotal * LOYALTY_POINTS_PER_SAR);
                    if (customer.LoyaltyPoints >= pointsToReverse)
                        customer.RedeemPoints(pointsToReverse);
                    customer.AddSpend(-refundTotal);
                    _uow.Customers.Update(customer);
                }
            }

            await _uow.AuditLog.LogAsync(AuditLog.Create(
                "Transaction.Return", "Transaction", original.ReceiptNumber,
                userId, null, null,
                $"ReturnMethod:{req.ReturnMethod}, RefundAmt:SAR {refundTotal:F2}"), ct);

            await _uow.SaveChangesAsync(ct);
            await _uow.CommitAsync();

            _logger.LogInformation(
                "Return processed against {Receipt} — SAR {Amount} ({Method})",
                req.OriginalReceiptNumber, refundTotal, req.ReturnMethod);

            var refundVat = VatHelper.Extract(refundTotal);
            return new ReturnResultDto(
                0, returnReceiptNo, refundTotal, refundVat,
                req.ReturnMethod, returnedLines);
        }
        catch
        {
            await _uow.RollbackAsync();
            throw;
        }
    }

    // ── END OF DAY SUMMARY ────────────────────────────────────────────────────
    public async Task<EODReportDto> GetEODSummaryAsync(int branchId, DateOnly date,
        CancellationToken ct = default)
    {
        var from = date.ToDateTime(TimeOnly.MinValue);
        var to   = date.ToDateTime(TimeOnly.MaxValue);
        var txns = await _uow.Transactions.GetByDateRangeAsync(branchId, from, to, ct);
        var list = txns.ToList();
        return await BuildEODReport(branchId, date, list, 0, 0, null, ct);
    }

    // ── CLOSE SHIFT ───────────────────────────────────────────────────────────
    public async Task<EODReportDto> CloseShiftAsync(CloseShiftRequest req,
        int userId, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var from  = today.ToDateTime(TimeOnly.MinValue);
        var to    = today.ToDateTime(TimeOnly.MaxValue);
        var txns  = await _uow.Transactions.GetByDateRangeAsync(req.BranchId, from, to, ct);
        var list  = txns.ToList();

        var report = await BuildEODReport(req.BranchId, today, list,
            req.OpeningFloat, req.DeclaredCash, req.VarianceNotes, ct);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "POS.CloseShift", "EOD", today.ToString("yyyyMMdd"), userId, null, null,
            $"Declared:SAR {req.DeclaredCash:F2}, " +
            $"Variance:SAR {report.Summary.CashVariance:F2}"), ct);

        await _uow.SaveChangesAsync(ct);

        // ── Send EOD summary to owner (fire and forget) ────────────────
        var ownerEmail = await _uow.Settings.GetValueAsync("LowStockAlertEmail", ct);
        if (!string.IsNullOrWhiteSpace(ownerEmail))
        {
            var sales = report.Summary.GrossSales;
            var count = report.Summary.TransactionCount;
            var date = today;
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var notifSvclocal = scope.ServiceProvider.GetRequiredService<INotificationService>();

                    await notifSvclocal.SendEODSummaryAsync(
                        ownerEmail, sales, count, date, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "EOD summary notification failed.");
                }
            });
        }
        _logger.LogInformation(
            "Shift closed for branch {BranchId} — {Count} transactions, SAR {Total}",
            req.BranchId, report.Summary.TransactionCount, report.Summary.GrossSales);

        return report;
    }

    // ── EOD Report Builder ────────────────────────────────────────────────────
    private async Task<EODReportDto> BuildEODReport(int branchId, DateOnly date,
        List<Transaction> allTxns, decimal openingFloat, decimal declaredCash,
        string? varianceNotes, CancellationToken ct)
    {
        var completed = allTxns.Where(t => t.Status == TransactionStatus.Completed).ToList();
        var voided    = allTxns.Where(t => t.Status == TransactionStatus.Voided).ToList();
        var returned  = allTxns.Where(t => t.Status == TransactionStatus.Returned).ToList();

        var grossSales    = completed.Sum(t => t.GrandTotal);
        var discountTotal = completed.Sum(t => t.DiscountTotal);
        var vatCollected  = completed.Sum(t => t.VATAmount);

        // Payment breakdown
        var paymentBreakdown = new List<EODPaymentBreakdownDto>();
        decimal cashSales = 0, madaSales = 0, cardSales = 0, otherSales = 0;

        foreach (var txn in completed)
        {
            var withLines = await _uow.Transactions.GetWithLinesAsync(txn.TxnId, ct);
            if (withLines == null) continue;

            foreach (var payment in withLines.Payments)
            {
                switch (payment.Method)
                {
                    case PaymentMethod.Cash:        cashSales  += payment.Amount; break;
                    case PaymentMethod.Mada:        madaSales  += payment.Amount; break;
                    case PaymentMethod.Card:        cardSales  += payment.Amount; break;
                    default:                        otherSales += payment.Amount; break;
                }
            }
        }

        // Group payment breakdown
        var methods = completed
            .SelectMany(t => t.Payments)
            .GroupBy(p => p.Method.ToString())
            .Select(g => new EODPaymentBreakdownDto(g.Key, g.Count(), g.Sum(p => p.Amount)))
            .ToList();

        var expectedCash = openingFloat + cashSales;
        var variance     = declaredCash - expectedCash;

        var summary = new EODSummaryDto(
            branchId, date, "",
            openingFloat, cashSales, madaSales, cardSales, otherSales,
            grossSales, discountTotal, vatCollected,
            grossSales - discountTotal,
            completed.Count, voided.Count, returned.Count,
            expectedCash, declaredCash, variance, varianceNotes, methods);

        // Map transactions for report
        var txnDtos  = MapToSummaryList(completed);
        var voidDtos = MapToSummaryList(voided);
        var retDtos  = MapToSummaryList(returned);

        return new EODReportDto(summary, txnDtos, voidDtos, retDtos);
    }

    // ── Mappers ───────────────────────────────────────────────────────────────
    private async Task<TransactionDetailDto> MapToDetailAsync(Transaction txn,
        CancellationToken ct)
    {
        var cashier  = await _uow.Users.GetByIdAsync(txn.CashierId, ct);
        Customer? customer = null;
        if (txn.CustomerId.HasValue)
            customer = await _uow.Customers.GetByIdAsync(txn.CustomerId.Value, ct);

        var lineDtos = new List<TransactionLineDetailDto>();
        foreach (var line in txn.Lines)
        {
            var variant = await _uow.Variants.GetByIdAsync(line.VariantId, ct);
            lineDtos.Add(new TransactionLineDetailDto(
                line.LineId, line.VariantId,
                variant?.Product?.Name   ?? "",
                variant?.Product?.NameAr ?? "",
                variant?.Color ?? "", variant?.Size?.Label ?? "",
                variant?.Barcode ?? "",
                line.Qty, line.UnitPrice, line.DiscountPct,
                line.DiscountAmt, line.LineTotal, line.VATAmount));
        }

        var paymentDtos = txn.Payments.Select(p => new PaymentDetailDto(
            p.PaymentId, p.Method.ToString(), p.Amount, p.Reference, p.PaidAt)).ToList();

        return new TransactionDetailDto(
            txn.TxnId, txn.ReceiptNumber, txn.Status.ToString(),
            txn.BranchId, txn.CashierId, cashier?.FullName ?? "",
            txn.CustomerId, customer?.FullName, customer?.LoyaltyPoints,
            txn.SubTotal, txn.DiscountTotal, txn.VATAmount, txn.GrandTotal,
            txn.Notes, txn.VoidReason, txn.IsOffline,
            txn.CreatedAt, txn.CompletedAt, lineDtos, paymentDtos);
    }

    private static List<TransactionSummaryDto> MapToSummaryList(
        IEnumerable<Transaction> txns) =>
        txns.Select(t => new TransactionSummaryDto(
            t.TxnId, t.ReceiptNumber, t.Status.ToString(),
            t.BranchId, t.CashierId, t.CustomerId, null,
            t.SubTotal, t.DiscountTotal, t.VATAmount, t.GrandTotal,
            t.IsOffline, t.CreatedAt, t.CompletedAt)).ToList();

    private static void SetProp(object obj, string name, object? value) =>
        obj.GetType().GetProperty(name)?.SetValue(obj, value);
}
