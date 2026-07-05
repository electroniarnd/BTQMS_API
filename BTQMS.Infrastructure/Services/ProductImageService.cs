using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using BTQMS.Domain.Entities;
using BTQMS.Domain.Exceptions;
using BTQMS.Domain.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace BTQMS.Infrastructure.Services;

public class ProductImageService : IProductImageService
{
    private readonly IUnitOfWork                  _uow;
    private readonly IBlobStorageService          _blobSvc;
    private readonly ILogger<ProductImageService> _logger;
    private const    int MAX_IMAGES = 5;

    public ProductImageService(IUnitOfWork uow, IBlobStorageService blobSvc,
        ILogger<ProductImageService> logger)
    {
        _uow     = uow;
        _blobSvc = blobSvc;
        _logger  = logger;
    }

    // ── GET ALL IMAGES FOR A VARIANT ──────────────────────────────────────────
    public async Task<List<ProductImageDto>> GetImagesAsync(int variantId,
        CancellationToken ct = default)
    {
        var images = await _uow.ProductImages.GetByVariantAsync(variantId, ct);
        return images
            .OrderBy(i => i.SortOrder)
            .Select(MapToDto)
            .ToList();
    }

    // ── UPLOAD ────────────────────────────────────────────────────────────────
    public async Task<ProductImageDto> UploadAsync(int variantId, IFormFile file,
        bool isPrimary, int userId, CancellationToken ct = default)
    {
        var variant = await _uow.Variants.GetByIdAsync(variantId, ct)
            ?? throw new NotFoundException("ProductVariant", variantId);

        var existing = (await _uow.ProductImages.GetByVariantAsync(variantId, ct)).ToList();
        if (existing.Count >= MAX_IMAGES)
            throw new BusinessRuleException(
                $"Variant {variantId} already has the maximum of {MAX_IMAGES} images.",
                "IMAGE_LIMIT_EXCEEDED");

        ValidateImageFile(file);

        var ext      = Path.GetExtension(file.FileName).ToLower();
        var blobName = $"variants/{variantId}/{Guid.NewGuid():N}{ext}";

        string blobUrl;
        await using (var stream = file.OpenReadStream())
            blobUrl = await _blobSvc.UploadAsync(blobName, stream, file.ContentType, ct);

        var sortOrder    = existing.Any() ? existing.Max(i => i.SortOrder) + 10 : 10;
        var isFirstImage = !existing.Any();

        if (isPrimary || isFirstImage)
            await ClearPrimaryAsync(variantId, ct);

        var image = ProductVariantImage.Create(
            variantId, blobUrl, blobName, sortOrder,
            isPrimary || isFirstImage, userId);

        await _uow.ProductImages.AddAsync(image, ct);
        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "VariantImage.Upload", "ProductVariantImage",
            variantId.ToString(), userId, null, null,
            $"File:{file.FileName}, Size:{file.Length}, Primary:{isPrimary || isFirstImage}"), ct);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Image uploaded for variant {VariantId}: {BlobName} ({Size} bytes)",
            variantId, blobName, file.Length);

        return MapToDto(image);
    }

    // ── DELETE ────────────────────────────────────────────────────────────────
    public async Task DeleteAsync(int imageId, int userId, CancellationToken ct = default)
    {
        var image = await _uow.ProductImages.GetByIdAsync(imageId, ct)
            ?? throw new NotFoundException("ProductVariantImage", imageId);

        var variantId  = image.VariantId;
        var wasPrimary = image.IsPrimary;

        await _blobSvc.DeleteAsync(image.BlobName, ct);
        _uow.ProductImages.Delete(image);

        if (wasPrimary)
        {
            var remaining = (await _uow.ProductImages.GetByVariantAsync(variantId, ct))
                .Where(i => i.ImageId != imageId)
                .OrderBy(i => i.SortOrder)
                .FirstOrDefault();

            if (remaining != null)
            {
                remaining.SetPrimary(true);
                _uow.ProductImages.Update(remaining);
            }
        }

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "VariantImage.Delete", "ProductVariantImage",
            imageId.ToString(), userId), ct);
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Image {ImageId} deleted from variant {VariantId} by user {UserId}",
            imageId, variantId, userId);
    }

    // ── SET PRIMARY ───────────────────────────────────────────────────────────
    public async Task SetPrimaryAsync(int imageId, int userId,
        CancellationToken ct = default)
    {
        var image = await _uow.ProductImages.GetByIdAsync(imageId, ct)
            ?? throw new NotFoundException("ProductVariantImage", imageId);

        await ClearPrimaryAsync(image.VariantId, ct);
        image.SetPrimary(true);
        _uow.ProductImages.Update(image);

        await _uow.AuditLog.LogAsync(AuditLog.Create(
            "VariantImage.SetPrimary", "ProductVariantImage",
            imageId.ToString(), userId), ct);
        await _uow.SaveChangesAsync(ct);
    }

    // ── REORDER ───────────────────────────────────────────────────────────────
    public async Task ReorderAsync(int variantId, ReorderImagesRequest req,
        int userId, CancellationToken ct = default)
    {
        var images   = await _uow.ProductImages.GetByVariantAsync(variantId, ct);
        var imageMap = images.ToDictionary(i => i.ImageId);

        foreach (var item in req.Items)
        {
            if (!imageMap.TryGetValue(item.ImageId, out var image)) continue;
            image.UpdateSortOrder(item.SortOrder);
            _uow.ProductImages.Update(image);
        }

        await _uow.SaveChangesAsync(ct);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────
    private async Task ClearPrimaryAsync(int variantId, CancellationToken ct)
    {
        var images = await _uow.ProductImages.GetByVariantAsync(variantId, ct);
        foreach (var img in images.Where(i => i.IsPrimary))
        {
            img.SetPrimary(false);
            _uow.ProductImages.Update(img);
        }
    }

    private static void ValidateImageFile(IFormFile file)
    {
        if (file == null || file.Length == 0)
            throw new BusinessRuleException("Image file is required.", "FILE_REQUIRED");

        if (file.Length > 5 * 1024 * 1024)
            throw new BusinessRuleException(
                "Image file size must not exceed 5MB.", "FILE_TOO_LARGE");

        var allowedTypes = new[] { "image/jpeg", "image/jpg", "image/png", "image/webp" };
        if (!allowedTypes.Contains(file.ContentType.ToLower()))
            throw new BusinessRuleException(
                "Only JPEG, PNG, and WebP images are allowed.", "INVALID_FILE_TYPE");
    }

    private static ProductImageDto MapToDto(ProductVariantImage i) =>
        new(i.ImageId, i.VariantId, i.BlobUrl, i.SortOrder, i.IsPrimary, i.UploadedAt);
}
