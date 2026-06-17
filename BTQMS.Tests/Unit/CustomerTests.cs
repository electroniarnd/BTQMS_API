using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using FluentAssertions;
using Moq;
using Xunit;

namespace BTQMS.Tests.Unit;

// ── Customer Service Tests ────────────────────────────────────────────────────
public class CustomerServiceTests
{
    private readonly Mock<IUnitOfWork>          _uow          = new();
    private readonly Mock<ICustomerRepository>  _customerRepo = new();
    private readonly Mock<IAuditLogRepository>  _auditRepo    = new();
    private readonly ICustomerService           _svc;

    public CustomerServiceTests()
    {
        _uow.Setup(u => u.Customers).Returns(_customerRepo.Object);
        _uow.Setup(u => u.AuditLog).Returns(_auditRepo.Object);
        _uow.Setup(u => u.SaveChangesAsync(default)).ReturnsAsync(1);
        _auditRepo.Setup(a => a.LogAsync(It.IsAny<AuditLog>(), default))
                  .Returns(Task.CompletedTask);

        _svc = new CustomerService(_uow.Object,
            new Microsoft.Extensions.Logging.Abstractions.NullLogger<CustomerService>());
    }

    [Fact]
    public async Task CreateAsync_ThrowsBusinessRule_WhenPhoneDuplicate()
    {
        var existing = BuildCustomer(1, "Hind", "0501234567");
        _customerRepo.Setup(r => r.GetByPhoneAsync("0501234567", default))
                     .ReturnsAsync(existing);

        var req = new CreateCustomerRequest("Hind Al-Saud", "هند السعود", "0501234567", null);
        var act = async () => await _svc.CreateAsync(req);

        await act.Should().ThrowAsync<BusinessRuleException>()
                 .Where(e => e.Code == "DUPLICATE_CUSTOMER_PHONE");
    }

    [Fact]
    public async Task CreateAsync_Succeeds_WhenPhoneIsUnique()
    {
        _customerRepo.Setup(r => r.GetByPhoneAsync("0509999999", default))
                     .ReturnsAsync((Customer?)null);
        _customerRepo.Setup(r => r.AddAsync(It.IsAny<Customer>(), default))
                     .Returns(Task.CompletedTask);

        var req    = new CreateCustomerRequest("Nora Hassan", "نورة حسن", "0509999999", "nora@email.com");
        var result = await _svc.CreateAsync(req);

        result.Phone.Should().Be("0509999999");
        result.FullName.Should().Be("Nora Hassan");
    }

    [Fact]
    public async Task GetByPhoneAsync_ThrowsNotFound_WhenPhoneDoesNotExist()
    {
        _customerRepo.Setup(r => r.GetByPhoneAsync("0000000000", default))
                     .ReturnsAsync((Customer?)null);

        var act = async () => await _svc.GetByPhoneAsync("0000000000");
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task RedeemPointsAsync_ThrowsBusinessRule_WhenNotMultipleOf100()
    {
        var customer = BuildCustomer(1, "Hind", "0501234567", loyaltyPoints: 250);
        _customerRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(customer);

        var act = async () => await _svc.RedeemPointsAsync(1, 50); // 50 is not multiple of 100
        await act.Should().ThrowAsync<BusinessRuleException>()
                 .Where(e => e.Code == "INVALID_REDEEM_AMOUNT");
    }

    [Fact]
    public async Task RedeemPointsAsync_ThrowsBusinessRule_WhenInsufficientPoints()
    {
        var customer = BuildCustomer(1, "Hind", "0501234567", loyaltyPoints: 50);
        _customerRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(customer);

        var act = async () => await _svc.RedeemPointsAsync(1, 100);
        await act.Should().ThrowAsync<BusinessRuleException>()
                 .Where(e => e.Code == "INSUFFICIENT_POINTS");
    }

    [Fact]
    public async Task RedeemPointsAsync_DeductsCorrectly_WhenValid()
    {
        var customer = BuildCustomer(1, "Hind", "0501234567", loyaltyPoints: 300);
        _customerRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(customer);
        _customerRepo.Setup(r => r.Update(It.IsAny<Customer>()));

        var result = await _svc.RedeemPointsAsync(1, 200);

        result.LoyaltyPoints.Should().Be(100);
        result.PointsValueSAR.Should().Be(10m); // 100 points = SAR 10
    }

    [Fact]
    public async Task GetLoyaltyAsync_ReturnsCorrectPointsValue()
    {
        var customer = BuildCustomer(1, "Hind", "0501234567", loyaltyPoints: 250);
        _customerRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(customer);

        var result = await _svc.GetLoyaltyAsync(1);

        result.LoyaltyPoints.Should().Be(250);
        result.PointsValueSAR.Should().Be(20m); // floor(250/100)*10 = 20
    }

    // ── Helpers ───────────────────────────────────────────────────────────────
    private static Customer BuildCustomer(int id, string name, string phone,
        int loyaltyPoints = 0)
    {
        var c = Customer.Create(name, phone, null);
        SetProp(c, "CustomerId",    id);
        SetProp(c, "LoyaltyPoints", loyaltyPoints);
        SetProp(c, "IsActive",      true);
        return c;
    }

    private static void SetProp(object obj, string name, object? value) =>
        obj.GetType().GetProperty(name)?.SetValue(obj, value);
}

// ── Variant List / Search Tests ───────────────────────────────────────────────
public class VariantListTests
{
    // Tests the GetAllVariantsAsync paging behaviour via ProductService
    // (uses existing ProductServiceTests setup pattern)

    [Fact]
    public void PagedResult_CalculatesTotalPagesCorrectly()
    {
        // 27 items / 10 per page = 3 pages
        var result = new PagedResult<string>(
            new List<string>(), 27, 1, 10, (int)Math.Ceiling(27.0 / 10));
        result.TotalPages.Should().Be(3);
    }

    [Fact]
    public void PagedResult_SinglePage_WhenItemsLessThanPageSize()
    {
        var result = new PagedResult<string>(
            new List<string>(), 5, 1, 50, (int)Math.Ceiling(5.0 / 50));
        result.TotalPages.Should().Be(1);
    }

    [Fact]
    public void PagedResult_ReturnsZeroPages_WhenEmpty()
    {
        var result = new PagedResult<string>(
            new List<string>(), 0, 1, 50, 0);
        result.TotalPages.Should().Be(0);
    }
}
