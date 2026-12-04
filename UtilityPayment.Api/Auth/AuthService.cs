using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace UtilityPayment.Api.Auth;

public sealed class AuthService(NpgsqlDataSource dataSource)
{
    public async Task<object?> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100)
            throw new ArgumentException("Name is required and must be at most 100 characters.");
        if (string.IsNullOrWhiteSpace(request.Email) ||
            !System.Net.Mail.MailAddress.TryCreate(request.Email, out var parsed) ||
            !parsed.Address.Equals(request.Email, StringComparison.OrdinalIgnoreCase) || request.Email.Length > 255)
            throw new ArgumentException("A valid email is required.");
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8 ||
            Encoding.UTF8.GetByteCount(request.Password) > 72)
            throw new ArgumentException("Password must contain 8-72 UTF-8 bytes.");

        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO users(name, email, password_hash)
            VALUES (@name, @email, @hash)
            ON CONFLICT(email) DO NOTHING
            RETURNING id, name, email, created_at;
            """, connection);
        command.Parameters.AddWithValue("name", request.Name.Trim());
        command.Parameters.AddWithValue("email", request.Email.Trim().ToLowerInvariant());
        command.Parameters.AddWithValue("hash", BCrypt.Net.BCrypt.HashPassword(request.Password));
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        return new { id = reader.GetGuid(0), name = reader.GetString(1), email = reader.GetString(2), createdAt = reader.GetDateTime(3) };
    }

    public async Task<AuthResponse?> LoginAsync(LoginRequest request, IConfiguration config, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password)) return null;
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand(
            "SELECT id, name, email, password_hash FROM users WHERE email = @email", connection);
        command.Parameters.AddWithValue("email", request.Email.Trim().ToLowerInvariant());
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var user = new AuthUser(reader.GetGuid(0), reader.GetString(1), reader.GetString(2));
        var hash = reader.GetString(3);
        await reader.CloseAsync();
        if (!BCrypt.Net.BCrypt.Verify(request.Password, hash)) return null;

        var minutes = double.TryParse(config["Jwt:ExpirationMinutes"], out var configured) ? configured : 60;
        var expires = DateTime.UtcNow.AddMinutes(minutes);
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()) };
        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Secret"]!));
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(config["Jwt:Issuer"] ?? "UtilityPaymentApi",
            config["Jwt:Audience"] ?? "UtilityPaymentClient", claims, expires: expires, signingCredentials: credentials);
        return new AuthResponse(new JwtSecurityTokenHandler().WriteToken(token), expires, user);
    }
}
