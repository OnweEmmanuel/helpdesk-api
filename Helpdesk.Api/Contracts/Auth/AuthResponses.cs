namespace Helpdesk.Api.Contracts.Auth;

public sealed record RegisterResponse(string Id, string Email);

public sealed record LoginResponse(string AccessToken, DateTimeOffset ExpiresAtUtc, string TokenType);

public sealed record MeResponse(string Id, string Email, IReadOnlyList<string> Roles);
