using BTQMS.Application.DTOs;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;

// ── Customer Service Interface ────────────────────────────────────────────────
public interface ICustomerService
{
    Task<PagedResult<CustomerDto>> GetAllAsync(string? search, int page, int pageSize, CancellationToken ct = default);
    Task<CustomerDto>              GetByIdAsync(int customerId, CancellationToken ct = default);
    Task<CustomerDto>              GetByPhoneAsync(string phone, CancellationToken ct = default);
    Task<IEnumerable<CustomerDto>>               GetByPhoneSearchAsync(string phone, CancellationToken ct = default);
    Task<CustomerDto>              CreateAsync(CreateCustomerRequest req, CancellationToken ct = default);
    Task<CustomerDto>              UpdateAsync(int customerId, UpdateCustomerRequest req, CancellationToken ct = default);
    Task<CustomerLoyaltyDto>       GetLoyaltyAsync(int customerId, CancellationToken ct = default);
    Task<CustomerLoyaltyDto>       RedeemPointsAsync(int customerId, int points, CancellationToken ct = default);
}

// ── Customer Service Implementation ──────────────────────────────────────────
public class CustomerService : ICustomerService
{
    private readonly IUnitOfWork              _uow;
    private readonly ILogger<CustomerService> _logger;

    // 100 points = SAR 10
    private const int     REDEEM_RATE    = 100;
    private const decimal REDEEM_VALUE   = 10m;
    private const int     EXPIRY_MONTHS  = 12;

    public CustomerService(IUnitOfWork uow, ILogger<CustomerService> logger)
    {
        _uow    = uow;
        _logger = logger;
    }

    // ── GET ALL ───────────────────────────────────────────────────────────────
    public async Task<PagedResult<CustomerDto>> GetAllAsync(string? search,
        int page, int pageSize, CancellationToken ct = default)
    {
        var all = await _uow.Customers.GetAllAsync(ct);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.ToLower();
            all = all.Where(c =>
                c.FullName.ToLower().Contains(s) ||
                c.Phone.Contains(s) ||
                (c.Email != null && c.Email.ToLower().Contains(s)));
        }

        var list  = all.OrderByDescending(c => c.CreatedAt).ToList();
        var total = list.Count;
        var items = list
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(MapToDto)
            .ToList();

        return new PagedResult<CustomerDto>(
            items, total, page, pageSize,
            (int)Math.Ceiling((double)total / pageSize));
    }

    // ── GET BY ID ─────────────────────────────────────────────────────────────
    public async Task<CustomerDto> GetByIdAsync(int customerId,
        CancellationToken ct = default)
    {
        var c = await _uow.Customers.GetByIdAsync(customerId, ct)
            ?? throw new NotFoundException("Customer", customerId);
        return MapToDto(c);
    }

    // ── GET BY PHONE ──────────────────────────────────────────────────────────
    public async Task<CustomerDto> GetByPhoneAsync(string phone,
        CancellationToken ct = default)
    {
        var c = await _uow.Customers.GetByPhoneAsync(phone, ct)
            ?? throw new NotFoundException("Customer", phone);
        return MapToDto(c);
    }
    public async Task<IEnumerable<CustomerDto>> GetByPhoneSearchAsync(string phone,
    CancellationToken ct = default)
    {
        var c = await _uow.Customers.GetByPhoneSearchAsync(phone, ct)
            ?? throw new NotFoundException("Customer", phone);

        var dtos = new List<CustomerDto>();
        foreach (var a in c)
        {
            dtos.Add(MapToListDto(a));
        }

        return dtos;
    }

    // ── CREATE ────────────────────────────────────────────────────────────────
    public async Task<CustomerDto> CreateAsync(CreateCustomerRequest req,
        CancellationToken ct = default)
    {
        // Phone must be unique
        var existing = await _uow.Customers.GetByPhoneAsync(req.Phone, ct);
        if (existing != null)
            throw new BusinessRuleException(
                $"A customer with phone '{req.Phone}' already exists.",
                "DUPLICATE_CUSTOMER_PHONE");

        var customer = Customer.Create(req.FullName, req.FullNameAr ?? "", req.Phone, req.Email);

        await _uow.Customers.AddAsync(customer, ct);
        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Customer.Create", "Customer", null, null, null,
            null, $"Phone:{req.Phone}"), ct);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation("Customer {Phone} enrolled", req.Phone);
        return MapToDto(customer);
    }

    // ── UPDATE ────────────────────────────────────────────────────────────────
    public async Task<CustomerDto> UpdateAsync(int customerId,
        UpdateCustomerRequest req, CancellationToken ct = default)
    {
        var c = await _uow.Customers.GetByIdAsync(customerId, ct)
            ?? throw new NotFoundException("Customer", customerId);

        // Update via reflection (private setters)
        SetProp(c, "FullName",   req.FullName);
        SetProp(c, "FullNameAr", req.FullNameAr ?? "");
        SetProp(c, "Email",      req.Email);

        _uow.Customers.Update(c);
        await _uow.SaveChangesAsync(ct);
        return MapToDto(c);
    }

    // ── GET LOYALTY ───────────────────────────────────────────────────────────
    public async Task<CustomerLoyaltyDto> GetLoyaltyAsync(int customerId,
        CancellationToken ct = default)
    {
        var c = await _uow.Customers.GetByIdAsync(customerId, ct)
            ?? throw new NotFoundException("Customer", customerId);
        return MapToLoyaltyDto(c);
    }

    // ── REDEEM POINTS ─────────────────────────────────────────────────────────
    public async Task<CustomerLoyaltyDto> RedeemPointsAsync(int customerId,
        int points, CancellationToken ct = default)
    {
        if (points <= 0)
            throw new BusinessRuleException(
                "Redemption points must be greater than zero.", "INVALID_REDEEM_AMOUNT");

        if (points % REDEEM_RATE != 0)
            throw new BusinessRuleException(
                $"Points must be redeemed in multiples of {REDEEM_RATE}.",
                "INVALID_REDEEM_AMOUNT");

        var c = await _uow.Customers.GetByIdAsync(customerId, ct)
            ?? throw new NotFoundException("Customer", customerId);

        c.RedeemPoints(points);
        _uow.Customers.Update(c);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Customer.RedeemPoints", "Customer", customerId.ToString(), null, null,
            null, $"Points:{points}, NewBalance:{c.LoyaltyPoints}"), ct);

        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Customer {Id} redeemed {Points} points (SAR {Value})",
            customerId, points, (points / REDEEM_RATE) * REDEEM_VALUE);

        return MapToLoyaltyDto(c);
    }

    // ── Mappers ───────────────────────────────────────────────────────────────
    private static CustomerDto MapToDto(Customer c) =>
        new(c.CustomerId, c.FullName, c.FullNameAr, c.Phone, c.Email,
            c.LoyaltyPoints, c.TotalSpend);
    private static CustomerDto MapToListDto(Customer c) =>
    new(c.CustomerId,c.FullName,c.FullNameAr, c.Phone, c.Email,c.LoyaltyPoints, c.TotalSpend);
    private static CustomerLoyaltyDto MapToLoyaltyDto(Customer c) =>
        new(c.CustomerId, c.FullName, c.FullNameAr, c.Phone,
            c.LoyaltyPoints,
            Math.Floor((decimal)c.LoyaltyPoints / REDEEM_RATE) * REDEEM_VALUE,
            c.PointsExpiry,
            c.TotalSpend);

    private static void SetProp(object obj, string name, object? value) =>
        obj.GetType().GetProperty(name)?.SetValue(obj, value);
}

// ── Extended Product Service — GetVariantByIdAsync + GetAllVariantsAsync ──────
// Add these two methods to the existing ProductService class in ProductService.cs
// ─────────────────────────────────────────────────────────────────────────────

/*
INSTRUCTIONS: Add these two methods inside the ProductService class
in BTQMS.Application/Services/ProductService.cs
just before the "// ── Mappers" comment:
*/

/*
// ── GET VARIANT BY ID ─────────────────────────────────────────────────────
public async Task<VariantDetailDto> GetVariantByIdAsync(int variantId,
    bool includeCost, CancellationToken ct = default)
{
    var variant = await _uow.Variants.GetByIdAsync(variantId, ct)
        ?? throw new NotFoundException("ProductVariant", variantId);

    var stock = await _uow.Stock.GetAsync(variantId, 1, ct);
    var size  = variant.Size?.Label ?? "";
    return MapToVariantDto(variant, stock, size, includeCost);
}

// ── GET ALL VARIANTS (paged, flat list) ───────────────────────────────────
// Used by: POS product grid cache, variant list screen, stock dashboard
public async Task<PagedResult<VariantDetailDto>> GetAllVariantsAsync(
    int? categoryId, string? search, bool activeOnly,
    int page, int pageSize, bool includeCost,
    CancellationToken ct = default)
{
    // Get all products with variants
    var products = await _uow.Products.GetAllAsync(ct);

    if (activeOnly)
        products = products.Where(p => p.IsActive);
    if (categoryId.HasValue)
        products = products.Where(p => p.CategoryId == categoryId.Value);

    var allVariants = new List<VariantDetailDto>();

    foreach (var product in products)
    {
        var full = await _uow.Products.GetWithVariantsAsync(product.ProductId, ct);
        if (full == null) continue;

        foreach (var v in full.Variants.Where(v => !activeOnly || v.IsActive))
        {
            // Apply search filter
            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.ToLower();
                if (!full.Name.ToLower().Contains(s) &&
                    !v.Color.ToLower().Contains(s) &&
                    !v.Barcode.Contains(s) &&
                    !full.Brand.ToLower().Contains(s))
                    continue;
            }

            var stock = await _uow.Stock.GetAsync(v.VariantId, 1, ct);
            allVariants.Add(MapToVariantDto(v, stock, v.Size?.Label ?? "", includeCost));
        }
    }

    var total  = allVariants.Count;
    var paged  = allVariants
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .ToList();

    return new PagedResult<VariantDetailDto>(
        paged, total, page, pageSize,
        (int)Math.Ceiling((double)total / pageSize));
}
*/
