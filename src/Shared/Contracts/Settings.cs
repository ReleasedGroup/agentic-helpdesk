namespace Helpdesk.Shared.Contracts;

public record SettingSummary(string Key, DateTime CreatedAt, DateTime UpdatedAt);

public record SettingSetRequest(string Key, string Value);

