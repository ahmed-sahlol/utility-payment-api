using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using UtilityPayment.Api.Auth;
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
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
    policy.WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ??
        ["http://localhost:5173"]).AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var issuer = builder.Configuration["Jwt:Issuer"] ?? "UtilityPaymentApi";
var audience = builder.Configuration["Jwt:Audience"] ?? "UtilityPaymentClient";
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = issuer,
        ValidateAudience = true, ValidAudience = audience,
        ValidateIssuerSigningKey = true, IssuerSigningKey = key,
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30)
    };
});
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseCors("Frontend");
app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "Utility Payment API" }));

var auth = app.MapGroup("/auth");
auth.MapPost("/register", async (RegisterRequest request, AuthService service, CancellationToken ct) =>
{
    try
    {
        var user = await service.RegisterAsync(request, ct);
        return user is null ? Results.Conflict(new { message = "Email is already registered." })
            : Results.Created("/auth/register", user);
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
});
auth.MapPost("/login", async (LoginRequest request, AuthService service, IConfiguration config, CancellationToken ct) =>
{
    var result = await service.LoginAsync(request, config, ct);
    return result is null ? Results.Unauthorized() : Results.Ok(result);
});

var payments = app.MapGroup("/payments").RequireAuthorization();
payments.MapPost("/", async (
    CreatePaymentRequest request,
    ClaimsPrincipal principal,
    PaymentService service,
    HttpRequest httpRequest,
    CancellationToken ct) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        return Results.Unauthorized();

    var keyHeader = httpRequest.Headers["Idempotency-Key"].ToString().Trim();
    if (keyHeader.Length is 0 or > 128)
        return Results.BadRequest(new { message = "A valid Idempotency-Key header (1-128 characters) is required." });

    var result = await service.CreateAsync(userId, keyHeader, request, ct);
    if (result.Invalid)
        return Results.BadRequest(new { message = "Bill type must be electricity, water, or gas; amount must be greater than zero and fit NUMERIC(12,2)." });
    if (result.Conflict)
        return Results.Conflict(new { message = "This Idempotency-Key was already used with a different request." });
    return result.Replayed
        ? Results.Ok(result.Payment)
        : Results.Created($"/payments/{result.Payment!.Id}", result.Payment);
});
payments.MapGet("/", async (ClaimsPrincipal principal, PaymentService service, CancellationToken ct) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    return Results.Ok(await service.GetAllAsync(userId, ct));
});
payments.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal principal, PaymentService service, CancellationToken ct) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    var payment = await service.GetByIdAsync(userId, id, ct);
    return payment is null ? Results.NotFound() : Results.Ok(payment);
});
payments.MapGet("/{id:guid}/history", async (Guid id, ClaimsPrincipal principal, PaymentService service, CancellationToken ct) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    if (await service.GetByIdAsync(userId, id, ct) is null) return Results.NotFound();
    return Results.Ok(await service.GetHistoryAsync(id, ct));
});
payments.MapPatch("/{id:guid}", async (Guid id, UpdatePaymentRequest request, ClaimsPrincipal principal, PaymentService service, CancellationToken ct) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    var payment = await service.UpdateAsync(userId, id, request, ct);
    return payment is null ? Results.Conflict(new { message = "Payment not found, invalid values, or payment is not pending." }) : Results.Ok(payment);
});
payments.MapPost("/{id:guid}/process", async (Guid id, ClaimsPrincipal principal, PaymentService service, CancellationToken ct) =>
{
    if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Results.Unauthorized();
    var payment = await service.ProcessAsync(userId, id, ct);
    return payment is null ? Results.Conflict(new { message = "Payment cannot be processed." }) : Results.Ok(new { payment });
});
app.Run();

public partial class Program { }
