using Npgsql;

namespace UtilityPayment.Api.Payments;

public sealed class PaymentService(NpgsqlDataSource dataSource)
{
    private static readonly string[] BillTypes = ["electricity", "water", "gas"];

    public async Task<PaymentDto?> CreateAsync(Guid userId, CreatePaymentRequest request, CancellationToken ct)
    {
        if (!ValidBillType(request.BillType) || request.Amount <= 0) return null;
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO payments (user_id, bill_type, amount)
            VALUES (@user_id, @bill_type, @amount)
            RETURNING id, bill_type, amount, status, created_at, updated_at;
            """, connection);
        command.Parameters.AddWithValue("user_id", userId);
        command.Parameters.AddWithValue("bill_type", request.BillType.ToLowerInvariant());
        command.Parameters.AddWithValue("amount", request.Amount);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadPayment(reader) : null;
    }

    public async Task<IReadOnlyList<PaymentDto>> GetAllAsync(Guid userId, CancellationToken ct)
    {
        var result = new List<PaymentDto>();
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT id, bill_type, amount, status, created_at, updated_at
            FROM payments WHERE user_id = @user_id ORDER BY created_at DESC;
            """, connection);
        command.Parameters.AddWithValue("user_id", userId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) result.Add(ReadPayment(reader));
        return result;
    }

    public async Task<PaymentDto?> GetByIdAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT id, bill_type, amount, status, created_at, updated_at
            FROM payments WHERE id = @id AND user_id = @user_id;
            """, connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("user_id", userId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadPayment(reader) : null;
    }

    public async Task<PaymentDto?> UpdateAsync(Guid userId, Guid id, UpdatePaymentRequest request, CancellationToken ct)
    {
        if (request.BillType is null && request.Amount is null) return null;
        if (request.BillType is not null && !ValidBillType(request.BillType)) return null;
        if (request.Amount is <= 0) return null;

        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("""
            UPDATE payments SET
                bill_type = COALESCE(@bill_type, bill_type),
                amount = COALESCE(@amount, amount),
                updated_at = now()
            WHERE id = @id AND user_id = @user_id AND status = 'pending'
            RETURNING id, bill_type, amount, status, created_at, updated_at;
            """, connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("user_id", userId);
        command.Parameters.AddWithValue("bill_type", (object?)request.BillType?.ToLowerInvariant() ?? DBNull.Value);
        command.Parameters.AddWithValue("amount", (object?)request.Amount ?? DBNull.Value);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadPayment(reader) : null;
    }

    public async Task<PaymentDto?> ProcessAsync(Guid userId, Guid id, CancellationToken ct)
    {
        string outcome;
        await using (var connection = await dataSource.OpenConnectionAsync(ct))
        await using (var transaction = await connection.BeginTransactionAsync(ct))
        {
            await using var select = new NpgsqlCommand("""
                SELECT id FROM payments
                WHERE id = @id AND user_id = @user_id AND status = 'pending'
                FOR UPDATE;
                """, connection, transaction);
            select.Parameters.AddWithValue("id", id);
            select.Parameters.AddWithValue("user_id", userId);
            if (await select.ExecuteScalarAsync(ct) is null) return null;

            outcome = Random.Shared.Next(100) < 90 ? "successful" : "failed";
            await using var update = new NpgsqlCommand("""
                UPDATE payments SET status = 'processing', processing_result = @result,
                    updated_at = now() WHERE id = @id;
                INSERT INTO payment_status_history(payment_id, old_status, new_status)
                VALUES (@id, 'pending', 'processing');
                """, connection, transaction);
            update.Parameters.AddWithValue("id", id);
            update.Parameters.AddWithValue("result", outcome);
            await update.ExecuteNonQueryAsync(ct);
            await transaction.CommitAsync(ct);
        }

        // Finalize in a separate transaction. The recovery worker can finish this operation after a crash.
        await FinalizeAsync(id, outcome, ct);
        return await GetByIdAsync(userId, id, ct);
    }

    public async Task<int> RecoverAsync(CancellationToken ct)
    {
        var recovered = 0;
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var command = new NpgsqlCommand("""
            WITH candidates AS (
                SELECT id, processing_result
                FROM payments
                WHERE status = 'processing'
                  AND processing_result IN ('successful', 'failed')
                  AND updated_at < now() - interval '1 minute'
                ORDER BY updated_at
                FOR UPDATE SKIP LOCKED
                LIMIT 25
            )
            UPDATE payments p SET status = c.processing_result, updated_at = now()
            FROM candidates c WHERE p.id = c.id
            RETURNING p.id, c.processing_result;
            """, connection, transaction);
        var completed = new List<(Guid Id, string Result)>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) completed.Add((reader.GetGuid(0), reader.GetString(1)));
        foreach (var item in completed)
        {
            await using var history = new NpgsqlCommand("""
                INSERT INTO payment_status_history(payment_id, old_status, new_status)
                VALUES (@id, 'processing', @status);
                """, connection, transaction);
            history.Parameters.AddWithValue("id", item.Id);
            history.Parameters.AddWithValue("status", item.Result);
            await history.ExecuteNonQueryAsync(ct);
            recovered++;
        }
        await transaction.CommitAsync(ct);
        return recovered;
    }

    private async Task FinalizeAsync(Guid id, string outcome, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var command = new NpgsqlCommand("""
            UPDATE payments SET status = @status, updated_at = now()
            WHERE id = @id AND status = 'processing';
            INSERT INTO payment_status_history(payment_id, old_status, new_status)
            SELECT @id, 'processing', @status
            WHERE EXISTS (SELECT 1 FROM payments WHERE id = @id AND status = @status);
            """, connection, transaction);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("status", outcome);
        await command.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static bool ValidBillType(string value) => BillTypes.Contains(value.ToLowerInvariant());
    private static PaymentDto ReadPayment(NpgsqlDataReader reader) =>
        new(reader.GetGuid(0), reader.GetString(1), reader.GetDecimal(2), reader.GetString(3),
            reader.GetDateTime(4), reader.GetDateTime(5));
}
