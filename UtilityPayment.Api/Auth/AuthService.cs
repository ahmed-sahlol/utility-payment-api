using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BCrypt.Net;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace UtilityPayment.Api.Auth;

public sealed class AuthService(NpgsqlDataSource dataSource)
{
    public async Task<object?> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 100 ||
            !IsValidEmail(request.Email) || request.Password.Length < 8)
            throw new ArgumentException("Name, valid email, and password (at least 8 characters) are required.");

        var passwordHash = BCrypt.HashPassword(request.Password);
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO users (name, email, password_hash)
            VALUES (@name, @email, @password_hash)
            ON CONFLICT (email) DO NOTHING
            RETURNING id, name, email, created_at;
            """, connection);
        command.Parameters.AddWithValue("name", request.Name.Trim());
        command.Parameters.AddWithValue("email", request.Email.Trim().ToLowerInvariant());
        command.Parameters.AddWithValue("password_hash", passwordHash);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        return new { id = reader.GetGuid(0), name = reader.GetString(1), email = reader.GetString(2), createdAt = reader.GetDateTime(3) };
    }

    public async Task<AuthResponse?> LoginAsync(LoginRequest request, IConfiguration config, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("SELECT id, password_hash FROM users WHERE email = @email", connection);
        command.Parameters.AddWithValue("email", request.Email.Trim().ToLowerInvariant());
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var userId = reader.GetGuid(0);
        var hash = reader.GetString(1);
        await reader.CloseAsync();
        if (!BCrypt.Verify(request.Password, hash)) return null;

        var expires = DateTime.UtcNow.AddMinutes(double.TryParse(config["Jwt:ExpirationMinutes"], out var minutes) ? minutes : 60);
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()) };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Secret"]!));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(config["Jwt:Issuer"] ?? "UtilityPaymentApi",
            config["Jwt:Audience"] ?? "UtilityPaymentClient", claims, expires: expires, signingCredentials: credentials);
        return new AuthResponse(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    private static bool IsValidEmail(string email) =>
        !string.IsNullOrWhiteSpace(email) && email.Length <= 255 &&
        System.Net.Mail.MailAddress.TryCreate(email, out var parsed) &&
        parsed.Address.Equals(email, StringComparison.OrdinalIgnoreCase);
}
