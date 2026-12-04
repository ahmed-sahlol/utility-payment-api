using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BCrypt.Net;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using UtilityPayment.Api.Auth;
using UtilityPayment.Api.Data;
using UtilityPayment.Api.Payments;
using UtilityPayment.Api.Workers;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("ConnectionStrings:Default is missing.");
var jwtSecret = builder.Configuration["Jwt:Secret"]
    ?? throw new InvalidOperationException("Jwt:Secret is missing.");
if (Encoding.UTF8.GetByteCount(jwtSecret) < 32)
    throw new InvalidOperationException("Jwt:Secret must be at least 32 bytes.");

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddHostedService<PaymentRecoveryWorker>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var issuer = builder.Configuration["Jwt:Issuer"] ?? "UtilityPaymentApi";
var audience = builder.Configuration["Jwt:Audience"] ?? "UtilityPaymentClient";
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "Utility Payment API" }));

var auth = app.MapGroup("/auth");
auth.MapPost("/register", async (RegisterRequest request, AuthService service, CancellationToken ct) =>
{
    var result = await service.RegisterAsync(request, ct);
    return result is null
        ? Results.Conflict(new { message = "Email is already registered." })
        : Results.Created("/auth/register", result);
});
auth.MapPost("/login", async (LoginRequest request, AuthService service, IConfiguration config, CancellationToken ct) =>
{
    var token = await service.LoginAsync(request, config, ct);
    return token is null ? Results.Unauthorized() : Results.Ok(token);
});

var payments = app.MapGroup("/payments").RequireAuthorization();
payments.MapPost("/", async (CreatePaymentRequest request, ClaimsPrincipal user, PaymentService service, CancellationToken ct) =>
{
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        return Results.Unauthorized();
    var result = await service.CreateAsync(userId, request, ct);
    return result is null
        ? Results.BadRequest(new { message = "Bill type must be electricity, water, or gas, and amount must be greater than zero." })
        : Results.Created($"/payments/{result.Id}", result);
});
payments.MapGet("/", async (ClaimsPrincipal user, PaymentService service, CancellationToken ct) =>
{
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    return Results.Ok(await service.GetAllAsync(userId, ct));
});
payments.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, PaymentService service, CancellationToken ct) =>
{
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    var payment = await service.GetByIdAsync(userId, id, ct);
    return payment is null ? Results.NotFound() : Results.Ok(payment);
});
payments.MapPatch("/{id:guid}", async (Guid id, UpdatePaymentRequest request, ClaimsPrincipal user, PaymentService service, CancellationToken ct) =>
{
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    var payment = await service.UpdateAsync(userId, id, request, ct);
    return payment is null ? Results.Conflict(new { message = "Payment not found, invalid values, or payment is not pending." }) : Results.Ok(payment);
});
payments.MapPost("/{id:guid}/process", async (Guid id, ClaimsPrincipal user, PaymentService service, CancellationToken ct) =>
{
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    var payment = await service.ProcessAsync(userId, id, ct);
    return payment is null ? Results.Conflict(new { message = "Payment cannot be processed." }) : Results.Ok(payment);
});

app.Run();

public partial class Program;
