using BTQMS.Domain.Entities;
using BTQMS.Domain.Interfaces;
using BTQMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BTQMS.Infrastructure.Repositories;

// ── Extended User Repository ──────────────────────────────────────────────────
public class UserRepositoryV2 : Repository<User>, IUserRepository
{
    public UserRepositoryV2(BtqmsDbContext db) : base(db) { }

    public override async Task<IEnumerable<User>> GetAllAsync(
        CancellationToken ct = default) =>
        await _db.Users
            .OrderBy(u => u.FullName)
            .ToListAsync(ct);

    public async Task<User?> GetByEmailAsync(string email,
        CancellationToken ct = default) =>
        await _db.Users
            .FirstOrDefaultAsync(u => u.Email == email, ct);

    public async Task AddAsync(User user, CancellationToken ct = default) =>
        await _db.Users.AddAsync(user, ct);
}

// ── Branch Repository ─────────────────────────────────────────────────────────


public class BranchRepository : Repository<Branch>, IBranchRepository
{
    public BranchRepository(BtqmsDbContext db) : base(db) { }

    public override async Task<IEnumerable<Branch>> GetAllAsync(
        CancellationToken ct = default) =>
        await _db.Branches
            .Where(b => b.IsActive)
            .OrderBy(b => b.Name)
            .ToListAsync(ct);
}

// ── Extended Audit Log Repository ─────────────────────────────────────────────
public class AuditLogRepositoryV2 : IAuditLogRepository
{
    private readonly BtqmsDbContext _db;
    public AuditLogRepositoryV2(BtqmsDbContext db) => _db = db;

    public async Task LogAsync(AuditLog entry, CancellationToken ct = default) =>
        await _db.AuditLogs.AddAsync(entry, ct);

    public async Task<IEnumerable<AuditLog>> GetRecentAsync(int take = 50,
        CancellationToken ct = default) =>
        await _db.AuditLogs
            .OrderByDescending(l => l.CreatedAt)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IEnumerable<AuditLog>> GetFilteredAsync(
        string? entityType, string? entityId,
        int? userId, string? action,
        DateTime? from, DateTime? to,
        CancellationToken ct = default)
    {
        var query = _db.AuditLogs.AsQueryable();

        if (!string.IsNullOrWhiteSpace(entityType))
            query = query.Where(l => l.EntityType == entityType);
        if (!string.IsNullOrWhiteSpace(entityId))
            query = query.Where(l => l.EntityId == entityId);
        if (userId.HasValue)
            query = query.Where(l => l.UserId == userId.Value);
        if (!string.IsNullOrWhiteSpace(action))
            query = query.Where(l => l.Action.Contains(action));
        if (from.HasValue)
            query = query.Where(l => l.CreatedAt >= from.Value);
        if (to.HasValue)
            query = query.Where(l => l.CreatedAt <= to.Value);

        return await query
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(ct);
    }
}
