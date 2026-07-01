using BTQMS.Application.DTOs;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Enums;
using BTQMS.Domain.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;

// ── Reports Service Interface ─────────────────────────────────────────────────
public interface IReportsService
{
    Task<SalesSummaryReportDto>  GetSalesSummaryAsync(ReportQueryParams q, CancellationToken ct = default);
    Task<VATReportDto>           GetVATReportAsync(ReportQueryParams q, CancellationToken ct = default);
    Task<GrossProfitReportDto>   GetGrossProfitAsync(ReportQueryParams q, CancellationToken ct = default);
    Task<StockOnHandReportDto>   GetStockOnHandAsync(int branchId, CancellationToken ct = default);
    Task<List<SlowMoverReportDto>> GetSlowMoversAsync(int branchId, int daysThreshold, CancellationToken ct = default);
    Task<CustomerSalesReportDto> GetCustomerSalesAsync(ReportQueryParams q, CancellationToken ct = default);
}

// ── Reports Service Implementation ───────────────────────────────────────────
public class ReportsService : IReportsService
{
    private readonly IUnitOfWork            _uow;
    private readonly IConfiguration        _config;
    private readonly ILogger<ReportsService> _logger;

    public ReportsService(IUnitOfWork uow, IConfiguration config,
        ILogger<ReportsService> logger)
    {
        _uow    = uow;
        _config = config;
        _logger = logger;
    }

    // ── SALES SUMMARY ─────────────────────────────────────────────────────────
    public async Task<SalesSummaryReportDto> GetSalesSummaryAsync(
        ReportQueryParams q, CancellationToken ct = default)
    {
        var from = q.From.ToDateTime(TimeOnly.MinValue);
        var to   = q.To.ToDateTime(TimeOnly.MaxValue);

        var allTxns = await _uow.Transactions.GetByDateRangeAsync(q.BranchId, from, to, ct);
        var txns    = allTxns.ToList();

        var completed = txns.Where(t => t.Status == TransactionStatus.Completed).ToList();
        var voided    = txns.Where(t => t.Status == TransactionStatus.Voided).ToList();
        var returned  = txns.Where(t => t.Status == TransactionStatus.Returned).ToList();

        var grossSales    = completed.Sum(t => t.GrandTotal);
        var discountTotal = completed.Sum(t => t.DiscountTotal);
        var vatCollected  = completed.Sum(t => t.VATAmount);
        var netSales      = grossSales - discountTotal;

        // Load completed txns with lines for product-level breakdown
        var txnDetails = new List<Transaction>();
        foreach (var t in completed)
        {
            var detail = await _uow.Transactions.GetWithLinesAsync(t.TxnId, ct);
            if (detail != null) txnDetails.Add(detail);
        }

        // Daily breakdown
        var daily = completed
            .GroupBy(t => DateOnly.FromDateTime(t.CreatedAt))
            .OrderBy(g => g.Key)
            .Select(g => new DailySalesDto(
                g.Key,
                g.Count(),
                g.Sum(t => t.GrandTotal),
                g.Sum(t => t.DiscountTotal),
                g.Sum(t => t.GrandTotal - t.DiscountTotal),
                g.Sum(t => t.VATAmount)))
            .ToList();

        // Payment method breakdown
        var allPayments = txnDetails.SelectMany(t => t.Payments).ToList();
        var totalPaid   = allPayments.Sum(p => p.Amount);
        var payBreakdown = allPayments
            .GroupBy(p => p.Method.ToString())
            .Select(g => new PaymentMethodSummaryDto(
                g.Key, g.Count(), g.Sum(p => p.Amount),
                totalPaid > 0 ? Math.Round(g.Sum(p => p.Amount) / totalPaid * 100, 1) : 0))
            .OrderByDescending(p => p.Amount)
            .ToList();

        // Top products
        var lineGroups = txnDetails
            .SelectMany(t => t.Lines)
            .GroupBy(l => l.VariantId)
            .ToList();

        var topProducts = new List<TopProductReportDto>();
        foreach (var g in lineGroups.OrderByDescending(g => g.Sum(l => l.LineTotal)).Take(q.TopN))
        {
            var variant = await _uow.Variants.GetByIdAsync(g.Key, ct);
            if (variant == null) continue;
            var qtySold    = g.Sum(l => l.Qty);
            var revenue    = g.Sum(l => l.LineTotal);
            var costTotal  = qtySold * variant.CostPrice;
            var profit     = revenue - costTotal;
            topProducts.Add(new TopProductReportDto(
                variant.VariantId, variant.ProductId,
                variant.Product?.Name   ?? "",
                variant.Product?.NameAr ?? "",
                variant.Color, variant.Size?.Label ?? "", variant.Barcode,
                qtySold, revenue, costTotal, profit,
                revenue > 0 ? Math.Round(profit / revenue * 100, 1) : 0));
        }

        // Top categories
        var catGroups = new Dictionary<int, (decimal Revenue, int Qty)>();
        foreach (var g in lineGroups)
        {
            var variant = await _uow.Variants.GetByIdAsync(g.Key, ct);
            if (variant?.Product == null) continue;
            var catId = variant.Product.CategoryId;
            var rev   = g.Sum(l => l.LineTotal);
            var qty   = g.Sum(l => l.Qty);
            if (catGroups.ContainsKey(catId))
                catGroups[catId] = (catGroups[catId].Revenue + rev, catGroups[catId].Qty + qty);
            else
                catGroups[catId] = (rev, qty);
        }

        var totalRev      = catGroups.Values.Sum(v => v.Revenue);
        var topCategories = new List<TopCategoryReportDto>();
        foreach (var kv in catGroups.OrderByDescending(k => k.Value.Revenue).Take(q.TopN))
        {
            var cat = await _uow.Categories.GetByIdAsync(kv.Key, ct);
            topCategories.Add(new TopCategoryReportDto(
                kv.Key, cat?.Name ?? "", cat?.NameAr ?? "",
                kv.Value.Qty, kv.Value.Revenue,
                totalRev > 0 ? Math.Round(kv.Value.Revenue / totalRev * 100, 1) : 0));
        }

        // By cashier
        var cashierGroups = completed.GroupBy(t => t.CashierId).ToList();
        var byCashier     = new List<CashierSalesDto>();
        foreach (var g in cashierGroups.OrderByDescending(g => g.Sum(t => t.GrandTotal)))
        {
            var user = await _uow.Users.GetByIdAsync(g.Key, ct);
            var sales = g.Sum(t => t.GrandTotal);
            byCashier.Add(new CashierSalesDto(
                g.Key, user?.FullName ?? "",
                g.Count(), sales,
                g.Sum(t => t.DiscountTotal),
                sales - g.Sum(t => t.DiscountTotal),
                g.Count() > 0 ? Math.Round(sales / g.Count(), 2) : 0));
        }

        // Gross profit
        var costOfGoods = topProducts.Sum(p => p.CostTotal);
        var grossProfit = grossSales - costOfGoods;
        var avgItems    = completed.Count > 0
            ? Math.Round((double)txnDetails.Sum(t => t.Lines.Sum(l => l.Qty)) / completed.Count, 1)
            : 0;

        return new SalesSummaryReportDto(
            q.From, q.To, q.BranchId,
            grossSales, discountTotal, vatCollected, netSales,
            grossProfit,
            grossSales > 0 ? Math.Round(grossProfit / grossSales * 100, 1) : 0,
            completed.Count, voided.Count, returned.Count,
            completed.Count > 0 ? Math.Round(grossSales / completed.Count, 2) : 0,
            (decimal)avgItems,
            daily, payBreakdown, topProducts, topCategories, byCashier);
    }

    // ── VAT REPORT ────────────────────────────────────────────────────────────
    public async Task<VATReportDto> GetVATReportAsync(ReportQueryParams q,
        CancellationToken ct = default)
    {
        var from = q.From.ToDateTime(TimeOnly.MinValue);
        var to   = q.To.ToDateTime(TimeOnly.MaxValue);

        var txns = (await _uow.Transactions.GetByDateRangeAsync(q.BranchId, from, to, ct))
            .Where(t => t.Status == TransactionStatus.Completed)
            .ToList();

        var vatRegNo = _config["BTQMS:VATRegistrationNumber"] ?? "";

        var daily = txns
            .GroupBy(t => DateOnly.FromDateTime(t.CreatedAt))
            .OrderBy(g => g.Key)
            .Select(g => new VATBreakdownDto(
                g.Key,
                g.Sum(t => t.GrandTotal),
                g.Sum(t => t.VATAmount),
                g.Sum(t => t.GrandTotal) - g.Sum(t => t.VATAmount),
                g.Count()))
            .ToList();

        var totalInclVAT = txns.Sum(t => t.GrandTotal);
        var totalVAT     = txns.Sum(t => t.VATAmount);

        return new VATReportDto(
            q.From, q.To, vatRegNo,
            totalInclVAT, totalVAT,
            totalInclVAT - totalVAT,
            0.15m, daily);
    }

    // ── GROSS PROFIT ──────────────────────────────────────────────────────────
    public async Task<GrossProfitReportDto> GetGrossProfitAsync(ReportQueryParams q,
        CancellationToken ct = default)
    {
        var from = q.From.ToDateTime(TimeOnly.MinValue);
        var to   = q.To.ToDateTime(TimeOnly.MaxValue);

        var txns = (await _uow.Transactions.GetByDateRangeAsync(q.BranchId, from, to, ct))
            .Where(t => t.Status == TransactionStatus.Completed)
            .ToList();

        var txnDetails = new List<Transaction>();
        foreach (var t in txns)
        {
            var detail = await _uow.Transactions.GetWithLinesAsync(t.TxnId, ct);
            if (detail != null) txnDetails.Add(detail);
        }

        var revenue    = txns.Sum(t => t.GrandTotal);
        var discounts  = txns.Sum(t => t.DiscountTotal);
        decimal cogs   = 0;

        // Category profit breakdown
        var catMap = new Dictionary<int, (decimal Rev, decimal Cogs)>();
        foreach (var txn in txnDetails)
        {
            foreach (var line in txn.Lines)
            {
                var variant = await _uow.Variants.GetByIdAsync(line.VariantId, ct);
                if (variant?.Product == null) continue;
                var catId   = variant.Product.CategoryId;
                var lineCogs = line.Qty * variant.CostPrice;
                cogs += lineCogs;
                if (catMap.ContainsKey(catId))
                    catMap[catId] = (catMap[catId].Rev + line.LineTotal,
                                     catMap[catId].Cogs + lineCogs);
                else
                    catMap[catId] = (line.LineTotal, lineCogs);
            }
        }

        var byCategory = new List<ProfitByCategoryDto>();
        foreach (var kv in catMap.OrderByDescending(k => k.Value.Rev - k.Value.Cogs))
        {
            var cat    = await _uow.Categories.GetByIdAsync(kv.Key, ct);
            var catRev = kv.Value.Rev;
            var catCogs= kv.Value.Cogs;
            var catGP  = catRev - catCogs;
            byCategory.Add(new ProfitByCategoryDto(
                cat?.Name ?? "", cat?.NameAr ?? "",
                catRev, catCogs, catGP,
                catRev > 0 ? Math.Round(catGP / catRev * 100, 1) : 0));
        }

        var grossProfit = revenue - cogs;
        return new GrossProfitReportDto(
            q.From, q.To, revenue, cogs, grossProfit,
            revenue > 0 ? Math.Round(grossProfit / revenue * 100, 1) : 0,
            discounts, byCategory);
    }

    // ── STOCK ON HAND ──────────────────────────────────────────────────────────
    public async Task<StockOnHandReportDto> GetStockOnHandAsync(int branchId,
        CancellationToken ct = default)
    {
        var stockLevels = await _uow.Stock.GetByBranchAsync(branchId, ct);
        var items       = new List<StockOnHandLineDto>();
        decimal totalCost = 0, totalRetail = 0;
        int inStock = 0, lowStock = 0, outOfStock = 0;

        foreach (var stock in stockLevels)
        {
            var variant = await _uow.Variants.GetByIdAsync(stock.VariantId, ct);
            if (variant == null) continue;

            var status = stock.QtyOnHand == 0 ? "Out"
                : stock.QtyOnHand <= variant.ReorderLevel ? "Low" : "OK";

            if (status == "Out") outOfStock++;
            else if (status == "Low") lowStock++;
            else inStock++;

            var valueCost   = stock.QtyOnHand * variant.CostPrice;
            var valueRetail = stock.QtyOnHand * variant.SellingPrice;
            totalCost   += valueCost;
            totalRetail += valueRetail;

            items.Add(new StockOnHandLineDto(
                variant.VariantId,
                variant.Product?.Name   ?? "",
                variant.Product?.NameAr ?? "",
                variant.Product?.Category?.Name ?? "",
                variant.Color, variant.Size?.Label ?? "", variant.Barcode,
                variant.CostPrice, variant.SellingPrice,
                stock.QtyOnHand, stock.QtyReserved, stock.QtyAvailable,
                variant.ReorderLevel,
                valueCost, valueRetail, status));
        }

        return new StockOnHandReportDto(
            DateOnly.FromDateTime(DateTime.UtcNow),
            branchId, items.Count,
            inStock, lowStock, outOfStock,
            totalCost, totalRetail,
            totalCost > 0 ? Math.Round((totalRetail - totalCost) / totalCost * 100, 1) : 0,
            items.OrderBy(i => i.ProductName).ToList());
    }

    // ── SLOW MOVERS ───────────────────────────────────────────────────────────
    public async Task<List<SlowMoverReportDto>> GetSlowMoversAsync(int branchId,
        int daysThreshold, CancellationToken ct = default)
    {
        var now        = DateTime.UtcNow;
        var stockLevels = await _uow.Stock.GetByBranchAsync(branchId, ct);
        var result     = new List<SlowMoverReportDto>();

        // Date ranges for comparison
        var from30 = now.AddDays(-30);
        var from90 = now.AddDays(-90);

        foreach (var stock in stockLevels.Where(s => s.QtyOnHand > 0))
        {
            var variant = await _uow.Variants.GetByIdAsync(stock.VariantId, ct);
            if (variant == null || !variant.IsActive) continue;

            // Get transaction lines for this variant in last 90 days
            var txns90 = (await _uow.Transactions.GetByDateRangeAsync(
                branchId, from90, now, ct))
                .Where(t => t.Status == TransactionStatus.Completed)
                .ToList();

            var txnsDetail90 = new List<Transaction>();
            foreach (var t in txns90)
            {
                var d = await _uow.Transactions.GetWithLinesAsync(t.TxnId, ct);
                if (d != null) txnsDetail90.Add(d);
            }

            var soldLast90 = txnsDetail90
                .SelectMany(t => t.Lines)
                .Where(l => l.VariantId == stock.VariantId)
                .Sum(l => l.Qty);

            var soldLast30 = txnsDetail90
                .Where(t => t.CreatedAt >= from30)
                .SelectMany(t => t.Lines)
                .Where(l => l.VariantId == stock.VariantId)
                .Sum(l => l.Qty);

            // Find last sale date
            var lastSaleTxn = txnsDetail90
                .Where(t => t.Lines.Any(l => l.VariantId == stock.VariantId))
                .OrderByDescending(t => t.CreatedAt)
                .FirstOrDefault();
            var lastSoldAt = lastSaleTxn?.CreatedAt;

            var daysSince = lastSoldAt.HasValue
                ? (int)(now - lastSoldAt.Value).TotalDays : 999;

            // Only include if slow — didn't sell in threshold days
            if (daysSince < daysThreshold) continue;

            var severity = daysSince > 180 ? "Dead"
                : daysSince > 90            ? "Stagnant"
                                             : "Slow";

            result.Add(new SlowMoverReportDto(
                variant.VariantId,
                variant.Product?.Name   ?? "",
                variant.Product?.NameAr ?? "",
                variant.Product?.Category?.Name ?? "",
                variant.Color, variant.Size?.Label ?? "", variant.Barcode,
                stock.QtyOnHand,
                stock.QtyOnHand * variant.CostPrice,
                soldLast30, soldLast90,
                lastSoldAt, daysSince, severity));
        }

        return result
            .OrderByDescending(r => r.DaysSinceLastSale)
            .ToList();
    }

    // ── CUSTOMER SALES ────────────────────────────────────────────────────────
    public async Task<CustomerSalesReportDto> GetCustomerSalesAsync(
        ReportQueryParams q, CancellationToken ct = default)
    {
        var from = q.From.ToDateTime(TimeOnly.MinValue);
        var to   = q.To.ToDateTime(TimeOnly.MaxValue);

        var txns = (await _uow.Transactions.GetByDateRangeAsync(q.BranchId, from, to, ct))
            .Where(t => t.Status == TransactionStatus.Completed && t.CustomerId.HasValue)
            .ToList();

        var customerGroups = txns.GroupBy(t => t.CustomerId!.Value).ToList();

        // Previous period for new vs returning
        var prevFrom  = q.From.AddDays(-(q.To.DayNumber - q.From.DayNumber));
        var prevTxns  = (await _uow.Transactions.GetByDateRangeAsync(
            q.BranchId, prevFrom.ToDateTime(TimeOnly.MinValue), from, ct))
            .Where(t => t.Status == TransactionStatus.Completed && t.CustomerId.HasValue)
            .Select(t => t.CustomerId!.Value)
            .ToHashSet();

        int newCustomers       = customerGroups.Count(g => !prevTxns.Contains(g.Key));
        int returningCustomers = customerGroups.Count(g => prevTxns.Contains(g.Key));

        var topCustomers = new List<TopCustomerDto>();
        foreach (var g in customerGroups
            .OrderByDescending(g => g.Sum(t => t.GrandTotal))
            .Take(q.TopN))
        {
            var customer = await _uow.Customers.GetByIdAsync(g.Key, ct);
            if (customer == null) continue;

            topCustomers.Add(new TopCustomerDto(
                g.Key,
                customer.FullName,
                customer.Phone,
                g.Count(),
                g.Sum(t => t.GrandTotal),
                customer.LoyaltyPoints,
                g.Max(t => (DateTime?)t.CreatedAt)));
        }

        return new CustomerSalesReportDto(
            q.From, q.To,
            customerGroups.Count,
            newCustomers, returningCustomers,
            0m, // loyalty revenue — Phase 2
            topCustomers);
    }
}
