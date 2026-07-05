using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using BTQMS.Infrastructure.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Moq;
using Xunit;

namespace BTQMS.Tests.Unit;

// ── ProductVariantImage Domain Tests ─────────────────────────────────────────
public class ProductVariantImageDomainTests
{
    [Fact]
    public void Create_SetsAllProperties()
    {
        var image = ProductVariantImage.Create(
            1, "https://blob.core.windows.net/btqms-images/variants/1/abc.jpg",
            "variants/1/abc.jpg", 10, true, 1);

        image.VariantId.Should().Be(1);
        image.BlobUrl.Should().Contain("abc.jpg");
        image.SortOrder.Should().Be(10);
        image.IsPrimary.Should().BeTrue();
        image.UploadedBy.Should().Be(1);
    }

    [Fact]
    public void SetPrimary_UpdatesFlag()
    {
        var image = ProductVariantImage.Create(1, "url", "name", 10, true, 1);
        image.SetPrimary(false);
        image.IsPrimary.Should().BeFalse();
        image.SetPrimary(true);
        image.IsPrimary.Should().BeTrue();
    }

    [Fact]
    public void UpdateSortOrder_ChangesOrder()
    {
        var image = ProductVariantImage.Create(1, "url", "name", 10, false, 1);
        image.UpdateSortOrder(30);
        image.SortOrder.Should().Be(30);
    }
}

// ── Image Service Tests ───────────────────────────────────────────────────────
public class ProductImageServiceTests
{
    private readonly Mock<IUnitOfWork>               _uow        = new();
    private readonly Mock<IBlobStorageService>        _blobSvc    = new();
    private readonly Mock<IProductVariantRepository>  _variantRepo= new();
    private readonly Mock<IProductImageRepository>    _imageRepo  = new();
    private readonly Mock<IAuditLogRepository>        _auditRepo  = new();
    private readonly BTQMS.Infrastructure.Services.ProductImageService _svc;

    public ProductImageServiceTests()
    {
        _uow.Setup(u => u.Variants).Returns(_variantRepo.Object);
        _uow.Setup(u => u.ProductImages).Returns(_imageRepo.Object);
        _uow.Setup(u => u.AuditLog).Returns(_auditRepo.Object);
        _uow.Setup(u => u.SaveChangesAsync(default)).ReturnsAsync(1);
        _auditRepo.Setup(a => a.LogAsync(It.IsAny<AuditLog>(), default))
                  .Returns(Task.CompletedTask);

        _svc = new BTQMS.Infrastructure.Services.ProductImageService(
            _uow.Object, _blobSvc.Object,
            new Microsoft.Extensions.Logging.Abstractions
                .NullLogger<BTQMS.Infrastructure.Services.ProductImageService>());
    }

    [Fact]
    public async Task UploadAsync_ThrowsNotFound_WhenVariantDoesNotExist()
    {
        _variantRepo.Setup(r => r.GetByIdAsync(99, default))
                    .ReturnsAsync((ProductVariant?)null);

        var file = BuildMockFile("test.jpg", "image/jpeg", 1024);
        var act  = async () => await _svc.UploadAsync(99, file, false, 1);

        await act.Should().ThrowAsync<NotFoundException>()
                 .WithMessage("*ProductVariant*");
    }

    [Fact]
    public async Task UploadAsync_ThrowsBusinessRule_WhenMaxImagesReached()
    {
        var variant = BuildVariant(1);
        _variantRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(variant);

        // 5 existing images — at limit
        var existingImages = Enumerable.Range(1, 5)
            .Select(i => ProductVariantImage.Create(1, $"url{i}", $"name{i}", i * 10, i == 1, 1))
            .ToList();
        _imageRepo.Setup(r => r.GetByVariantAsync(1, default))
                  .ReturnsAsync(existingImages);

        var file = BuildMockFile("test.jpg", "image/jpeg", 1024);
        var act  = async () => await _svc.UploadAsync(1, file, false, 1);

        await act.Should().ThrowAsync<BusinessRuleException>()
                 .Where(e => e.Code == "IMAGE_LIMIT_EXCEEDED");
    }

    [Fact]
    public async Task UploadAsync_ThrowsBusinessRule_WhenFileTooLarge()
    {
        var variant = BuildVariant(1);
        _variantRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(variant);
        _imageRepo.Setup(r => r.GetByVariantAsync(1, default))
                  .ReturnsAsync(new List<ProductVariantImage>());

        // 6MB file — exceeds 5MB limit
        var file = BuildMockFile("large.jpg", "image/jpeg", 6 * 1024 * 1024);
        var act  = async () => await _svc.UploadAsync(1, file, false, 1);

        await act.Should().ThrowAsync<BusinessRuleException>()
                 .Where(e => e.Code == "FILE_TOO_LARGE");
    }

    [Fact]
    public async Task UploadAsync_ThrowsBusinessRule_WhenInvalidFileType()
    {
        var variant = BuildVariant(1);
        _variantRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(variant);
        _imageRepo.Setup(r => r.GetByVariantAsync(1, default))
                  .ReturnsAsync(new List<ProductVariantImage>());

        var file = BuildMockFile("doc.pdf", "application/pdf", 1024);
        var act  = async () => await _svc.UploadAsync(1, file, false, 1);

        await act.Should().ThrowAsync<BusinessRuleException>()
                 .Where(e => e.Code == "INVALID_FILE_TYPE");
    }

    [Fact]
    public async Task UploadAsync_FirstImage_IsAutoPrimary()
    {
        var variant = BuildVariant(1);
        _variantRepo.Setup(r => r.GetByIdAsync(1, default)).ReturnsAsync(variant);
        _imageRepo.Setup(r => r.GetByVariantAsync(1, default))
                  .ReturnsAsync(new List<ProductVariantImage>()); // no existing images

        _blobSvc.Setup(b => b.UploadAsync(
            It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<string>(), default))
            .ReturnsAsync("https://blob.example.com/variants/1/abc.jpg");

        _imageRepo.Setup(r => r.AddAsync(It.IsAny<ProductVariantImage>(), default))
                  .Returns(Task.CompletedTask);

        var file   = BuildMockFile("dress.jpg", "image/jpeg", 512 * 1024);
        var result = await _svc.UploadAsync(1, file, false, 1); // isPrimary=false but first image

        result.IsPrimary.Should().BeTrue(); // auto-set to primary
    }

    [Fact]
    public async Task DeleteAsync_ThrowsNotFound_WhenImageDoesNotExist()
    {
        _imageRepo.Setup(r => r.GetByIdAsync(99, default))
                  .ReturnsAsync((ProductVariantImage?)null);

        var act = async () => await _svc.DeleteAsync(99, 1);
        await act.Should().ThrowAsync<NotFoundException>()
                 .WithMessage("*ProductVariantImage*");
    }

    [Fact]
    public async Task GetImagesAsync_ReturnsOrderedBySortOrder()
    {
        var images = new List<ProductVariantImage>
        {
            ProductVariantImage.Create(1, "url3", "name3", 30, false, 1),
            ProductVariantImage.Create(1, "url1", "name1", 10, true,  1),
            ProductVariantImage.Create(1, "url2", "name2", 20, false, 1),
        };
        _imageRepo.Setup(r => r.GetByVariantAsync(1, default)).ReturnsAsync(images);

        var result = await _svc.GetImagesAsync(1);

        result.Should().HaveCount(3);
        result[0].SortOrder.Should().Be(10);
        result[1].SortOrder.Should().Be(20);
        result[2].SortOrder.Should().Be(30);
        result[0].IsPrimary.Should().BeTrue();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────
    private static ProductVariant BuildVariant(int id)
    {
        var v = ProductVariant.Create(id, "Rose", "", null, 1,"",
            "2001234567890", 55m, 120m, null, 3, 1);
        v.GetType().GetProperty("VariantId")!.SetValue(v, id);
        v.GetType().GetProperty("IsActive")!.SetValue(v, true);
        return v;
    }

    private static IFormFile BuildMockFile(string name, string contentType, long size)
    {
        var file = new Mock<IFormFile>();
        file.Setup(f => f.FileName).Returns(name);
        file.Setup(f => f.ContentType).Returns(contentType);
        file.Setup(f => f.Length).Returns(size);
        file.Setup(f => f.OpenReadStream()).Returns(new MemoryStream(new byte[size]));
        return file.Object;
    }
}

// ── Max Image Limit Tests ─────────────────────────────────────────────────────
public class ImageLimitTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    public void MaxImages_LimitEnforced(int existingCount, bool shouldFail)
    {
        const int MAX = 5;
        var limitReached = existingCount >= MAX;
        limitReached.Should().Be(shouldFail);
    }

    [Fact]
    public void SortOrder_AutoAssigned_AsMaxPlusTen()
    {
        var existing    = new[] { 10, 20, 30 };
        var nextOrder   = existing.Max() + 10;
        nextOrder.Should().Be(40);
    }

    [Fact]
    public void SortOrder_StartsAt10_WhenNoImages()
    {
        var existing  = Array.Empty<int>();
        var nextOrder = existing.Any() ? existing.Max() + 10 : 10;
        nextOrder.Should().Be(10);
    }
}
