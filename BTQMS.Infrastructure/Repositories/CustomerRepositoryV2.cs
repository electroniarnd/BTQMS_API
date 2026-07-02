using BTQMS.Domain.Entities;
using BTQMS.Domain.Interfaces;
using BTQMS.Infrastructure.Data;
using BTQMS.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace BTQMS.Infrastructure.Repositories;

// ── Customer Repository V2 ────────────────────────────────────────────────────
public class CustomerRepositoryV2 : Repository<Customer>, ICustomerRepository
{
    public CustomerRepositoryV2(BtqmsDbContext db) : base(db) { }

    public override async Task<IEnumerable<Customer>> GetAllAsync(
        CancellationToken ct = default) =>
        await _db.Customers
            .Where(c => c.IsActive)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

    public async Task<Customer?> GetByPhoneAsync(string phone,
        CancellationToken ct = default) =>
        await _db.Customers
            .FirstOrDefaultAsync(c => c.Phone == phone && c.IsActive, ct);
    public async Task<IEnumerable<Customer>> GetByPhoneSearchAsync(string phone,    
    CancellationToken ct = default)
    {
        return await _db.Customers.Where(c => c.Phone.Contains(phone) && c.IsActive).ToListAsync(ct);
    }
}
