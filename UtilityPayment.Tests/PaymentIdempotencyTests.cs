using Npgsql;
using UtilityPayment.Api.Payments;
using Xunit;

namespace UtilityPayment.Tests;

[Collection(PostgreSqlCollection.Name)]
public sealed class PaymentIdempotencyTests(PostgreSqlFixture fixture)
{
    [Fact]
    public async Task SameKeyAndPayload_ReturnsTheOriginalPayment()
    {
        var userId = await CreateUserAsync();
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        var service = new PaymentService(dataSource);
        var request = new CreatePaymentRequest("electricity", 125.50m);

        var first = await service.CreateAsync(userId, "same-request-key", request, CancellationToken.None);
        var retry = await service.CreateAsync(userId, "same-request-key", request, CancellationToken.None);

        Assert.False(first.Invalid);
        Assert.False(first.Conflict);
        Assert.False(first.Replayed);
        Assert.NotNull(first.Payment);
        Assert.True(retry.Replayed);
        Assert.Equal(first.Payment.Id, retry.Payment!.Id);
        Assert.Equal(1, await CountPaymentsAsync(userId));
        Assert.Equal(1, await CountHistoryEntriesAsync(first.Payment.Id));
    }

    [Fact]
    public async Task SameKeyWithDifferentPayload_ReturnsConflict()
    {
        var userId = await CreateUserAsync();
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        var service = new PaymentService(dataSource);

        var first = await service.CreateAsync(userId, "conflicting-key",
            new CreatePaymentRequest("electricity", 125.50m), CancellationToken.None);
        var second = await service.CreateAsync(userId, "conflicting-key",
            new CreatePaymentRequest("water", 125.50m), CancellationToken.None);

        Assert.NotNull(first.Payment);
        Assert.True(second.Conflict);
        Assert.Null(second.Payment);
        Assert.Equal(1, await CountPaymentsAsync(userId));
    }

    [Fact]
    public async Task ConcurrentRequestsWithSameKey_CreateOnlyOnePayment()
    {
        var userId = await CreateUserAsync();
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        var service = new PaymentService(dataSource);
        var request = new CreatePaymentRequest("gas", 80m);

        var results = await Task.WhenAll(
            service.CreateAsync(userId, "concurrent-key", request, CancellationToken.None),
            service.CreateAsync(userId, "concurrent-key", request, CancellationToken.None),
            service.CreateAsync(userId, "concurrent-key", request, CancellationToken.None),
            service.CreateAsync(userId, "concurrent-key", request, CancellationToken.None));

        var paymentIds = results.Select(result => result.Payment?.Id).Distinct().ToArray();
        Assert.Single(paymentIds);
        Assert.All(results, result => Assert.False(result.Invalid || result.Conflict));
        Assert.Single(results.Where(result => !result.Replayed));
        Assert.Equal(3, results.Count(result => result.Replayed));
        Assert.Equal(1, await CountPaymentsAsync(userId));
        Assert.Equal(1, await CountHistoryEntriesAsync(paymentIds[0]!.Value));
    }

    [Fact]
    public async Task SameKeyCanBeUsedByDifferentUsers()
    {
        var firstUser = await CreateUserAsync();
        var secondUser = await CreateUserAsync();
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        var service = new PaymentService(dataSource);
        var request = new CreatePaymentRequest("water", 30m);

        var first = await service.CreateAsync(firstUser, "per-user-key", request, CancellationToken.None);
        var second = await service.CreateAsync(secondUser, "per-user-key", request, CancellationToken.None);

        Assert.NotNull(first.Payment);
        Assert.NotNull(second.Payment);
        Assert.NotEqual(first.Payment.Id, second.Payment.Id);
        Assert.Equal(1, await CountPaymentsAsync(firstUser));
        Assert.Equal(1, await CountPaymentsAsync(secondUser));
    }

    [Fact]
    public async Task InvalidAmountOrBillType_IsRejectedBeforeWritingToDatabase()
    {
        var userId = await CreateUserAsync();
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        var service = new PaymentService(dataSource);
        var invalidRequests = new[]
        {
            new CreatePaymentRequest("electricity", 0m),
            new CreatePaymentRequest("electricity", 10_000_000_000m),
            new CreatePaymentRequest("electricity", 10.123m),
            new CreatePaymentRequest("invalid", 10m),
            new CreatePaymentRequest(null!, 10m)
        };

        foreach (var request in invalidRequests)
        {
            var result = await service.CreateAsync(
                userId, Guid.NewGuid().ToString("N"), request, CancellationToken.None);
            Assert.True(result.Invalid);
            Assert.Null(result.Payment);
        }

        Assert.Equal(0, await CountPaymentsAsync(userId));
    }

    [Fact]
    public async Task MaximumNumericAmount_IsAccepted()
    {
        var userId = await CreateUserAsync();
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        var service = new PaymentService(dataSource);

        var result = await service.CreateAsync(userId, "maximum-amount",
            new CreatePaymentRequest("electricity", 9_999_999_999.99m), CancellationToken.None);

        Assert.False(result.Invalid);
        Assert.NotNull(result.Payment);
        Assert.Equal(9_999_999_999.99m, result.Payment.Amount);
    }

    private async Task<Guid> CreateUserAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            INSERT INTO users(name, email, password_hash)
            VALUES ('Integration Test', @email, 'not-used')
            RETURNING id;
            """, connection);
        command.Parameters.AddWithValue("email", $"{Guid.NewGuid():N}@example.test");
        return (Guid)(await command.ExecuteScalarAsync())!;
    }

    private async Task<int> CountPaymentsAsync(Guid userId)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM payments WHERE user_id = @user_id;", connection);
        command.Parameters.AddWithValue("user_id", userId);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private async Task<int> CountHistoryEntriesAsync(Guid paymentId)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM payment_status_history WHERE payment_id = @payment_id;", connection);
        command.Parameters.AddWithValue("payment_id", paymentId);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }
}
