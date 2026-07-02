namespace BTQMS.Application.DTOs;

// ── API Response envelope ─────────────────────────────────────────────────────
public record ApiResponse<T>(bool Success, T? Data, ApiError? Error, DateTime Timestamp)
{
    public static ApiResponse<T> Ok(T data) =>
        new(true, data, null, DateTime.UtcNow);
    public static ApiResponse<T> Fail(string code, string message, string? field = null) =>
        new(false, default, new ApiError(code, message, field), DateTime.UtcNow);
}

public record ApiError(string Code, string Message, string? Field = null);

// ── Auth DTOs ─────────────────────────────────────────────────────────────────
public record LoginRequest(string Email, string Password, string? DeviceId);
public record LoginResponse(string AccessToken, int ExpiresIn, UserDto User);
public record RefreshTokenRequest(string RefreshToken);

// ── User DTOs ─────────────────────────────────────────────────────────────────
public record UserDto(int UserId, string FullName, string FullNameAr,
    string Email, string Role, int BranchId);
/*
// ── Product DTOs (Sprint 0 simple versions — replaced by Sprint 1 versions in ProductDtos.cs) ──
// ProductDto kept for any legacy references
public record ProductDto(int ProductId, string Name, string NameAr,
    string Category, string Brand, bool IsActive, int VariantCount);

// VariantDto kept for any legacy references
public record VariantDto(int VariantId, int ProductId, string ProductName,
    string Color, string ColorAr, string? ColorHex, string Size,
    string Barcode, decimal SellingPrice, decimal? MaxDiscountPct,
    int ReorderLevel, int QtyAvailable, bool IsActive);
// ── POS / Transaction DTOs ────────────────────────────────────────────────────
public record CartLineRequest(int VariantId, int Qty, decimal DiscountPct);
public record CreateTransactionRequest(int BranchId, int CashierId,
    int? CustomerId, List<CartLineRequest> Lines, bool IsOffline = false,
    string? TempReceiptNo = null);

public record PaymentRequest(string Method, decimal Amount, string? Reference);
public record ProcessPaymentRequest(List<PaymentRequest> Payments);

public record TransactionDto(int TxnId, string ReceiptNumber, string Status,
    decimal SubTotal, decimal DiscountTotal, decimal VATAmount, decimal GrandTotal,
    List<TransactionLineDto> Lines, DateTime CreatedAt);

public record TransactionLineDto(int LineId, int VariantId, string ProductName,
    string Color, string Size, int Qty, decimal UnitPrice,
    decimal DiscountPct, decimal DiscountAmt, decimal LineTotal);

public record CompletedSaleDto(int TxnId, string ReceiptNumber,
    string ReceiptPdfUrl, string ZatcaQrCode, decimal Change);
*/
// ── GRN DTOs ──────────────────────────────────────────────────────────────────
/*
 // Sprint 2
public record CreateGRNRequest(int? POId, int BranchId,
    List<GRNLineRequest> Lines, string? Notes);

public record GRNLineRequest(int VariantId, int ReceivedQty, decimal UnitCost);
*/
public record GRNDto(int GRNId, string GRNNumber, string Status,
    int? POId, List<GRNLineDto> Lines, List<DiscrepancyDto> Discrepancies);

public record GRNLineDto(int GRNLineId, int VariantId, string ProductName,
    int ReceivedQty, decimal UnitCost, bool IsDiscrepancy);

public record DiscrepancyDto(int VariantId, string VariantName,
    int OrderedQty, int ReceivedQty, int Variance);

// ── Stock DTOs ────────────────────────────────────────────────────────────────
public record StockLevelDto(int VariantId, string ProductName, string Color,
    string Size, string Barcode, int QtyOnHand, int QtyReserved,
    int QtyAvailable, int ReorderLevel, string StockStatus);

public record StockAdjustmentRequest(int VariantId, int BranchId,
    string ReasonCode, int NewQty, string? Notes);

// ── Report DTOs ───────────────────────────────────────────────────────────────
public record SalesSummaryDto(DateOnly From, DateOnly To, decimal GrossSales,
    decimal DiscountTotal, decimal VATCollected, decimal NetSales,
    int TransactionCount, decimal AvgBasket, decimal GrossProfit,
    decimal GrossProfitPct, List<PaymentMethodBreakdownDto> ByPaymentMethod,
    List<TopProductDto> TopProducts);

public record PaymentMethodBreakdownDto(string Method, decimal Amount, decimal Pct);
public record TopProductDto(int VariantId, string Name, int QtySold, decimal Revenue);

// ── Customer / Loyalty DTOs ───────────────────────────────────────────────────
public record CustomerDto(int CustomerId, string FullName, string FullNameAr, string Phone,
    string? Email, int LoyaltyPoints, decimal TotalSpend);

public record CreateCustomerRequest(string FullName, string FullNameAr, string Phone, string? Email);

// ── Void transaction ──────────────────────────────────────────────────────────
//public record VoidTransactionRequest(string Reason);


// ── Customer DTOs (extended) ──────────────────────────────────────────────────
public record UpdateCustomerRequest(
    string FullName,
    string FullNameAr,
    string? Email
);

public record CustomerLoyaltyDto(
    int CustomerId,
    string FullName,
    string FullNameAr,
    string Phone,
    int LoyaltyPoints,
    decimal PointsValueSAR,   // LoyaltyPoints / 100 * 10
    DateTime? PointsExpiry,
    decimal TotalSpend
);

public record RedeemPointsRequest(int Points);
/*
// ── Variant list DTO (flat — for POS grid and variant list endpoints) ─────────
public record VariantListDto(
    int VariantId,
    int ProductId,
    string ProductName,
    string ProductNameAr,
    string Category,
    string Brand,
    string Color,
    string ColorAr,
    string? ColorHex,
    string Size,
    int SizeId,
    string Barcode,
    decimal SellingPrice,
    decimal CostPrice,         // 0 for Cashier/Clerk roles
    decimal? MaxDiscountPct,
    int ReorderLevel,
    int QtyOnHand,
    int QtyAvailable,
    string StockStatus,       // OK | Low | Out
    bool IsActive
);
*/
