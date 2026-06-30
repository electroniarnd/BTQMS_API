using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Enums;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using FluentAssertions;
using Moq;
using Xunit;

namespace BTQMS.Tests.Unit;

public class PurchaseOrderDomainTests
{
    [Fact]
    public void Submit_TransitionsDraftToSubmitted()
    {
        var po = PurchaseOrder.Create("PO-2026-001", 1, 1, 1);
        po.AddLine(POLine.Create(0, 1, 10, 55.00m));
        po.Status.Should().Be(POStatus.Draft);
        po.Submit();
        po.Status.Should().Be(POStatus.Submitted);
        po.SubmittedAt.Should().NotBeNull();
    }

    [Fact]
    public void Submit_ThrowsWhenNoLines()
    {
        var po  = PurchaseOrder.Create("PO-2026-001", 1, 1, 1);
        var act = () => po.Submit();
        act.Should().Throw<BusinessRuleException>().Where(e => e.Code == "PO_NO_LINES");
    }

    [Fact]
    public void Submit_ThrowsWhenAlreadySubmitted()
    {
        var po = PurchaseOrder.Create("PO-2026-001", 1, 1, 1);
        po.AddLine(POLine.Create(0, 1, 10, 55.00m));
        po.Submit();
        var act = () => po.Submit();
        act.Should().Throw<BusinessRuleException>().Where(e => e.Code == "PO_INVALID_STATUS");
    }

    [Fact]
    public void Cancel_ThrowsWhenFullyReceived()
    {
        var po = PurchaseOrder.Create("PO-2026-001", 1, 1, 1);
        po.AddLine(POLine.Create(0, 1, 10, 55.00m));
        po.Submit();
        SetProp(po, "Status", POStatus.FullyReceived);
        var act = () => po.Cancel("Test");
        act.Should().Throw<BusinessRuleException>().Where(e => e.Code == "PO_CANNOT_CANCEL");
    }

    [Fact]
    public void UpdateReceiveStatus_SetsPartiallyReceived()
    {
        var po   = PurchaseOrder.Create("PO-2026-001", 1, 1, 1);
        var line = POLine.Create(0, 1, 10, 55.00m);
        po.AddLine(line);
        po.Submit();
        line.UpdateReceived(5);
        po.UpdateReceiveStatus();
        po.Status.Should().Be(POStatus.PartiallyReceived);
    }

    [Fact]
    public void UpdateReceiveStatus_SetsFullyReceived()
    {
        var po   = PurchaseOrder.Create("PO-2026-001", 1, 1, 1);
        var line = POLine.Create(0, 1, 10, 55.00m);
        po.AddLine(line);
        po.Submit();
        line.UpdateReceived(10);
        po.UpdateReceiveStatus();
        po.Status.Should().Be(POStatus.FullyReceived);
    }

    [Fact]
    public void POLine_TotalValue_Correct()
    {
        var line = POLine.Create(0, 1, 8, 75.00m);
        (line.OrderedQty * line.UnitCost).Should().Be(600.00m);
    }

    private static void SetProp(object obj, string name, object value) =>
        obj.GetType().GetProperty(name)!.SetValue(obj, value);
}

public class GRNDomainTests
{
    [Fact]
    public void Confirm_SetsStatusConfirmed()
    {
        var grn = GRN.Create("GRN-20260523-001", 1, 1);
        grn.AddLine(GRNLine.Create(0, 1, 10, 55.00m));
        grn.Confirm(1);
        grn.Status.Should().Be(GRNStatus.Confirmed);
        grn.ConfirmedBy.Should().Be(1);
        grn.ConfirmedAt.Should().NotBeNull();
    }

    [Fact]
    public void Confirm_ThrowsWhenAlreadyConfirmed()
    {
        var grn = GRN.Create("GRN-20260523-001", 1, 1);
        grn.AddLine(GRNLine.Create(0, 1, 10, 55.00m));
        grn.Confirm(1);
        var act = () => grn.Confirm(1);
        act.Should().Throw<BusinessRuleException>().Where(e => e.Code == "GRN_ALREADY_CONFIRMED");
    }

    [Fact]
    public void Confirm_ThrowsWhenCancelled()
    {
        var grn = GRN.Create("GRN-20260523-001", 1, 1);
        grn.AddLine(GRNLine.Create(0, 1, 10, 55.00m));
        grn.GetType().GetProperty("Status")!.SetValue(grn, GRNStatus.Cancelled);
        var act = () => grn.Confirm(1);
        act.Should().Throw<BusinessRuleException>().Where(e => e.Code == "GRN_CANCELLED");
    }

    [Fact]
    public void GRNLine_IsDiscrepancy_WhenFlagged()
    {
        var line = GRNLine.Create(0, 1, 6, 55.00m, isDiscrepancy: true);
        line.IsDiscrepancy.Should().BeTrue();
    }

    [Fact]
    public void GRNLine_LineValue_Correct()
    {
        var line = GRNLine.Create(0, 1, 8, 75.00m);
        (line.ReceivedQty * line.UnitCost).Should().Be(600.00m);
    }
}

public class GRNServiceTests
{
    private readonly Mock<IUnitOfWork>               _uow         = new();
    private readonly Mock<IPurchaseOrderRepository>  _poRepo      = new();
    private readonly Mock<IGRNRepository>            _grnRepo     = new();
    private readonly Mock<IProductVariantRepository> _variantRepo = new();
    private readonly Mock<IStockRepository>          _stockRepo   = new();
    private readonly Mock<IAuditLogRepository>       _auditRepo   = new();
    private readonly IGRNService                     _svc;

    public GRNServiceTests()
    {
        _uow.Setup(u => u.PurchaseOrders).Returns(_poRepo.Object);
        _uow.Setup(u => u.GRNs).Returns(_grnRepo.Object);
        _uow.Setup(u => u.Variants).Returns(_variantRepo.Object);
        _uow.Setup(u => u.Stock).Returns(_stockRepo.Object);
        _uow.Setup(u => u.AuditLog).Returns(_auditRepo.Object);
        _uow.Setup(u => u.SaveChangesAsync(default)).ReturnsAsync(1);
        _uow.Setup(u => u.BeginTransactionAsync()).Returns(Task.CompletedTask);
        _uow.Setup(u => u.CommitAsync()).Returns(Task.CompletedTask);
        _uow.Setup(u => u.RollbackAsync()).Returns(Task.CompletedTask);
        _auditRepo.Setup(a => a.LogAsync(It.IsAny<AuditLog>(), default)).Returns(Task.CompletedTask);
        _grnRepo.Setup(r => r.GenerateGRNNumberAsync(default)).ReturnsAsync("GRN-20260523-001");
        _svc = new GRNService(_uow.Object,
            new Microsoft.Extensions.Logging.Abstractions.NullLogger<GRNService>());
    }

    [Fact]
    public async Task CreateAsync_ThrowsNotFound_WhenPODoesNotExist()
    {
        _poRepo.Setup(r => r.GetWithLinesAsync(99, default)).ReturnsAsync((PurchaseOrder?)null);
        var req = new CreateGRNRequest(99, 1, null, new List<GRNLineRequest> { new(1, 5, 55m) });
        var act = async () => await _svc.CreateAsync(req, 1);
        await act.Should().ThrowAsync<NotFoundException>().WithMessage("*PurchaseOrder*");
    }

    [Fact]
    public async Task CreateAsync_ThrowsBusinessRule_WhenPOIsDraft()
    {
        var po = BuildPO(POStatus.Draft);
        _poRepo.Setup(r => r.GetWithLinesAsync(1, default)).ReturnsAsync(po);
        var req = new CreateGRNRequest(1, 1, null, new List<GRNLineRequest> { new(1, 5, 55m) });
        var act = async () => await _svc.CreateAsync(req, 1);
        await act.Should().ThrowAsync<BusinessRuleException>().Where(e => e.Code == "PO_NOT_SUBMITTED");
    }

    [Fact]
    public async Task CreateAsync_ThrowsNotFound_WhenVariantDoesNotExist()
    {
        var po = BuildPO(POStatus.Submitted);
        _poRepo.Setup(r => r.GetWithLinesAsync(1, default)).ReturnsAsync(po);
        _variantRepo.Setup(r => r.GetByIdAsync(99, default)).ReturnsAsync((ProductVariant?)null);
        var req = new CreateGRNRequest(1, 1, null, new List<GRNLineRequest> { new(99, 5, 55m) });
        var act = async () => await _svc.CreateAsync(req, 1);
        await act.Should().ThrowAsync<NotFoundException>().WithMessage("*ProductVariant*");
    }

    [Fact]
    public async Task CreateAsync_ThrowsBusinessRule_WhenDuplicateVariants()
    {
        var po = BuildPO(POStatus.Submitted);
        _poRepo.Setup(r => r.GetWithLinesAsync(1, default)).ReturnsAsync(po);
        var variant = BuildVariant(1);
        _variantRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(variant);
        var req = new CreateGRNRequest(1, 1, null,
            new List<GRNLineRequest> { new(1, 5, 55m), new(1, 3, 55m) });
        var act = async () => await _svc.CreateAsync(req, 1);
        await act.Should().ThrowAsync<BusinessRuleException>().Where(e => e.Code == "DUPLICATE_GRN_LINE");
    }

    [Fact]
    public async Task GetLabelsAsync_ThrowsBusinessRule_WhenNotConfirmed()
    {
        var grn = GRN.Create("GRN-001", 1, 1);
        grn.AddLine(GRNLine.Create(0, 1, 5, 55m));
        _grnRepo.Setup(r => r.GetWithLinesAsync(1, default)).ReturnsAsync(grn);
        var act = async () => await _svc.GetLabelsAsync(1);
        await act.Should().ThrowAsync<BusinessRuleException>().Where(e => e.Code == "GRN_NOT_CONFIRMED");
    }

    private static PurchaseOrder BuildPO(POStatus status)
    {
        var po = PurchaseOrder.Create("PO-2026-001", 1, 1, 1);
        po.AddLine(POLine.Create(0, 1, 10, 55m));
        if (status != POStatus.Draft)
            po.GetType().GetProperty("Status")!.SetValue(po, status);
        return po;
    }

    private static ProductVariant BuildVariant(int id)
    {
        var v = ProductVariant.Create(1, "Rose", "", null, 1,"", "2001234567890", 55m, 120m, null, 3, 1);
        v.GetType().GetProperty("VariantId")!.SetValue(v, id);
        v.GetType().GetProperty("IsActive")!.SetValue(v, true);
        return v;
    }
}

public class SupplierValidatorTests
{
    private readonly CreateSupplierValidator _validator = new();

    [Fact]
    public async Task Fails_WhenNameEmpty()
    {
        var result = await _validator.ValidateAsync(new CreateSupplierRequest("", "", null, null, null, null, 30, null));
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Name");
    }

    [Fact]
    public async Task Fails_WhenEmailInvalid()
    {
        var result = await _validator.ValidateAsync(new CreateSupplierRequest("Al Nour", "", null, null, "notanemail", null, 30, null));
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Email");
    }

    [Fact]
    public async Task Fails_WhenPaymentTermsNegative()
    {
        var result = await _validator.ValidateAsync(new CreateSupplierRequest("Al Nour", "", null, null, null, null, -1, null));
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "PaymentTermsDays");
    }

    [Fact]
    public async Task Passes_WhenValid()
    {
        var result = await _validator.ValidateAsync(new CreateSupplierRequest("Al Nour Fashion", "النور", "Sara", "+966501234567", "sara@alnour.sa", "Riyadh", 30, null));
        result.IsValid.Should().BeTrue();
    }
}

public class POValidatorTests
{
    private readonly CreatePOValidator _validator = new();

    [Fact]
    public async Task Fails_WhenNoLines()
    {
        var result = await _validator.ValidateAsync(new CreatePORequest(1, 1, null, null, new List<CreatePOLineRequest>()));
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Lines");
    }

    [Fact]
    public async Task Fails_WhenLineQtyIsZero()
    {
        var result = await _validator.ValidateAsync(new CreatePORequest(1, 1, null, null,
            new List<CreatePOLineRequest> { new(1, 0, 55m) }));
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Fails_WhenSupplierIdIsZero()
    {
        var result = await _validator.ValidateAsync(new CreatePORequest(0, 1, null, null,
            new List<CreatePOLineRequest> { new(1, 10, 55m) }));
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "SupplierId");
    }

    [Fact]
    public async Task Passes_WhenValid()
    {
        var result = await _validator.ValidateAsync(new CreatePORequest(1, 1, "Eid order",
            new DateOnly(2026, 6, 1),
            new List<CreatePOLineRequest> { new(1, 10, 55.00m), new(2, 5, 80.00m) }));
        result.IsValid.Should().BeTrue();
    }
}

public class WeightedAvgCostTests
{
    [Theory]
    [InlineData(10, 50.00, 5,  80.00, 60.00)]
    [InlineData(0,  0.00,  10, 75.00, 75.00)]
    [InlineData(20, 60.00, 10, 60.00, 60.00)]
    [InlineData(5,  100.00,5,  50.00, 75.00)]
    public void WeightedAvg_ReturnsCorrect(int existQty, decimal existCost,
        int newQty, decimal newCost, decimal expected)
    {
        CostService.WeightedAvg(existQty, existCost, newQty, newCost).Should().Be(expected);
    }

    [Fact]
    public void WeightedAvg_HandlesZeroTotalQty()
    {
        CostService.WeightedAvg(0, 0m, 0, 75m).Should().Be(75m);
    }
}
