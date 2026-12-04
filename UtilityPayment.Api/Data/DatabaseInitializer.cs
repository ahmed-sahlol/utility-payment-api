using Npgsql;

namespace UtilityPayment.Api.Data;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(NpgsqlDataSource dataSource, CancellationToken ct = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var command = new NpgsqlCommand(await File.ReadAllTextAsync("database/schema.sql", ct), connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}
