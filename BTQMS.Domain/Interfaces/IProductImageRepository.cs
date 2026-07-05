using BTQMS.Domain.Entities;

namespace BTQMS.Domain.Interfaces;

public interface IProductImageRepository
{
    Task<ProductVariantImage?>                GetByIdAsync(int imageId, CancellationToken ct = default);
    Task<IEnumerable<ProductVariantImage>>    GetByVariantAsync(int variantId, CancellationToken ct = default);
    Task                                      AddAsync(ProductVariantImage image, CancellationToken ct = default);
    void                                      Update(ProductVariantImage image);
    void                                      Delete(ProductVariantImage image);
}
