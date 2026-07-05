using BTQMS.Application.DTOs;
using Microsoft.AspNetCore.Http;

namespace BTQMS.Application.Services;

public interface IProductImageService
{
    Task<List<ProductImageDto>> GetImagesAsync(int variantId, CancellationToken ct = default);
    Task<ProductImageDto>       UploadAsync(int variantId, IFormFile file, bool isPrimary, int userId, CancellationToken ct = default);
    Task                        DeleteAsync(int imageId, int userId, CancellationToken ct = default);
    Task                        SetPrimaryAsync(int imageId, int userId, CancellationToken ct = default);
    Task                        ReorderAsync(int variantId, ReorderImagesRequest req, int userId, CancellationToken ct = default);
}
