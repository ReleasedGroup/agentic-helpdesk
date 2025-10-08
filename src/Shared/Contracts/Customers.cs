namespace Helpdesk.Shared.Contracts;

public record CustomerSummary(
    System.Guid Id,
    string Name,
    string Status,
    string[] Domains,
    System.DateTime CreatedAt
);

public record CustomerCreateRequest(
    string Name,
    string? Status
);

public record CustomerUpdateRequest(
    string Name,
    string Status
);

public record CustomerDomainDto(
    System.Guid Id,
    System.Guid CustomerAccountId,
    string Domain,
    System.DateTime CreatedAt
);

public record CustomerDomainCreateRequest(
    string Domain
);

