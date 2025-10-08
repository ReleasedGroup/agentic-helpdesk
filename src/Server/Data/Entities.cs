using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Helpdesk.Server.Data;

public enum TicketStatus { New = 0, Open = 1, Pending = 2, Resolved = 3, Closed = 4 }
public enum TicketPriority { Low = 0, Medium = 1, High = 2, Urgent = 3 }
public enum MessageAuthorType { Customer = 0, Agent = 1, AI = 2 }
public enum MessageVisibility { Public = 0, Private = 1 }

public abstract class Entity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public interface ICustomerScoped
{
    Guid CustomerAccountId { get; }
}

public class CustomerAccount : Entity
{
    [Required, MaxLength(200)]
    public required string Name { get; set; }
    [MaxLength(200)]
    public string? ExternalRef { get; set; }
    [MaxLength(50)]
    public string Status { get; set; } = "Active";
}

public class CustomerDomain : Entity
{
    [Required]
    public Guid CustomerAccountId { get; set; }

    // Normalized to lowercase; unique across all accounts
    [Required, MaxLength(200)]
    public required string Domain { get; set; }
}

public class Ticket : Entity, ICustomerScoped
{
    [Required]
    public Guid CustomerAccountId { get; set; }

    // Human-friendly number within account scope
    [Required]
    public int Number { get; set; }

    [Required, MaxLength(200)]
    public required string Title { get; set; }
    [MaxLength(4000)]
    public string? Description { get; set; }

    public TicketStatus Status { get; set; } = TicketStatus.New;
    public TicketPriority Priority { get; set; } = TicketPriority.Medium;

    public Guid? CategoryId { get; set; }

    public Guid? CreatedByUserId { get; set; }
    public Guid? AssignedToUserId { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;


    public List<TicketMessage> Messages { get; set; } = [];
    public List<TicketTag> Tags { get; set; } = [];
}

public class TicketMessage : Entity, ICustomerScoped
{
    [Required]
    public Guid TicketId { get; set; }
    [Required]
    public Guid CustomerAccountId { get; set; }
    public Guid? AuthorUserId { get; set; }
    [Required]
    public MessageAuthorType AuthorType { get; set; }
    [Required]
    public MessageVisibility Visibility { get; set; } = MessageVisibility.Public;
    [Required, MaxLength(8000)]
    public required string Body { get; set; }
}

public class Attachment : Entity, ICustomerScoped
{
    [Required]
    public Guid CustomerAccountId { get; set; }
    [Required]
    public Guid TicketId { get; set; }
    [Required, MaxLength(256)]
    public required string FileName { get; set; }
    [MaxLength(127)]
    public string? ContentType { get; set; }
    [Required]
    public required string BlobUri { get; set; }
    public long Size { get; set; }
    public Guid? UploadedByUserId { get; set; }
}

public class KnowledgeArticle : Entity
{
    public Guid? CustomerAccountId { get; set; }
    [Required, MaxLength(200)]
    public required string Title { get; set; }
    public required string Content { get; set; }
    [MaxLength(100)]
    public string? Category { get; set; }
    [MaxLength(400)]
    public string? Tags { get; set; }
    public bool Published { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

}

public class EnvironmentItem : Entity, ICustomerScoped
{
    [Required]
    public Guid CustomerAccountId { get; set; }
    [Required, MaxLength(120)]
    public required string Name { get; set; }
    [Required, MaxLength(60)]
    public required string Kind { get; set; }
    [Column(TypeName = "jsonb")]
    public string? Properties { get; set; }
}

public class EnvironmentSecret : Entity, ICustomerScoped
{
    [Required]
    public Guid CustomerAccountId { get; set; }
    [Required]
    public Guid EnvironmentItemId { get; set; }
    [Required, MaxLength(120)]
    public required string Key { get; set; }
    [Required]
    public required string EncryptedValue { get; set; }
}

public class TicketEnvironmentItem
{
    public Guid CustomerAccountId { get; set; }
    public Guid TicketId { get; set; }
    public Guid EnvironmentItemId { get; set; }
}

public class Tag : Entity, ICustomerScoped
{
    [Required]
    public Guid CustomerAccountId { get; set; }
    [Required, MaxLength(64)]
    public required string Name { get; set; }
}

public class TicketTag
{
    public Guid CustomerAccountId { get; set; }
    public Guid TicketId { get; set; }
    public Guid TagId { get; set; }
}

public class AuditLog : Entity
{
    public Guid? ActorUserId { get; set; }
    [Required, MaxLength(60)]
    public required string Action { get; set; }
    [Required, MaxLength(60)]
    public required string EntityType { get; set; }
    [Required]
    public required Guid EntityId { get; set; }
    [Column(TypeName = "jsonb")]
    public string? Data { get; set; }
}

public class Notification : Entity
{
    [Required]
    public required Guid RecipientUserId { get; set; }
    [Required, MaxLength(60)]
    public required string Kind { get; set; }
    [Column(TypeName = "jsonb")]
    public string? Payload { get; set; }
    public bool Unread { get; set; } = true;
}

public enum EmailOutboxState { Pending = 0, Sending = 1, Sent = 2, Failed = 3 }

public class EmailOutbox : Entity
{
    [Required, MaxLength(320)]
    public required string To { get; set; }

    [MaxLength(320)]
    public string? From { get; set; }

    [MaxLength(120)]
    public string? FromName { get; set; }

    [Required, MaxLength(200)]
    public required string Subject { get; set; }

    public string? TextBody { get; set; }
    public string? HtmlBody { get; set; }

    public EmailOutboxState State { get; set; } = EmailOutboxState.Pending;
    public int Attempts { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
    [MaxLength(1000)]
    public string? LastError { get; set; }
}

public class AppSetting : Entity
{
    [Required, MaxLength(120)]
    public required string Key { get; set; }

    [Required]
    public required string EncryptedValue { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class AiAgentProfile : Entity
{
    // Link to identity user representing this AI agent (1:1 unique)
    [Required]
    public Guid UserId { get; set; }

    // Optional account scoping, mirrors ApplicationUser.CustomerAccountId
    public Guid? CustomerAccountId { get; set; }

    [Required, MaxLength(120)]
    public required string Name { get; set; }

    [MaxLength(400)]
    public string? Description { get; set; }

    public string? SystemPrompt { get; set; }

    [MaxLength(400)]
    public string? AvatarImageUrl { get; set; }

    public bool IsEnabled { get; set; } = false;

    // Optional provider/model metadata for AI runtime
    [MaxLength(60)]
    public string? Provider { get; set; }

    [MaxLength(100)]
    public string? Model { get; set; }

    // Free-form JSON configuration if needed
    [Column(TypeName = "jsonb")]
    public string? Config { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
