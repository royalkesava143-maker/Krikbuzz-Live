using Npgsql;

namespace Krikbuzz.Api.Services;

// PostgreSQL owns the authoritative match write lock across API instances.
public sealed class MatchWriteLock(IConfiguration configuration)
{
    public async Task<Lease> AcquireAsync(string key, CancellationToken ct)
    {
        var connection = new NpgsqlConnection(
            configuration.GetConnectionString("DefaultConnection"));
        try
        {
            await connection.OpenAsync(ct);
            var transaction = await connection.BeginTransactionAsync(ct);
            await using var command = new NpgsqlCommand(
                "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
                connection, transaction);
            command.Parameters.AddWithValue("key", "krikbuzz:" + key);
            await command.ExecuteNonQueryAsync(ct);
            return new Lease(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public sealed class Lease(NpgsqlConnection connection,
        NpgsqlTransaction transaction) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try { await transaction.DisposeAsync(); }
            finally { await connection.DisposeAsync(); }
        }
    }
}
