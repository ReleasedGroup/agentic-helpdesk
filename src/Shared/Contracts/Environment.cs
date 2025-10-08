namespace Helpdesk.Shared.Contracts;

public record EnvironmentItemCreateRequest(
    Guid CustomerAccountId,
    string Name,
    string Kind,
    string? Properties = null,
    Dictionary<string, string>? Secrets = null);

public record EnvironmentItemUpdateRequest(
    string? Name = null,
    string? Kind = null,
    string? Properties = null);

public record EnvironmentItemDto(
    Guid Id,
    Guid CustomerAccountId,
    string Name,
    string Kind,
    string? Properties,
    IReadOnlyList<string> SecretKeys,
    DateTime CreatedAt);

public record EnvironmentSecretSetRequest(string Key, string Value);

public record EnvironmentItemSummary(Guid Id, string Name, string Kind);

public record TicketEnvironmentLinkRequest(Guid CustomerAccountId, Guid EnvironmentItemId);

