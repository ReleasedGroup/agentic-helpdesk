namespace Helpdesk.Shared.Contracts;

public record UserSummary(
    Guid Id,
    string? Email,
    string? UserName,
    string[] Roles,
    DateTime CreatedAt);

public record UserInviteRequest(
    string Email,
    string[] Roles);

public record UserInviteResponse(
    Guid Id,
    string Email,
    string[] Roles,
    string TemporaryPassword);

public record UserRolesUpdateRequest(
    string[] Roles);

public record UserPasswordResetRequest(
    string? NewPassword);

public record UserPasswordResetResponse(
    string Password,
    bool Generated);
