using BTQMS.Domain.Entities;
using BTQMS.Domain.Notifications;
using Microsoft.EntityFrameworkCore;

namespace BTQMS.Infrastructure.Data;

public class BtqmsDbContext : DbContext
{
    public BtqmsDbContext(DbContextOptions<BtqmsDbContext> options) : base(options) { }

    // DbSets
    public DbSet<Branch>           Branches           => Set<Branch>();
    public DbSet<Category>         Categories         => Set<Category>();
    public DbSet<Size>             Sizes              => Set<Size>();
    public DbSet<User>             Users              => Set<User>();
    public DbSet<Product>          Products           => Set<Product>();
    public DbSet<ProductVariant>   ProductVariants    => Set<ProductVariant>();
    public DbSet<StockLevel>       StockLevels        => Set<StockLevel>();
    public DbSet<StockAdjustment>  StockAdjustments   => Set<StockAdjustment>();
    public DbSet<Supplier>         Suppliers          => Set<Supplier>();
    public DbSet<PurchaseOrder>    PurchaseOrders     => Set<PurchaseOrder>();
    public DbSet<POLine>           POLines            => Set<POLine>();
    public DbSet<GRN>              GRNs               => Set<GRN>();
    public DbSet<GRNLine>          GRNLines           => Set<GRNLine>();
    public DbSet<Customer>         Customers          => Set<Customer>();
    public DbSet<Transaction>      Transactions       => Set<Transaction>();
    public DbSet<TransactionLine>  TransactionLines   => Set<TransactionLine>();
    public DbSet<Payment>          Payments           => Set<Payment>();
    public DbSet<AuditLog>         AuditLogs          => Set<AuditLog>();
    public DbSet<StocktakeSession> StocktakeSessions => Set<StocktakeSession>();
    public DbSet<StocktakeLine> StocktakeLines => Set<StocktakeLine>();

    public DbSet<ProductVariantImage> ProductVariantImages => Set<ProductVariantImage>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        base.OnModelCreating(mb);

        // Apply all entity configurations from this assembly
        mb.ApplyConfigurationsFromAssembly(typeof(BtqmsDbContext).Assembly);

        // Global query filter — soft delete
        mb.Entity<Product>().HasQueryFilter(p => !p.IsDeleted);
        mb.Entity<ProductVariant>().HasQueryFilter(v => !v.IsDeleted);
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
        {
            // Fallback for design-time migrations
            optionsBuilder.UseSqlServer(
                "Server=localhost;Database=BTQMS;Trusted_Connection=True;");
//                sql => sql.EnableRetryOnFailure(3));
        }
    }
}
