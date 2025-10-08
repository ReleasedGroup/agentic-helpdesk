using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Server.Data;

public interface IAiAgentProfileDao
{
    Task<AiAgentProfile> CreateAsync(Guid userId, string name, string? description = null, string? systemPrompt = null,
        string? avatarImageUrl = null, bool isEnabled = false, Guid? customerAccountId = null, string? provider = null,
        string? model = null, string? config = null, CancellationToken ct = default);

    Task<AiAgentProfile?> GetByUserIdAsync(Guid userId, CancellationToken ct = default);

    Task<IReadOnlyList<AiAgentProfile>> ListAsync(Guid? customerAccountId = null, bool? enabled = null, CancellationToken ct = default);

    Task UpdateAsync(AiAgentProfile profile, CancellationToken ct = default);

    Task DeleteAsync(Guid userId, CancellationToken ct = default);
}

public class AiAgentProfileDao(ApplicationDbContext db) : IAiAgentProfileDao
{
    public async Task<AiAgentProfile> CreateAsync(Guid userId, string name, string? description = null, string? systemPrompt = null,
        string? avatarImageUrl = null, bool isEnabled = false, Guid? customerAccountId = null, string? provider = null,
        string? model = null, string? config = null, CancellationToken ct = default)
    {
        if (await db.AiAgentProfiles.AnyAsync(p => p.UserId == userId, ct))
            throw new InvalidOperationException("AI agent profile already exists for this user.");

        var entity = new AiAgentProfile
        {
            UserId = userId,
            CustomerAccountId = customerAccountId,
            Name = name,
            Description = description,
            SystemPrompt = systemPrompt,
            AvatarImageUrl = avatarImageUrl,
            IsEnabled = isEnabled,
            Provider = provider,
            Model = model,
            Config = config
        };

        db.AiAgentProfiles.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity;
    }

    public Task<AiAgentProfile?> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
        => db.AiAgentProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct);

    public async Task<IReadOnlyList<AiAgentProfile>> ListAsync(Guid? customerAccountId = null, bool? enabled = null, CancellationToken ct = default)
    {
        var q = db.AiAgentProfiles.AsNoTracking().AsQueryable();
        if (customerAccountId.HasValue)
            q = q.Where(p => p.CustomerAccountId == customerAccountId);
        if (enabled.HasValue)
            q = q.Where(p => p.IsEnabled == enabled);

        return await q.OrderBy(p => p.Name).ToListAsync(ct);
    }

    public async Task UpdateAsync(AiAgentProfile profile, CancellationToken ct = default)
    {
        var tracked = await db.AiAgentProfiles.FirstOrDefaultAsync(p => p.Id == profile.Id, ct);
        if (tracked is null)
        {
            db.AiAgentProfiles.Attach(profile);
            db.Entry(profile).State = EntityState.Modified;
        }
        else
        {
            db.Entry(tracked).CurrentValues.SetValues(profile);
            profile = tracked;
        }
        profile.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid userId, CancellationToken ct = default)
    {
        var entity = await db.AiAgentProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (entity is null) return;
        db.AiAgentProfiles.Remove(entity);
        await db.SaveChangesAsync(ct);
    }
}
