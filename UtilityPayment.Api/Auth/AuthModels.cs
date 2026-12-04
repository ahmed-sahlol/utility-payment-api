namespace UtilityPayment.Api.Auth;
public sealed record RegisterRequest(string Name, string Email, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record AuthUser(Guid Id, string Name, string Email);
public sealed record AuthResponse(string Token, DateTime ExpiresAtUtc, AuthUser User);
