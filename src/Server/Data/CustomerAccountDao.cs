using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Server.Data;

public interface ICustomerAccountDao
{
    Task<CustomerAccount> CreateAsync(string name, string? externalRef = null, string status = "Active", CancellationToken ct = default);
    Task<CustomerAccount?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<CustomerAccount?> FindByNameAsync(string name, CancellationToken ct = default);
    Task<IReadOnlyList<CustomerAccount>> SearchAsync(string? q, int page = 1, int pageSize = 50, CancellationToken ct = default);
    Task UpdateStatusAsync(Guid id, string status, CancellationToken ct = default);
    Task<bool> ExistsByNameAsync(string name, CancellationToken ct = default);
}

public class CustomerAccountDao(ApplicationDbContext db) : ICustomerAccountDao
{
    public async Task<CustomerAccount> CreateAsync(string name, string? externalRef = null, string status = "Active", CancellationToken ct = default)
    {
        var entity = new CustomerAccount { Name = name, ExternalRef = externalRef, Status = status };
        db.CustomerAccounts.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity;
    }

    public Task<CustomerAccount?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => db.CustomerAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);

    public Task<CustomerAccount?> FindByNameAsync(string name, CancellationToken ct = default)
        => db.CustomerAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Name == name, ct);

    public async Task<IReadOnlyList<CustomerAccount>> SearchAsync(string? q, int page = 1, int pageSize = 50, CancellationToken ct = default)
    {
        var query = db.CustomerAccounts.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(a => a.Name.Contains(term) || (a.ExternalRef != null && a.ExternalRef.Contains(term)));
        }

        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 50;

        return await query
            .OrderBy(a => a.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);
    }

    public async Task UpdateStatusAsync(Guid id, string status, CancellationToken ct = default)
    {
        var entity = await db.CustomerAccounts.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (entity is null) return;
        entity.Status = status;
        await db.SaveChangesAsync(ct);
    }

    public Task<bool> ExistsByNameAsync(string name, CancellationToken ct = default)
        => db.CustomerAccounts.AsNoTracking().AnyAsync(a => a.Name == name, ct);
}

