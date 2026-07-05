using BTQMS.Application.DTOs;
using BTQMS.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BTQMS.API.Controllers;

[Route("api/products/variants/{variantId:int}/images")]
[Authorize]
public class ProductImagesController : BmsBaseController
{
    private readonly IProductImageService _imageSvc;

    public ProductImagesController(IProductImageService imageSvc)
        => _imageSvc = imageSvc;

    /// <summary>
    /// Get all images for a variant — ordered by SortOrder.
    /// Primary image is listed first.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll(int variantId, CancellationToken ct)
    {
        var result = await _imageSvc.GetImagesAsync(variantId, ct);
        return Ok(ApiResponse<List<ProductImageDto>>.Ok(result));
    }

    /// <summary>
    /// Upload an image for a variant.
    /// Max 5 images per variant. Accepted: JPEG, PNG, WebP. Max 5MB.
    /// First image uploaded is automatically set as primary.
    /// </summary>
    [HttpPost]
    [Authorize(Roles = "Owner,Manager")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> Upload(
        int         variantId,
        IFormFile   file,
        [FromQuery] bool isPrimary = false,
        CancellationToken ct = default)
    {
        var result = await _imageSvc.UploadAsync(
            variantId, file, isPrimary, CurrentUserId, ct);
        return Ok(ApiResponse<ProductImageDto>.Ok(result));
    }

    /// <summary>
    /// Delete an image by ID.
    /// If the deleted image was primary, the next image by SortOrder
    /// is automatically promoted to primary.
    /// </summary>
    [HttpDelete("{imageId:int}")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Delete(
        int variantId,
        int imageId,
        CancellationToken ct)
    {
        await _imageSvc.DeleteAsync(imageId, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok($"Image {imageId} deleted."));
    }

    /// <summary>
    /// Set an image as the primary (display) image for the variant.
    /// Clears the primary flag on all other images for this variant.
    /// </summary>
    [HttpPut("{imageId:int}/primary")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> SetPrimary(
        int variantId,
        int imageId,
        CancellationToken ct)
    {
        await _imageSvc.SetPrimaryAsync(imageId, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok($"Image {imageId} set as primary."));
    }

    /// <summary>
    /// Reorder images — supply new SortOrder values for each ImageId.
    /// Frontend drag-and-drop sends the updated order here.
    /// </summary>
    [HttpPut("reorder")]
    [Authorize(Roles = "Owner,Manager")]
    public async Task<IActionResult> Reorder(
        int                   variantId,
        [FromBody] ReorderImagesRequest req,
        CancellationToken ct)
    {
        await _imageSvc.ReorderAsync(variantId, req, CurrentUserId, ct);
        return Ok(ApiResponse<string>.Ok("Images reordered."));
    }
}
