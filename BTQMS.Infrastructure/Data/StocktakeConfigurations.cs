using BTQMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BTQMS.Infrastructure.Data.Configurations;

// ── Add to BtqmsDbContext.cs DbSets ───────────────────────────────────────────
/*
public DbSet<StocktakeSession> StocktakeSessions => Set<StocktakeSession>();
public DbSet<StocktakeLine>    StocktakeLines    => Set<StocktakeLine>();
*/

// ── StocktakeSession Configuration ────────────────────────────────────────────
public class StocktakeSessionConfiguration : IEntityTypeConfiguration<StocktakeSession>
{
    public void Configure(EntityTypeBuilder<StocktakeSession> b)
    {
        b.ToTable("StocktakeSessions");
        b.HasKey(s => s.SessionId);
        b.Property(s => s.SessionNumber).HasMaxLength(25).IsRequired();
        b.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(s => s.Notes).HasMaxLength(500);
        b.HasIndex(s => s.SessionNumber).IsUnique();
        b.HasIndex(s => new { s.BranchId, s.Status });

        b.HasMany(s => s.Lines).WithOne()
            .HasForeignKey(l => l.SessionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

// ── StocktakeLine Configuration ───────────────────────────────────────────────
public class StocktakeLineConfiguration : IEntityTypeConfiguration<StocktakeLine>
{
    public void Configure(EntityTypeBuilder<StocktakeLine> b)
    {
        b.ToTable("StocktakeLines");
        b.HasKey(l => l.LineId);
        b.HasIndex(l => new { l.SessionId, l.VariantId }).IsUnique();

        // Variance is computed in C# (not persisted) — exclude from EF mapping
        b.Ignore(l => l.Variance);
    }
}
