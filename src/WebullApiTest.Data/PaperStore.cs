using System.Data;

using Microsoft.Data.SqlClient;

namespace WebullApiTest.Data;

/// <summary>Señal guardada al cierre de una sesión. <c>Relative</c> es el rendimiento frente al resto de su sector.</summary>
public sealed record PaperSignal(DateOnly Date, string Symbol, double Relative);

/// <summary>
/// Señales del seguimiento en simulado. Cada sesión se guarda una sola vez y ya no cambia, aunque después se corrijan las velas:
/// así el resultado no puede ajustarse a lo que pasó.
/// </summary>
public sealed class PaperStore(string connectionString)
{
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await SqlDatabase.CreateIfMissingAsync(connectionString, ct).ConfigureAwait(false);
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var command = new SqlCommand(
            """
            IF OBJECT_ID('dbo.PaperSessions') IS NULL
                CREATE TABLE dbo.PaperSessions (
                    Date       date         NOT NULL PRIMARY KEY,
                    RecordedAt datetime2(0) NOT NULL DEFAULT SYSUTCDATETIME());
            IF OBJECT_ID('dbo.PaperSignals') IS NULL
                CREATE TABLE dbo.PaperSignals (
                    Date     date        NOT NULL REFERENCES dbo.PaperSessions (Date),
                    Symbol   varchar(20) NOT NULL,
                    Relative float       NOT NULL,
                    CONSTRAINT PK_PaperSignals PRIMARY KEY (Date, Symbol));
            """, connection);
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Guarda una sesión con sus señales (o sin ninguna). Falla si la sesión ya estaba guardada.</summary>
    public async Task SaveSessionAsync(DateOnly date, IEnumerable<PaperSignal> signals, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
        await using (var session = new SqlCommand("INSERT dbo.PaperSessions (Date) VALUES (@date)", connection, transaction))
        {
            session.Parameters.Add("@date", SqlDbType.Date).Value = date.ToDateTime(TimeOnly.MinValue);
            await session.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        foreach (var signal in signals)
        {
            await using var insert = new SqlCommand(
                "INSERT dbo.PaperSignals (Date, Symbol, Relative) VALUES (@date, @symbol, @relative)", connection, transaction);
            insert.Parameters.Add("@date", SqlDbType.Date).Value = date.ToDateTime(TimeOnly.MinValue);
            insert.Parameters.Add("@symbol", SqlDbType.VarChar, 20).Value = signal.Symbol;
            insert.Parameters.Add("@relative", SqlDbType.Float).Value = signal.Relative;
            await insert.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        await transaction.CommitAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlySet<DateOnly>> GetSessionsAsync(CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var command = new SqlCommand("SELECT Date FROM dbo.PaperSessions", connection);
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var dates = new HashSet<DateOnly>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            dates.Add(DateOnly.FromDateTime(reader.GetDateTime(0)));
        }
        return dates;
    }

    /// <summary>Todas las señales; dentro de cada sesión, primero la que más cayó frente a su sector.</summary>
    public async Task<IReadOnlyList<PaperSignal>> GetSignalsAsync(CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var command = new SqlCommand("SELECT Date, Symbol, Relative FROM dbo.PaperSignals ORDER BY Date, Relative, Symbol", connection);
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var signals = new List<PaperSignal>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            signals.Add(new PaperSignal(DateOnly.FromDateTime(reader.GetDateTime(0)), reader.GetString(1), reader.GetDouble(2)));
        }
        return signals;
    }

    private async Task<SqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct).ConfigureAwait(false);
        return connection;
    }
}
