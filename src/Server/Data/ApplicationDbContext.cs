using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
// Provider-agnostic concurrency tokens configured via shadow property

namespace Helpdesk.Server.Data;

public class ApplicationUser : IdentityUser<Guid>
{
    public Guid? CustomerAccountId { get; set; }
    // Optional navigation to AI agent profile if this user represents an AI agent
    public AiAgentProfile? AiProfile { get; set; }
}

public class ApplicationRole : IdentityRole<Guid> {}

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>(options)
{
    public DbSet<CustomerAccount> CustomerAccounts => Set<CustomerAccount>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketMessage> TicketMessages => Set<TicketMessage>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<TicketTag> TicketTags => Set<TicketTag>();
    public DbSet<KnowledgeArticle> KnowledgeArticles => Set<KnowledgeArticle>();
    public DbSet<EnvironmentItem> EnvironmentItems => Set<EnvironmentItem>();
    public DbSet<EnvironmentSecret> EnvironmentSecrets => Set<EnvironmentSecret>();
    public DbSet<TicketEnvironmentItem> TicketEnvironmentItems => Set<TicketEnvironmentItem>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<EmailOutbox> EmailOutbox => Set<EmailOutbox>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<CustomerDomain> CustomerDomains => Set<CustomerDomain>();
    public DbSet<AiAgentProfile> AiAgentProfiles => Set<AiAgentProfile>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // Provider-specific concurrency tokens are not used currently.
        // When introducing a production RDBMS in the future, optimistic concurrency can be enabled per provider.

        // CustomerAccount: index on Name for quick lookup
        b.Entity<CustomerAccount>()
            .HasIndex(a => a.Name);

        b.Entity<Ticket>().HasIndex(t => new { t.CustomerAccountId, t.Number }).IsUnique();
        // Concurrency tokens can be added later per provider

        // Ticket → CustomerAccount (FK)
        b.Entity<Ticket>()
            .HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(t => t.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        // Ticket.CreatedByUserId / AssignedToUserId → AspNetUsers (optional FKs)
        b.Entity<Ticket>()
            .HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(t => t.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Entity<Ticket>()
            .HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(t => t.AssignedToUserId)
            .OnDelete(DeleteBehavior.Restrict);

        b.Entity<TicketMessage>()
            .HasOne<Ticket>()
            .WithMany(t => t.Messages)
            .HasForeignKey(m => m.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        // TicketMessage → CustomerAccount (FK)
        b.Entity<TicketMessage>()
            .HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(m => m.CustomerAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        // TicketMessage.AuthorUserId → AspNetUsers (optional FK)
        b.Entity<TicketMessage>()
            .HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(m => m.AuthorUserId)
            .OnDelete(DeleteBehavior.Restrict);

        b.Entity<TicketTag>().HasKey(tt => new { tt.CustomerAccountId, tt.TicketId, tt.TagId });
        b.Entity<TicketTag>()
            .HasOne<Ticket>()
            .WithMany(t => t.Tags)
            .HasForeignKey(tt => tt.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Entity<TicketTag>()
            .HasOne<Tag>()
            .WithMany()
            .HasForeignKey(tt => tt.TagId)
            .OnDelete(DeleteBehavior.Cascade);

        // Env secrets: one item has many secrets (key/value). Enforce uniqueness per key.
        b.Entity<EnvironmentSecret>()
            .HasIndex(s => new { s.CustomerAccountId, s.EnvironmentItemId, s.Key })
            .IsUnique();
        b.Entity<EnvironmentSecret>()
            .HasOne<EnvironmentItem>()
            .WithMany()
            .HasForeignKey(s => s.EnvironmentItemId)
            .OnDelete(DeleteBehavior.Cascade);

        // Ticket ↔ Environment item link (many-to-many using explicit join)
        b.Entity<TicketEnvironmentItem>().HasKey(x => new { x.CustomerAccountId, x.TicketId, x.EnvironmentItemId });
        b.Entity<TicketEnvironmentItem>()
            .HasOne<Ticket>()
            .WithMany()
            .HasForeignKey(x => x.TicketId)
            .OnDelete(DeleteBehavior.Cascade);
        b.Entity<TicketEnvironmentItem>()
            .HasOne<EnvironmentItem>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentItemId)
            .OnDelete(DeleteBehavior.Cascade);

        // Email outbox indexes
        b.Entity<EmailOutbox>()
            .HasIndex(e => new { e.State, e.NextAttemptAt });

        // App settings: unique key
        b.Entity<AppSetting>()
            .HasIndex(s => s.Key)
            .IsUnique();

        // CustomerDomain: unique domain, FK to CustomerAccount, cascade on delete
        b.Entity<CustomerDomain>()
            .HasIndex(d => d.Domain)
            .IsUnique();
        b.Entity<CustomerDomain>()
            .HasOne<CustomerAccount>()
            .WithMany()
            .HasForeignKey(d => d.CustomerAccountId)
            .OnDelete(DeleteBehavior.Cascade);

        // AiAgentProfile 1:1 with ApplicationUser; cascade on user delete
        b.Entity<AiAgentProfile>()
            .HasIndex(p => p.UserId)
            .IsUnique();
        b.Entity<AiAgentProfile>()
            .HasOne<ApplicationUser>()
            .WithOne(u => u.AiProfile)
            .HasForeignKey<AiAgentProfile>(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
