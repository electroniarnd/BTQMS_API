using BTQMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BTQMS.Infrastructure.Data.Configurations;

public class ProductVariantImageConfiguration
    : IEntityTypeConfiguration<ProductVariantImage>
{
    public void Configure(EntityTypeBuilder<ProductVariantImage> b)
    {
        b.ToTable("ProductVariantImages");
        b.HasKey(i => i.ImageId);
        b.Property(i => i.BlobUrl).HasMaxLength(500).IsRequired();
        b.Property(i => i.BlobName).HasMaxLength(300).IsRequired();
        b.Property(i => i.SortOrder).HasDefaultValue(10);
        b.Property(i => i.IsPrimary).HasDefaultValue(false);
        b.HasIndex(i => new { i.VariantId, i.SortOrder });
        b.HasOne<ProductVariant>()
            .WithMany()
            .HasForeignKey(i => i.VariantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
