namespace BTQMS.Application.DTOs;

// ── Sales Summary ─────────────────────────────────────────────────────────────
public record SalesSummaryReportDto(
    DateOnly    From,
    DateOnly    To,
    int         BranchId,
    decimal     GrossSales,
    decimal     DiscountTotal,
    decimal     VATCollected,
    decimal     NetSales,
    decimal     GrossProfit,
    decimal     GrossProfitPct,
    int         TransactionCount,
    int         VoidCount,
    int         ReturnCount,
    decimal     AvgBasketValue,
    decimal     AvgItemsPerBasket,
    List<DailySalesDto>            DailyBreakdown,
    List<PaymentMethodSummaryDto>  PaymentBreakdown,
    List<TopProductReportDto>      TopProducts,
    List<TopCategoryReportDto>     TopCategories,
    List<CashierSalesDto>          ByCashier
);

public record DailySalesDto(
    DateOnly Date,
    int      TransactionCount,
    decimal  GrossSales,
    decimal  DiscountTotal,
    decimal  NetSales,
    decimal  VATCollected
);

public record PaymentMethodSummaryDto(
    string  Method,
    int     Count,
    decimal Amount,
    decimal Pct
);

public record TopProductReportDto(
    int     VariantId,
    int     ProductId,
    string  ProductName,
    string  ProductNameAr,
    string  Color,
    string  Size,
    string  Barcode,
    int     QtySold,
    decimal Revenue,
    decimal CostTotal,
    decimal GrossProfit,
    decimal GrossProfitPct
);

public record TopCategoryReportDto(
    int     CategoryId,
    string  CategoryName,
    string  CategoryNameAr,
    int     QtySold,
    decimal Revenue,
    decimal Pct
);

public record CashierSalesDto(
    int     UserId,
    string  FullName,
    int     TransactionCount,
    decimal GrossSales,
    decimal DiscountTotal,
    decimal NetSales,
    decimal AvgBasket
);

// ── VAT Report ────────────────────────────────────────────────────────────────
public record VATReportDto(
    DateOnly From,
    DateOnly To,
    string   VATRegistrationNumber,
    decimal  TotalSalesInclVAT,
    decimal  TotalVATCollected,
    decimal  TotalSalesExclVAT,
    decimal  VATRate,
    List<VATBreakdownDto> DailyBreakdown
);

public record VATBreakdownDto(
    DateOnly Date,
    decimal  SalesInclVAT,
    decimal  VATAmount,
    decimal  SalesExclVAT,
    int      InvoiceCount
);

// ── Gross Profit ──────────────────────────────────────────────────────────────
public record GrossProfitReportDto(
    DateOnly From,
    DateOnly To,
    decimal  Revenue,
    decimal  CostOfGoodsSold,
    decimal  GrossProfit,
    decimal  GrossProfitPct,
    decimal  TotalDiscounts,
    List<ProfitByCategoryDto> ByCategory
);

public record ProfitByCategoryDto(
    string  CategoryName,
    string  CategoryNameAr,
    decimal Revenue,
    decimal CostOfGoods,
    decimal GrossProfit,
    decimal GrossProfitPct
);

// ── Stock Reports ─────────────────────────────────────────────────────────────
public record StockOnHandReportDto(
    DateOnly    ReportDate,
    int         BranchId,
    int         TotalSKUs,
    int         InStockSKUs,
    int         LowStockSKUs,
    int         OutOfStockSKUs,
    decimal     TotalValueAtCost,
    decimal     TotalValueAtRetail,
    decimal     PotentialMargin,
    List<StockOnHandLineDto> Items
);

public record StockOnHandLineDto(
    int     VariantId,
    string  ProductName,
    string  ProductNameAr,
    string  Category,
    string  Color,
    string  Size,
    string  Barcode,
    decimal CostPrice,
    decimal SellingPrice,
    int     QtyOnHand,
    int     QtyReserved,
    int     QtyAvailable,
    int     ReorderLevel,
    decimal StockValueAtCost,
    decimal StockValueAtRetail,
    string  StockStatus          // OK | Low | Out
);

public record SlowMoverReportDto(
    int      VariantId,
    string   ProductName,
    string   ProductNameAr,
    string   Category,
    string   Color,
    string   Size,
    string   Barcode,
    int      QtyOnHand,
    decimal  StockValueAtCost,
    int      QtySoldLast30Days,
    int      QtySoldLast90Days,
    DateTime? LastSoldAt,
    int      DaysSinceLastSale,
    string   Severity            // Slow | Stagnant | Dead
);

// ── Customer Reports ──────────────────────────────────────────────────────────
public record CustomerSalesReportDto(
    DateOnly From,
    DateOnly To,
    int      TotalCustomers,
    int      NewCustomers,
    int      ReturningCustomers,
    decimal  RevenueFromLoyalty,
    List<TopCustomerDto> TopCustomers
);

public record TopCustomerDto(
    int     CustomerId,
    string  FullName,
    string  Phone,
    int     TransactionCount,
    decimal TotalSpent,
    int     LoyaltyPoints,
    DateTime? LastPurchaseAt
);

// ── Report query params ───────────────────────────────────────────────────────
public record ReportQueryParams(
    DateOnly  From,
    DateOnly  To,
    int       BranchId    = 1,
    int?      CategoryId  = null,
    int?      CashierId   = null,
    int       TopN        = 10
);
