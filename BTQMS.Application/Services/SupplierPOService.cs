using BTQMS.Application.DTOs;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace BTQMS.Application.Services;

// ── Supplier Service ──────────────────────────────────────────────────────────
public interface ISupplierService
{
    Task<List<SupplierListDto>>   GetAllAsync(bool activeOnly = true, CancellationToken ct = default);
    Task<SupplierDetailDto>       GetByIdAsync(int supplierId, CancellationToken ct = default);
    Task<SupplierDetailDto>       CreateAsync(CreateSupplierRequest req, int userId, CancellationToken ct = default);
    Task<SupplierDetailDto>       UpdateAsync(int supplierId, UpdateSupplierRequest req, int userId, CancellationToken ct = default);
    Task                          DeactivateAsync(int supplierId, int userId, CancellationToken ct = default);
}

public class SupplierService : ISupplierService
{
    private readonly IUnitOfWork               _uow;
    private readonly ILogger<SupplierService>  _logger;

    public SupplierService(IUnitOfWork uow, ILogger<SupplierService> logger)
    {
        _uow    = uow;
        _logger = logger;
    }

    public async Task<List<SupplierListDto>> GetAllAsync(bool activeOnly = true,
        CancellationToken ct = default)
    {
        var suppliers = await _uow.Suppliers.GetAllAsync(ct);
        if (activeOnly) suppliers = suppliers.Where(s => s.IsActive);

        var dtos = new List<SupplierListDto>();
        foreach (var s in suppliers.OrderBy(s => s.Name))
        {
            var orders = await _uow.PurchaseOrders.CountBySupplierAsync(s.SupplierId, ct);
            dtos.Add(new SupplierListDto(
                s.SupplierId, s.Name, s.NameAr, s.ContactName,
                s.Phone, s.Email, s.PaymentTermsDays, s.IsActive, orders));
        }
        return dtos;
    }

    public async Task<SupplierDetailDto> GetByIdAsync(int supplierId,
        CancellationToken ct = default)
    {
        var s = await _uow.Suppliers.GetByIdAsync(supplierId, ct)
            ?? throw new NotFoundException("Supplier", supplierId);
        return MapToDetail(s);
    }

    public async Task<SupplierDetailDto> CreateAsync(CreateSupplierRequest req,
        int userId, CancellationToken ct = default)
    {
        var exists = await _uow.Suppliers.ExistsByNameAsync(req.Name, null, ct);
        if (exists)
            throw new BusinessRuleException(
                $"A supplier named '{req.Name}' already exists.", "DUPLICATE_SUPPLIER");

        var supplier = Supplier.Create(req.Name, req.ContactName, req.Phone, req.Email);
        // Set additional fields via reflection workaround — use factory pattern in production
        var s = new Supplier();
        SetProp(s, "Name",             req.Name);
        SetProp(s, "NameAr",           req.NameAr ?? "");
        SetProp(s, "ContactName",      req.ContactName);
        SetProp(s, "Phone",            req.Phone);
        SetProp(s, "Email",            req.Email);
        SetProp(s, "Address",          req.Address);
        SetProp(s, "PaymentTermsDays", req.PaymentTermsDays);
        SetProp(s, "Notes",            req.Notes);
        SetProp(s, "IsActive",         true);

        await _uow.Suppliers.AddAsync(s, ct);
        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Supplier.Create", "Supplier", null, userId, null, null, $"Name: {req.Name}"), ct);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation("Supplier {Name} created by {UserId}", req.Name, userId);
        return MapToDetail(s);
    }

    public async Task<SupplierDetailDto> UpdateAsync(int supplierId,
        UpdateSupplierRequest req, int userId, CancellationToken ct = default)
    {
        var s = await _uow.Suppliers.GetByIdAsync(supplierId, ct)
            ?? throw new NotFoundException("Supplier", supplierId);

        var exists = await _uow.Suppliers.ExistsByNameAsync(req.Name, supplierId, ct);
        if (exists)
            throw new BusinessRuleException(
                $"Another supplier named '{req.Name}' already exists.", "DUPLICATE_SUPPLIER");

        SetProp(s, "Name",             req.Name);
        SetProp(s, "NameAr",           req.NameAr ?? "");
        SetProp(s, "ContactName",      req.ContactName);
        SetProp(s, "Phone",            req.Phone);
        SetProp(s, "Email",            req.Email);
        SetProp(s, "Address",          req.Address);
        SetProp(s, "PaymentTermsDays", req.PaymentTermsDays);
        SetProp(s, "Notes",            req.Notes);
        SetProp(s, "IsActive",         req.IsActive);

        _uow.Suppliers.Update(s);
        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Supplier.Update", "Supplier", supplierId.ToString(), userId), ct);
        await _uow.SaveChangesAsync(ct);
        return MapToDetail(s);
    }

    public async Task DeactivateAsync(int supplierId, int userId, CancellationToken ct = default)
    {
        var s = await _uow.Suppliers.GetByIdAsync(supplierId, ct)
            ?? throw new NotFoundException("Supplier", supplierId);
        SetProp(s, "IsActive", false);
        _uow.Suppliers.Update(s);
        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "Supplier.Deactivate", "Supplier", supplierId.ToString(), userId), ct);
        await _uow.SaveChangesAsync(ct);
    }

    private static SupplierDetailDto MapToDetail(Supplier s) =>
        new(s.SupplierId, s.Name, s.NameAr, s.ContactName,
            s.Phone, s.Email, s.Address,
            s.PaymentTermsDays, s.Notes, s.IsActive, s.CreatedAt);

    private static void SetProp(object obj, string name, object? value) =>
        obj.GetType().GetProperty(name)?.SetValue(obj, value);
}

// ── Purchase Order Service ────────────────────────────────────────────────────
public interface IPurchaseOrderService
{
    Task<List<POListDto>>  GetAllAsync(string? status, int? supplierId, CancellationToken ct = default);
    Task<PODetailDto>      GetByIdAsync(int poId, CancellationToken ct = default);
    Task<PODetailDto>      CreateAsync(CreatePORequest req, int userId, CancellationToken ct = default);
    Task<PODetailDto>      UpdateAsync(int poId, UpdatePORequest req, int userId, CancellationToken ct = default);
    Task<PODetailDto>      SubmitAsync(int poId, int userId, CancellationToken ct = default);
    Task                   CancelAsync(int poId, string reason, int userId, CancellationToken ct = default);
}

public class PurchaseOrderService : IPurchaseOrderService
{
    private readonly IUnitOfWork                    _uow;
    private readonly ILogger<PurchaseOrderService>  _logger;

    public PurchaseOrderService(IUnitOfWork uow, ILogger<PurchaseOrderService> logger)
    {
        _uow    = uow;
        _logger = logger;
    }

    public async Task<List<POListDto>> GetAllAsync(string? status, int? supplierId,
        CancellationToken ct = default)
    {
        var orders = await _uow.PurchaseOrders.GetAllWithSupplierAsync(ct);

        if (!string.IsNullOrWhiteSpace(status))
            orders = orders.Where(p => p.Status.ToString() == status);
        if (supplierId.HasValue)
            orders = orders.Where(p => p.SupplierId == supplierId.Value);

        return orders.OrderByDescending(p => p.CreatedAt)
            .Select(p => new POListDto(
                p.POId, p.PONumber, p.SupplierId,
                p.Supplier?.Name ?? "",
                p.Status.ToString(),
                p.Lines.Count,
                p.Lines.Sum(l => l.OrderedQty * l.UnitCost),
                p.ExpectedDate,
                p.CreatedAt))
            .ToList();
    }

    public async Task<PODetailDto> GetByIdAsync(int poId, CancellationToken ct = default)
    {
        var po = await _uow.PurchaseOrders.GetWithLinesAsync(poId, ct)
            ?? throw new NotFoundException("PurchaseOrder", poId);
        return await MapToDetailAsync(po, ct);
    }

    public async Task<PODetailDto> CreateAsync(CreatePORequest req,
        int userId, CancellationToken ct = default)
    {
        // Validate supplier exists
        var supplier = await _uow.Suppliers.GetByIdAsync(req.SupplierId, ct)
            ?? throw new NotFoundException("Supplier", req.SupplierId);

        if (!supplier.IsActive)
            throw new BusinessRuleException(
                "Cannot create a PO for an inactive supplier.", "SUPPLIER_INACTIVE");

        // Validate all variants exist
        foreach (var line in req.Lines)
        {
            var variant = await _uow.Variants.GetByIdAsync(line.VariantId, ct)
                ?? throw new NotFoundException("ProductVariant", line.VariantId);
        }

        // Check for duplicate variants in lines
        var duplicates = req.Lines.GroupBy(l => l.VariantId)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicates.Any())
            throw new BusinessRuleException(
                $"Duplicate variants in PO lines: {string.Join(", ", duplicates)}",
                "DUPLICATE_PO_LINE");

        var poNumber = await _uow.PurchaseOrders.GeneratePONumberAsync(ct);
        var po = PurchaseOrder.Create(poNumber, req.SupplierId, req.BranchId, userId);

        foreach (var lineReq in req.Lines)
            po.AddLine(POLine.Create(0, lineReq.VariantId, lineReq.OrderedQty, lineReq.UnitCost));

        await _uow.PurchaseOrders.AddAsync(po, ct);
        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "PO.Create", "PurchaseOrder", poNumber, userId, null, null,
            $"Supplier:{req.SupplierId}, Lines:{req.Lines.Count}"), ct);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation("PO {Number} created by {UserId}", poNumber, userId);
        return await MapToDetailAsync(po, ct);
    }

    public async Task<PODetailDto> UpdateAsync(int poId, UpdatePORequest req,
        int userId, CancellationToken ct = default)
    {
        var po = await _uow.PurchaseOrders.GetWithLinesAsync(poId, ct)
            ?? throw new NotFoundException("PurchaseOrder", poId);

        if (po.Status != BTQMS.Domain.Enums.POStatus.Draft)
            throw new BusinessRuleException(
                "Only Draft purchase orders can be edited.", "PO_INVALID_STATUS");

        // Update notes/date via reflection (domain entity doesn't expose setters)
        SetProp(po, "Notes",        req.Notes);
        SetProp(po, "ExpectedDate", req.ExpectedDate);
        SetProp(po, "UpdatedAt",    DateTime.UtcNow);

        _uow.PurchaseOrders.Update(po);
        await _uow.SaveChangesAsync(ct);
        return await MapToDetailAsync(po, ct);
    }

    public async Task<PODetailDto> SubmitAsync(int poId, int userId,
        CancellationToken ct = default)
    {
        var po = await _uow.PurchaseOrders.GetWithLinesAsync(poId, ct)
            ?? throw new NotFoundException("PurchaseOrder", poId);

        po.Submit();
        _uow.PurchaseOrders.Update(po);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "PO.Submit", "PurchaseOrder", po.PONumber, userId), ct);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation("PO {Number} submitted by {UserId}", po.PONumber, userId);
        return await MapToDetailAsync(po, ct);
    }

    public async Task CancelAsync(int poId, string reason, int userId,
        CancellationToken ct = default)
    {
        var po = await _uow.PurchaseOrders.GetWithLinesAsync(poId, ct)
            ?? throw new NotFoundException("PurchaseOrder", poId);

        po.Cancel(reason);
        _uow.PurchaseOrders.Update(po);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "PO.Cancel", "PurchaseOrder", po.PONumber, userId, null, null,
            $"Reason: {reason}"), ct);
        await _uow.SaveChangesAsync(ct);
    }

    private async Task<PODetailDto> MapToDetailAsync(PurchaseOrder po,
        CancellationToken ct)
    {
        var lineDtos = new List<POLineDto>();
        foreach (var l in po.Lines)
        {
            var variant = await _uow.Variants.GetByIdAsync(l.VariantId, ct);
            lineDtos.Add(new POLineDto(
                l.POLineId, l.VariantId,
                variant?.Product?.Name ?? "",
                variant?.Color ?? "",
                variant?.Size?.Label ?? "",
                variant?.Barcode ?? "",
                l.OrderedQty,
                l.ReceivedQty,
                l.OrderedQty - l.ReceivedQty,
                l.UnitCost,
                l.OrderedQty * l.UnitCost));
        }

        return new PODetailDto(
            po.POId, po.PONumber, po.SupplierId,
            po.Supplier?.Name ?? "",
            po.BranchId, po.Status.ToString(),
            po.Notes, po.ExpectedDate,
            po.SubmittedAt, po.CreatedAt, lineDtos);
    }

    private static void SetProp(object obj, string name, object? value) =>
        obj.GetType().GetProperty(name)?.SetValue(obj, value);
}
