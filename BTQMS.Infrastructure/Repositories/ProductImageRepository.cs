using BTQMS.Domain.Entities;
using BTQMS.Domain.Interfaces;
using BTQMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BTQMS.Infrastructure.Repositories;

public class ProductImageRepository : IProductImageRepository
{
    private readonly BtqmsDbContext _db;

    public ProductImageRepository(BtqmsDbContext db) => _db = db;

    public async Task<ProductVariantImage?> GetByIdAsync(int imageId,
        CancellationToken ct = default) =>
        await _db.ProductVariantImages
            .FirstOrDefaultAsync(i => i.ImageId == imageId, ct);

    public async Task<IEnumerable<ProductVariantImage>> GetByVariantAsync(
        int variantId, CancellationToken ct = default) =>
        await _db.ProductVariantImages
            .Where(i => i.VariantId == variantId)
            .OrderBy(i => i.SortOrder)
            .ToListAsync(ct);

    public async Task AddAsync(ProductVariantImage image,
        CancellationToken ct = default) =>
        await _db.ProductVariantImages.AddAsync(image, ct);

    public void Update(ProductVariantImage image) =>
        _db.ProductVariantImages.Update(image);

    public void Delete(ProductVariantImage image) =>
        _db.ProductVariantImages.Remove(image);
}
