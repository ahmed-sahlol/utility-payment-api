using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace UtilityPayment.Api.Payments;

public sealed class PaymentService(NpgsqlDataSource dataSource)
{
    private static readonly HashSet<string> BillTypes = ["electricity", "water", "gas"];
    private const decimal MaxPaymentAmount = 9_999_999_999.99m;

    public async Task<CreatePaymentResult> CreateAsync(
        Guid userId, string idempotencyKey, CreatePaymentRequest request, CancellationToken ct)
    {
        var billType = request.BillType?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(billType) || !ValidBillType(billType) ||
            !ValidAmount(request.Amount))
            return new(null, Invalid: true, Conflict: false, Replayed: false);

        var requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{billType}\n{request.Amount.ToString("0.00", CultureInfo.InvariantCulture)}")));

        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await using var reserve = new NpgsqlCommand("""
            INSERT INTO payment_idempotency(user_id, idempotency_key, request_hash)
            VALUES (@user_id, @key, @hash)
            ON CONFLICT (user_id, idempotency_key) DO NOTHING
            RETURNING idempotency_key;
            """, connection, transaction);
        reserve.Parameters.AddWithValue("user_id", userId);
        reserve.Parameters.AddWithValue("key", idempotencyKey);
        reserve.Parameters.AddWithValue("hash", requestHash);
        var reserved = await reserve.ExecuteScalarAsync(ct) is not null;

        if (!reserved)
        {
            await using var existing = new NpgsqlCommand("""
                SELECT request_hash, payment_id
                FROM payment_idempotency
                WHERE user_id = @user_id AND idempotency_key = @key;
                """, connection, transaction);
            existing.Parameters.AddWithValue("user_id", userId);
            existing.Parameters.AddWithValue("key", idempotencyKey);
            await using var reader = await existing.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                throw new InvalidOperationException("The idempotency record disappeared during the request.");

            var sameRequest = string.Equals(reader.GetString(0), requestHash, StringComparison.Ordinal);
            var paymentId = reader.IsDBNull(1) ? (Guid?)null : reader.GetGuid(1);
            await reader.CloseAsync();

            if (!sameRequest)
                return new(null, Invalid: false, Conflict: true, Replayed: false);
            if (paymentId is null)
                throw new InvalidOperationException("The idempotency record has no completed payment.");

            var replayedPayment = await GetByIdAsync(userId, paymentId.Value, ct);
            if (replayedPayment is null)
                throw new InvalidOperationException("The payment associated with this key no longer exists.");
            await transaction.CommitAsync(ct);
            return new(replayedPayment, Invalid: false, Conflict: false, Replayed: true);
        }

        await using var command = new NpgsqlCommand("""
            INSERT INTO payments(user_id, bill_type, amount)
            VALUES (@user_id, @bill_type, @amount)
            RETURNING id, bill_type, amount, status, created_at, updated_at;
            """, connection, transaction);
        command.Parameters.AddWithValue("user_id", userId);
        command.Parameters.AddWithValue("bill_type", billType);
        command.Parameters.AddWithValue("amount", request.Amount);

        PaymentDto payment;
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct))
                throw new InvalidOperationException("Payment insert returned no row.");
            payment = ReadPayment(reader);
        }

        await using var history = new NpgsqlCommand("""
            INSERT INTO payment_status_history(payment_id, old_status, new_status)
            VALUES (@id, NULL, 'pending');
            UPDATE payment_idempotency
            SET payment_id = @id
            WHERE user_id = @user_id AND idempotency_key = @key;
            """, connection, transaction);
        history.Parameters.AddWithValue("id", payment.Id);
        history.Parameters.AddWithValue("user_id", userId);
        history.Parameters.AddWithValue("key", idempotencyKey);
        await history.ExecuteNonQueryAsync(ct);

        await transaction.CommitAsync(ct);
        return new(payment, Invalid: false, Conflict: false, Replayed: false);
    }

    public async Task<IReadOnlyList<PaymentDto>> GetAllAsync(Guid userId, CancellationToken ct)
    {
        var payments = new List<PaymentDto>();
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT id, bill_type, amount, status, created_at, updated_at
            FROM payments WHERE user_id = @user_id ORDER BY created_at DESC;
            """, connection);
        command.Parameters.AddWithValue("user_id", userId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) payments.Add(ReadPayment(reader));
        return payments;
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

    public async Task<IReadOnlyList<PaymentHistoryDto>> GetHistoryAsync(Guid paymentId, CancellationToken ct)
    {
        var history = new List<PaymentHistoryDto>();
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT id, old_status, new_status, changed_at
            FROM payment_status_history
            WHERE payment_id = @payment_id
            ORDER BY changed_at, id;
            """, connection);
        command.Parameters.AddWithValue("payment_id", paymentId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            history.Add(new PaymentHistoryDto(reader.GetInt64(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.GetString(2), reader.GetDateTime(3)));
        return history;
    }

    public async Task<PaymentDto?> UpdateAsync(Guid userId, Guid id, UpdatePaymentRequest request, CancellationToken ct)
    {
        if (request.BillType is null && request.Amount is null) return null;
        if (request.BillType is not null &&
            (string.IsNullOrWhiteSpace(request.BillType) || !ValidBillType(request.BillType))) return null;
        if (request.Amount is not null && !ValidAmount(request.Amount.Value)) return null;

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
        command.Parameters.AddWithValue("bill_type", (object?)request.BillType?.Trim().ToLowerInvariant() ?? DBNull.Value);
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
                UPDATE payments SET status = 'processing', processing_result = @result, updated_at = now()
                WHERE id = @id;
                INSERT INTO payment_status_history(payment_id, old_status, new_status)
                VALUES (@id, 'pending', 'processing');
                """, connection, transaction);
            update.Parameters.AddWithValue("id", id);
            update.Parameters.AddWithValue("result", outcome);
            await update.ExecuteNonQueryAsync(ct);
            await transaction.CommitAsync(ct);
        }

        await FinalizeAsync(id, outcome, ct);
        return await GetByIdAsync(userId, id, ct);
    }

    public async Task<int> RecoverAsync(CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var command = new NpgsqlCommand("""
            WITH candidates AS (
                SELECT id, processing_result FROM payments
                WHERE status = 'processing'
                  AND processing_result IN ('successful', 'failed')
                  AND updated_at < now() - interval '1 minute'
                ORDER BY updated_at FOR UPDATE SKIP LOCKED LIMIT 25
            ),
            completed AS (
                UPDATE payments p SET status = c.processing_result, updated_at = now()
                FROM candidates c WHERE p.id = c.id
                RETURNING p.id, c.processing_result
            )
            INSERT INTO payment_status_history(payment_id, old_status, new_status)
            SELECT id, 'processing', processing_result FROM completed;
            """, connection, transaction);
        var recovered = await command.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
        return recovered;
    }

    private async Task FinalizeAsync(Guid id, string outcome, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var command = new NpgsqlCommand("""
            WITH completed AS (
                UPDATE payments SET status = @status, updated_at = now()
                WHERE id = @id AND status = 'processing'
                RETURNING id
            )
            INSERT INTO payment_status_history(payment_id, old_status, new_status)
            SELECT id, 'processing', @status FROM completed;
            """, connection, transaction);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("status", outcome);
        await command.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static bool ValidBillType(string value) => BillTypes.Contains(value.Trim().ToLowerInvariant());

    private static bool ValidAmount(decimal amount) =>
        amount > 0 && amount <= MaxPaymentAmount && decimal.Round(amount, 2) == amount;

    private static PaymentDto ReadPayment(NpgsqlDataReader reader) =>
        new(reader.GetGuid(0), reader.GetString(1), reader.GetDecimal(2), reader.GetString(3),
            reader.GetDateTime(4), reader.GetDateTime(5));
}

public sealed record CreatePaymentResult(PaymentDto? Payment, bool Invalid, bool Conflict, bool Replayed);
