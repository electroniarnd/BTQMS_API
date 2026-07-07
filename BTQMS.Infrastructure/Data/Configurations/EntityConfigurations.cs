using BTQMS.Domain.Entities;
using BTQMS.Domain.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BTQMS.Infrastructure.Data.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.ToTable("Products");
        b.HasKey(p => p.ProductId);
        b.Property(p => p.Name).HasMaxLength(120).IsRequired();
        b.Property(p => p.NameAr).HasMaxLength(120);
        b.Property(p => p.Brand).HasMaxLength(60);
        b.Property(p => p.Description).HasMaxLength(2000);
        b.Property(p => p.DescriptionAr).HasMaxLength(2000);
        b.Property(p => p.Season).HasMaxLength(50);
        b.Property(p => p.Tags).HasMaxLength(500);
        b.HasOne(p => p.Category).WithMany()
            .HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(p => p.Variants).WithOne(v => v.Product)
            .HasForeignKey(v => v.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ProductVariantConfiguration : IEntityTypeConfiguration<ProductVariant>
{
    public void Configure(EntityTypeBuilder<ProductVariant> b)
    {
        b.ToTable("ProductVariants");
        b.HasKey(v => v.VariantId);
        b.Property(v => v.Color).HasMaxLength(60).IsRequired();
        b.Property(v => v.ColorAr).HasMaxLength(60);
        b.Property(v => v.ColorHex).HasMaxLength(7);
        b.Property(v => v.Barcode).HasMaxLength(30).IsRequired();
        b.Property(v => v.CostPrice).HasColumnType("decimal(10,2)");
        b.Property(v => v.SellingPrice).HasColumnType("decimal(10,2)");
        b.Property(v => v.MaxDiscountPct).HasColumnType("decimal(5,2)");
        b.HasIndex(v => v.Barcode).IsUnique();
        b.HasOne(v => v.Size).WithMany()
            .HasForeignKey(v => v.SizeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(v => v.Stock).WithOne()
            .HasForeignKey<StockLevel>(s => s.VariantId);
    }
}

public class StockLevelConfiguration : IEntityTypeConfiguration<StockLevel>
{
    public void Configure(EntityTypeBuilder<StockLevel> b)
    {
        b.ToTable("StockLevels");
        b.HasKey(s => new { s.VariantId, s.BranchId });
        b.HasCheckConstraint("CK_Stock_OnHand",   "QtyOnHand >= 0");
        b.HasCheckConstraint("CK_Stock_Reserved", "QtyReserved >= 0");
    }
}

public class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> b)
    {
        b.ToTable("Transactions");
        b.HasKey(t => t.TxnId);
        b.Property(t => t.ReceiptNumber).HasMaxLength(25).IsRequired();
        b.Property(t => t.Channel).HasConversion<string>().HasMaxLength(10);
        b.Property(t => t.Status).HasConversion<string>().HasMaxLength(15);
        b.Property(t => t.SubTotal).HasColumnType("decimal(10,2)");
        b.Property(t => t.DiscountTotal).HasColumnType("decimal(10,2)");
        b.Property(t => t.VATAmount).HasColumnType("decimal(10,2)");
        b.Property(t => t.GrandTotal).HasColumnType("decimal(10,2)");
        b.Property(t => t.Notes).HasMaxLength(300);
        b.Property(t => t.VoidReason).HasMaxLength(300);
        b.Property(t => t.TempReceiptNo).HasMaxLength(25);
        b.HasIndex(t => t.ReceiptNumber).IsUnique();
        b.HasIndex(t => new { t.BranchId, t.CreatedAt });
        b.HasMany(t => t.Lines).WithOne()
            .HasForeignKey(l => l.TxnId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(t => t.Payments).WithOne()
            .HasForeignKey(p => p.TxnId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class TransactionLineConfiguration : IEntityTypeConfiguration<TransactionLine>
{
    public void Configure(EntityTypeBuilder<TransactionLine> b)
    {
        b.ToTable("TransactionLines");
        b.HasKey(l => l.LineId);
        b.Property(l => l.UnitPrice).HasColumnType("decimal(10,2)");
        b.Property(l => l.DiscountPct).HasColumnType("decimal(5,2)");
        b.Property(l => l.DiscountAmt).HasColumnType("decimal(10,2)");
        b.Property(l => l.LineTotal).HasColumnType("decimal(10,2)");
        b.Property(l => l.VATAmount).HasColumnType("decimal(10,2)");
        b.HasOne(l => l.Variant).WithMany()
            .HasForeignKey(l => l.VariantId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.ToTable("Payments");
        b.HasKey(p => p.PaymentId);
        b.Property(p => p.Method).HasConversion<string>().HasMaxLength(15);
        b.Property(p => p.Amount).HasColumnType("decimal(10,2)");
        b.Property(p => p.Reference).HasMaxLength(100);
    }
}

public class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.ToTable("Customers");
        b.HasKey(c => c.CustomerId);
        b.Property(c => c.FullName).HasMaxLength(100).IsRequired();
        b.Property(c => c.Phone).HasMaxLength(20).IsRequired();
        b.Property(c => c.Email).HasMaxLength(100);
        b.Property(c => c.TotalSpend).HasColumnType("decimal(12,2)");
        b.HasIndex(c => c.Phone).IsUnique();
    }
}

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.HasKey(u => u.UserId);
        b.Property(u => u.FullName).HasMaxLength(100).IsRequired();
        b.Property(u => u.FullNameAr).HasMaxLength(100);
        b.Property(u => u.Email).HasMaxLength(100).IsRequired();
        b.Property(u => u.PasswordHash).HasMaxLength(256).IsRequired();
        b.Property(u => u.Role).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(u => u.Email).IsUnique();
    }
}

public class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> b)
    {
        b.ToTable("PurchaseOrders");
        b.HasKey(p => p.POId);
        b.Property(p => p.PONumber).HasMaxLength(20).IsRequired();
        b.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(p => p.Notes).HasMaxLength(500);
        b.HasIndex(p => p.PONumber).IsUnique();
        b.HasMany(p => p.Lines).WithOne()
            .HasForeignKey(l => l.POId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class GRNConfiguration : IEntityTypeConfiguration<GRN>
{
    public void Configure(EntityTypeBuilder<GRN> b)
    {
        b.ToTable("GRNs");
        b.HasKey(g => g.GRNId);
        b.Property(g => g.GRNNumber).HasMaxLength(25).IsRequired();
        b.Property(g => g.Status).HasConversion<string>().HasMaxLength(15);
        b.Property(g => g.Notes).HasMaxLength(500);
        b.HasIndex(g => g.GRNNumber).IsUnique();
        b.HasMany(g => g.Lines).WithOne()
            .HasForeignKey(l => l.GRNId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.ToTable("Categories");
        b.HasKey(c => c.CategoryId);
        b.Property(c => c.Name).HasMaxLength(60).IsRequired();
        b.Property(c => c.NameAr).HasMaxLength(60);
    }
}

public class SizeConfiguration : IEntityTypeConfiguration<Size>
{
    public void Configure(EntityTypeBuilder<Size> b)
    {
        b.ToTable("Sizes");
        b.HasKey(s => s.SizeId);
        b.Property(s => s.Label).HasMaxLength(20).IsRequired();
        b.Property(s => s.ScaleName).HasMaxLength(40);
    }
}

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("AuditLog");
        b.HasKey(a => a.LogId);
        b.Property(a => a.Action).HasMaxLength(60).IsRequired();
        b.Property(a => a.EntityType).HasMaxLength(50).IsRequired();
        b.Property(a => a.EntityId).HasMaxLength(25);
        b.Property(a => a.UserName).HasMaxLength(100);
        b.Property(a => a.IPAddress).HasMaxLength(45);
        b.Property(a => a.UserAgent).HasMaxLength(300);
        b.HasIndex(a => a.CreatedAt);
        b.HasIndex(a => new { a.EntityType, a.EntityId });
    }
}
    public class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
    {
        public void Configure(EntityTypeBuilder<SystemSetting> b)
        {
            b.ToTable("SystemSettings");
            b.HasKey(s => s.SettingKey);
            b.Property(s => s.SettingKey).HasMaxLength(100).IsRequired();
            b.Property(s => s.SettingValue).HasMaxLength(2000);
        }
    }
public class NotificationLogConfiguration : IEntityTypeConfiguration<NotificationLog>
{
    public void Configure(EntityTypeBuilder<NotificationLog> b)
    {
        b.ToTable("NotificationLogs");
        b.HasKey(l => l.LogId);
        b.Property(l => l.Type).HasConversion<int>();
        b.Property(l => l.Channel).HasConversion<int>();
        b.Property(l => l.ToAddress).HasMaxLength(200);
        b.Property(l => l.Subject).HasMaxLength(300).IsRequired();
        b.Property(l => l.ProviderMsgId).HasMaxLength(100);
        b.Property(l => l.ErrorMessage).HasMaxLength(1000);
        b.HasIndex(l => l.CreatedAt);
        b.HasIndex(l => l.RelatedTxnId);
    }
}