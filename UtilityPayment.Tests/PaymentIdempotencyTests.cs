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


    [Fact]
    public async Task ConcurrentProcessingRequests_TransitionPaymentOnlyOnce()
    {
        var userId = await CreateUserAsync();
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        var service = new PaymentService(dataSource);

        var created = await service.CreateAsync(userId, "process-once-key",
            new CreatePaymentRequest("electricity", 420m), CancellationToken.None);
        Assert.NotNull(created.Payment);

        var results = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(_ =>
                service.ProcessAsync(userId, created.Payment.Id, CancellationToken.None)));

        var processed = Assert.Single(results.Where(payment => payment is not null));
        Assert.Contains(processed!.Status, new[] { "successful", "failed" });
        Assert.Null(await service.ProcessAsync(userId, created.Payment.Id, CancellationToken.None));

        Assert.Equal(processed.Status, await GetPaymentStatusAsync(created.Payment.Id));
        Assert.Equal(new[] { "pending", "processing", processed.Status },
            await GetHistoryStatusesAsync(created.Payment.Id));
    }

    [Fact]
    public async Task Recovery_FinalizesOnlyStaleProcessingPayments()
    {
        var userId = await CreateUserAsync();
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        var service = new PaymentService(dataSource);

        var stale = await service.CreateAsync(userId, "stale-recovery-key",
            new CreatePaymentRequest("electricity", 75m), CancellationToken.None);
        var recent = await service.CreateAsync(userId, "recent-recovery-key",
            new CreatePaymentRequest("water", 95m), CancellationToken.None);
        Assert.NotNull(stale.Payment);
        Assert.NotNull(recent.Payment);

        await MarkProcessingAsync(stale.Payment.Id, "successful", stale: true);
        await MarkProcessingAsync(recent.Payment.Id, "failed", stale: false);

        var recovered = await service.RecoverAsync(CancellationToken.None);

        Assert.Equal(1, recovered);
        Assert.Equal("successful", await GetPaymentStatusAsync(stale.Payment.Id));
        Assert.Equal("processing", await GetPaymentStatusAsync(recent.Payment.Id));
        Assert.Equal(new[] { "pending", "processing", "successful" },
            await GetHistoryStatusesAsync(stale.Payment.Id));
    }

    [Fact]
    public async Task ConcurrentRecoveryWorkers_DoNotLoseOrDuplicatePayments()
    {
        var userId = await CreateUserAsync();
        await using var dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
        var service = new PaymentService(dataSource);

        var paymentIds = new List<Guid>();
        for (var index = 0; index < 30; index++)
        {
            var created = await service.CreateAsync(userId, $"recovery-batch-{index}",
                new CreatePaymentRequest("gas", 10m + index), CancellationToken.None);
            Assert.NotNull(created.Payment);
            paymentIds.Add(created.Payment.Id);
            await MarkProcessingAsync(created.Payment.Id, "successful", stale: true);
        }

        var results = await Task.WhenAll(
            service.RecoverAsync(CancellationToken.None),
            service.RecoverAsync(CancellationToken.None));

        Assert.Equal(30, results.Sum());
        foreach (var paymentId in paymentIds)
        {
            Assert.Equal("successful", await GetPaymentStatusAsync(paymentId));
            Assert.Equal(new[] { "pending", "processing", "successful" },
                await GetHistoryStatusesAsync(paymentId));
        }
    }

    private async Task MarkProcessingAsync(Guid paymentId, string outcome, bool stale)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE payments
            SET status = 'processing',
                processing_result = @outcome,
                updated_at = CASE WHEN @stale THEN now() - interval '2 minutes' ELSE now() END
            WHERE id = @payment_id;

            INSERT INTO payment_status_history(payment_id, old_status, new_status)
            VALUES (@payment_id, 'pending', 'processing');
            """, connection);
        command.Parameters.AddWithValue("payment_id", paymentId);
        command.Parameters.AddWithValue("outcome", outcome);
        command.Parameters.AddWithValue("stale", stale);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<string> GetPaymentStatusAsync(Guid paymentId)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT status FROM payments WHERE id = @payment_id;", connection);
        command.Parameters.AddWithValue("payment_id", paymentId);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    private async Task<string[]> GetHistoryStatusesAsync(Guid paymentId)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT new_status FROM payment_status_history
            WHERE payment_id = @payment_id ORDER BY id;
            """, connection);
        command.Parameters.AddWithValue("payment_id", paymentId);
        var statuses = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) statuses.Add(reader.GetString(0));
        return statuses.ToArray();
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
