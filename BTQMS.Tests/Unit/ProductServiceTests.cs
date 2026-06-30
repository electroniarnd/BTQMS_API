using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using FluentAssertions;
using Moq;
using Xunit;

namespace BTQMS.Tests.Unit;

// ── Barcode Service Tests ─────────────────────────────────────────────────────
public class BarcodeServiceTests
{
    private readonly Mock<IProductVariantRepository> _variantRepo = new();
    private readonly BarcodeService                  _svc;

    public BarcodeServiceTests()
    {
        _svc = new BarcodeService(_variantRepo.Object);
    }

    [Fact]
    public async Task GenerateAsync_ReturnsValidEan13()
    {
        _variantRepo.Setup(r => r.BarcodeExistsAsync(It.IsAny<string>(), null, default))
                    .ReturnsAsync(false);

        var barcode = await _svc.GenerateAsync();

        barcode.Should().HaveLength(13);
        barcode.Should().StartWith("200");
        barcode.All(char.IsDigit).Should().BeTrue();
        _svc.IsValidEan13(barcode).Should().BeTrue();
    }

    [Fact]
    public async Task GenerateAsync_RetriesOnDuplicate()
    {
        var callCount = 0;
        _variantRepo.Setup(r => r.BarcodeExistsAsync(It.IsAny<string>(), null, default))
                    .ReturnsAsync(() => ++callCount < 3); // fail first 2, succeed on 3rd

        var barcode = await _svc.GenerateAsync();
        barcode.Should().NotBeNullOrEmpty();
        callCount.Should().Be(3);
    }

    [Theory]
    [InlineData("4006381333931", true)]   // valid Nivea EAN-13
    [InlineData("2001234567890", false)]  // invalid check digit
    [InlineData("123456789012",  false)]  // only 12 digits
    [InlineData("40063813339AB", false)]  // non-numeric
    [InlineData("",              false)]  // empty
    public void IsValidEan13_ValidatesCorrectly(string barcode, bool expected)
    {
        _svc.IsValidEan13(barcode).Should().Be(expected);
    }

    [Theory]
    [InlineData("400638133393", 1)]  // Nivea EAN-13 base 12 → check digit 1
    [InlineData("200100000000", 5)]  // internal prefix test → check digit 5
    public void CalculateCheckDigit_ReturnsCorrectDigit(string base12, int expected)
    {
        _svc.CalculateCheckDigit(base12).Should().Be(expected);
    }

    [Fact]
    public void CalculateCheckDigit_ThrowsOnWrongLength()
    {
        var act = () => _svc.CalculateCheckDigit("12345");
        act.Should().Throw<ArgumentException>();
    }
}

// ── Product Service Tests ─────────────────────────────────────────────────────
public class ProductServiceTests
{
    private readonly Mock<IUnitOfWork>      _uow         = new();
    private readonly Mock<IBarcodeService>  _barcodeSvc  = new();
    private readonly Mock<IProductRepository> _productRepo = new();
    private readonly Mock<IProductVariantRepository> _variantRepo = new();
    private readonly Mock<IStockRepository> _stockRepo   = new();
    private readonly Mock<IAuditLogRepository> _auditRepo = new();
    private readonly ProductService         _svc;

    public ProductServiceTests()
    {
        _uow.Setup(u => u.Products).Returns(_productRepo.Object);
        _uow.Setup(u => u.Variants).Returns(_variantRepo.Object);
        _uow.Setup(u => u.Stock).Returns(_stockRepo.Object);
        _uow.Setup(u => u.AuditLog).Returns(_auditRepo.Object);
        _uow.Setup(u => u.SaveChangesAsync(default)).ReturnsAsync(1);
        _auditRepo.Setup(a => a.LogAsync(It.IsAny<AuditLog>(), default)).Returns(Task.CompletedTask);

        _svc = new ProductService(_uow.Object, _barcodeSvc.Object,
            new Microsoft.Extensions.Logging.Abstractions.NullLogger<ProductService>());
    }

    [Fact]
    public async Task GetByBarcodeAsync_ThrowsNotFound_WhenBarcodeDoesNotExist()
    {
        _variantRepo.Setup(r => r.GetByBarcodeAsync("9999999999999", default))
                    .ReturnsAsync((ProductVariant?)null);

        var act = async () => await _svc.GetByBarcodeAsync("9999999999999", 1);
        await act.Should().ThrowAsync<NotFoundException>()
                 .WithMessage("*ProductVariant*");
    }

    [Fact]
    public async Task CreateAsync_ThrowsBusinessRule_WhenCategoryNotFound()
    {
        _productRepo.Setup(r => r.GetCategoriesAsync(default))
                    .ReturnsAsync(new List<Category>());

        var req = new BTQMS.Application.DTOs.CreateProductRequest(
            "Test Dress", "", 99, "","","Brand", null, null, null, null);

        var act = async () => await _svc.CreateAsync(req, 1);
        await act.Should().ThrowAsync<NotFoundException>()
                 .WithMessage("*Category*");
    }

    [Fact]
    public async Task CreateAsync_ThrowsBusinessRule_WhenNameDuplicate()
    {
        _productRepo.Setup(r => r.GetCategoriesAsync(default))
                    .ReturnsAsync(new List<Category> {
                        BuildCategory(1, "Casual")
                    });
        _productRepo.Setup(r => r.ExistsByNameAsync("Evening Gown", null, default))
                    .ReturnsAsync(true);

        var req = new BTQMS.Application.DTOs.CreateProductRequest(
            "Evening Gown", "", 1, "","","Brand", null, null, null, null);

        var act = async () => await _svc.CreateAsync(req, 1);
        await act.Should().ThrowAsync<BusinessRuleException>()
                 .Where(e => e.Code == "DUPLICATE_PRODUCT_NAME");
    }

    [Fact]
    public async Task CreateVariantAsync_UsesSuppliedBarcode_WhenValid()
    {
        var product  = BuildProduct(1, "Floral Midi");
        var barcode  = "4006381333931";  // valid EAN-13

        _productRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(product);
        _barcodeSvc.Setup(b => b.IsValidEan13(barcode)).Returns(true);
        _variantRepo.Setup(r => r.BarcodeExistsAsync(barcode, null, default)).ReturnsAsync(false);
        _variantRepo.Setup(r => r.AddAsync(It.IsAny<ProductVariant>(), default)).Returns(Task.CompletedTask);
        _stockRepo.Setup(s => s.AddAsync(It.IsAny<StockLevel>(), default)).Returns(Task.CompletedTask);

        var req = new BTQMS.Application.DTOs.CreateVariantRequest(
            1, "Rose", "وردي", "#E91E8C", 3, "",barcode, 55m, 120m, null, 3);

        var result = await _svc.CreateVariantAsync(req, 1);
        result.Barcode.Should().Be(barcode);
    }

    [Fact]
    public async Task CreateVariantAsync_AutoGeneratesBarcode_WhenNoneSupplied()
    {
        var product   = BuildProduct(1, "Floral Midi");
        var generated = "2001234567897";

        _productRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(product);
        _barcodeSvc.Setup(b => b.GenerateAsync(default)).ReturnsAsync(generated);
        _variantRepo.Setup(r => r.AddAsync(It.IsAny<ProductVariant>(), default)).Returns(Task.CompletedTask);
        _stockRepo.Setup(s => s.AddAsync(It.IsAny<StockLevel>(), default)).Returns(Task.CompletedTask);

        var req = new BTQMS.Application.DTOs.CreateVariantRequest(
            1, "Rose", "وردي", null, 3, "",null, 55m, 120m, null, 3); // barcode = null

        var result = await _svc.CreateVariantAsync(req, 1);
        result.Barcode.Should().Be(generated);
        _barcodeSvc.Verify(b => b.GenerateAsync(default), Times.Once);
    }

    [Fact]
    public async Task CreateVariantAsync_ThrowsBusinessRule_WhenBarcodeInvalid()
    {
        var product = BuildProduct(1, "Test");
        _productRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(product);
        _barcodeSvc.Setup(b => b.IsValidEan13("INVALID")).Returns(false);

        var req = new BTQMS.Application.DTOs.CreateVariantRequest(
            1, "Rose", "", null, 3, "","INVALID", 55m, 120m, null, 3);

        var act = async () => await _svc.CreateVariantAsync(req, 1);
        await act.Should().ThrowAsync<BusinessRuleException>()
                 .Where(e => e.Code == "INVALID_BARCODE");
    }

    [Fact]
    public async Task CreateVariantAsync_ThrowsBusinessRule_WhenBarcodeDuplicate()
    {
        var product = BuildProduct(1, "Test");
        _productRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(product);
        _barcodeSvc.Setup(b => b.IsValidEan13("4006381333931")).Returns(true);
        _variantRepo.Setup(r => r.BarcodeExistsAsync("4006381333931", null, default))
                    .ReturnsAsync(true);

        var req = new BTQMS.Application.DTOs.CreateVariantRequest(
            1, "Rose", "", null, 3,"", "4006381333931", 55m, 120m, null, 3);

        var act = async () => await _svc.CreateVariantAsync(req, 1);
        await act.Should().ThrowAsync<BusinessRuleException>()
                 .Where(e => e.Code == "DUPLICATE_BARCODE");
    }

    // ── Helpers ───────────────────────────────────────────────────────────────
    private static Category BuildCategory(int id, string name)
    {
        // Use reflection to set private properties for testing
        var cat = new Category();
        typeof(Category).GetProperty("CategoryId")!.SetValue(cat, id);
        typeof(Category).GetProperty("Name")!.SetValue(cat, name);
        typeof(Category).GetProperty("NameAr")!.SetValue(cat, "");
        typeof(Category).GetProperty("IsActive")!.SetValue(cat, true);
        return cat;
    }

    private static Product BuildProduct(int id, string name)
    {
        var p = Product.Create(name, "", 1, "Test Brand", 1);
        typeof(Product).GetProperty("ProductId")!.SetValue(p, id);
        return p;
    }
}

// ── FluentValidation Tests ────────────────────────────────────────────────────
public class ProductValidatorTests
{
    private readonly CreateProductValidator _validator = new();
    private readonly CreateVariantValidator _variantValidator = new();

    [Fact]
    public async Task CreateProduct_FailsValidation_WhenNameEmpty()
    {
        var req    = new BTQMS.Application.DTOs.CreateProductRequest("", "", 1,"","", "", null, null, null, null);
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Name");
    }

    [Fact]
    public async Task CreateProduct_FailsValidation_WhenCategoryZero()
    {
        var req    = new BTQMS.Application.DTOs.CreateProductRequest("Valid Name", "",0, "","", "", null, null, null, null);
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "CategoryId");
    }

    [Fact]
    public async Task CreateProduct_PassesValidation_WhenValid()
    {
        var req    = new BTQMS.Application.DTOs.CreateProductRequest("Evening Gown", "ثوب سهرة", 1, "","","Designer", null, null, null, null);
        var result = await _validator.ValidateAsync(req);
        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("#AD1457", true)]
    [InlineData("#GGGGGG", false)]
    [InlineData("AD1457",  false)]
    [InlineData(null,      true)]   // null is allowed
    public async Task CreateVariant_ValidatesColorHex(string? hex, bool expected)
    {
        var req = new BTQMS.Application.DTOs.CreateVariantRequest(
            1, "Rose", "", hex, 1, "",null, 50m, 120m, null, 3);
        var result = await _variantValidator.ValidateAsync(req);
        result.IsValid.Should().Be(expected);
    }

    [Fact]
    public async Task CreateVariant_FailsValidation_WhenSellingPriceZero()
    {
        var req    = new BTQMS.Application.DTOs.CreateVariantRequest(1, "Rose", "", null, 1,"", null, 50m, 0m, null, 3);
        var result = await _variantValidator.ValidateAsync(req);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "SellingPrice");
    }
}
