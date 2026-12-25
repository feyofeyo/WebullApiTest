using System.Data;
using System.Runtime.CompilerServices;

using Microsoft.Data.SqlClient;

namespace WebullApiTest.Data;

/// <summary>Guarda acciones y velas diarias en SQL Server.</summary>
public sealed class MarketDataStore(string connectionString)
{
    public const string DefaultConnectionString =
        @"Server=.\SQLEXPRESS01;Database=WebullApiTest;Integrated Security=true;TrustServerCertificate=true";

    /// <summary>Crea la base de datos y las tablas si no existen.</summary>
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await SqlDatabase.CreateIfMissingAsync(connectionString, ct).ConfigureAwait(false);
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await ExecuteAsync(connection, null,
            """
            IF OBJECT_ID('dbo.Stocks') IS NULL
                CREATE TABLE dbo.Stocks (
                    Symbol      varchar(20)    NOT NULL PRIMARY KEY,
                    Name        nvarchar(200)  NOT NULL,
                    SectorId    varchar(20)    NULL,
                    SectorName  nvarchar(200)  NULL,
                    MarketValue decimal(24, 2) NULL,
                    UpdatedAt   datetime2(0)   NOT NULL DEFAULT SYSUTCDATETIME());
            IF OBJECT_ID('dbo.DailyBars') IS NULL
                CREATE TABLE dbo.DailyBars (
                    Symbol  varchar(20)    NOT NULL,
                    Date    date           NOT NULL,
                    [Open]  decimal(19, 6) NOT NULL,
                    High    decimal(19, 6) NOT NULL,
                    Low     decimal(19, 6) NOT NULL,
                    [Close] decimal(19, 6) NOT NULL,
                    Volume  bigint         NOT NULL,
                    CONSTRAINT PK_DailyBars PRIMARY KEY (Symbol, Date));
            """, ct).ConfigureAwait(false);
    }

    public async Task SaveStocksAsync(IEnumerable<Stock> stocks, CancellationToken ct = default)
    {
        using var table = new DataTable();
        table.Columns.Add("Symbol", typeof(string));
        table.Columns.Add("Name", typeof(string));
        table.Columns.Add("SectorId", typeof(string));
        table.Columns.Add("SectorName", typeof(string));
        table.Columns.Add("MarketValue", typeof(decimal));
        foreach (var s in stocks.DistinctBy(s => s.Symbol, StringComparer.OrdinalIgnoreCase))
        {
            table.Rows.Add(s.Symbol, s.Name, s.SectorId, s.SectorName, s.MarketValue);
        }

        await BulkMergeAsync(table,
            """
            CREATE TABLE #new (
                Symbol varchar(20) COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY, Name nvarchar(200) NOT NULL,
                SectorId varchar(20) NULL, SectorName nvarchar(200) NULL, MarketValue decimal(24, 2) NULL);
            """,
            """
            MERGE dbo.Stocks WITH (HOLDLOCK) AS t USING #new AS n ON t.Symbol = n.Symbol
            WHEN MATCHED THEN UPDATE SET Name = n.Name, SectorId = n.SectorId, SectorName = n.SectorName,
                MarketValue = n.MarketValue, UpdatedAt = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN INSERT (Symbol, Name, SectorId, SectorName, MarketValue)
                VALUES (n.Symbol, n.Name, n.SectorId, n.SectorName, n.MarketValue);
            """, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Stock>> GetStocksAsync(CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var command = new SqlCommand(
            "SELECT Symbol, Name, SectorId, SectorName, MarketValue FROM dbo.Stocks ORDER BY Symbol", connection);
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var stocks = new List<Stock>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            stocks.Add(new Stock(
                reader.GetString(0), reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetDecimal(4)));
        }
        return stocks;
    }

    /// <summary>
    /// Inserta o actualiza velas. Un split o dividendo cambia los precios ajustados de todo el historial, así que las
    /// velas guardadas que son anteriores al lote se reescalan para que la serie siga siendo continua.
    /// </summary>
    public async Task SaveBarsAsync(IEnumerable<DailyBar> bars, CancellationToken ct = default)
    {
        using var table = new DataTable();
        table.Columns.Add("Symbol", typeof(string));
        table.Columns.Add("Date", typeof(DateTime));
        table.Columns.Add("Open", typeof(decimal));
        table.Columns.Add("High", typeof(decimal));
        table.Columns.Add("Low", typeof(decimal));
        table.Columns.Add("Close", typeof(decimal));
        table.Columns.Add("Volume", typeof(long));
        foreach (var b in bars)
        {
            table.Rows.Add(b.Symbol, b.Date.ToDateTime(TimeOnly.MinValue), b.Open, b.High, b.Low, b.Close, b.Volume);
        }

        await BulkMergeAsync(table,
            """
            CREATE TABLE #new (
                Symbol varchar(20) COLLATE DATABASE_DEFAULT NOT NULL, Date date NOT NULL,
                [Open] decimal(19, 6) NOT NULL, High decimal(19, 6) NOT NULL, Low decimal(19, 6) NOT NULL,
                [Close] decimal(19, 6) NOT NULL, Volume bigint NOT NULL, PRIMARY KEY (Symbol, Date));
            """,
            """
            WITH firstNew AS (
                SELECT Symbol, Date, [Close], ROW_NUMBER() OVER (PARTITION BY Symbol ORDER BY Date) AS n FROM #new)
            UPDATE o SET [Open] = o.[Open] * r.Ratio, High = o.High * r.Ratio, Low = o.Low * r.Ratio, [Close] = o.[Close] * r.Ratio
            FROM dbo.DailyBars o
            JOIN (SELECT f.Symbol, f.Date, CAST(f.[Close] AS float) / s.[Close] AS Ratio
                  FROM firstNew f JOIN dbo.DailyBars s ON s.Symbol = f.Symbol AND s.Date = f.Date
                  WHERE f.n = 1 AND f.[Close] <> s.[Close]) r
              ON o.Symbol = r.Symbol AND o.Date < r.Date;

            UPDATE t SET [Open] = n.[Open], High = n.High, Low = n.Low, [Close] = n.[Close], Volume = n.Volume
            FROM dbo.DailyBars t JOIN #new n ON t.Symbol = n.Symbol AND t.Date = n.Date;

            INSERT dbo.DailyBars (Symbol, Date, [Open], High, Low, [Close], Volume)
            SELECT n.Symbol, n.Date, n.[Open], n.High, n.Low, n.[Close], n.Volume FROM #new n
            WHERE NOT EXISTS (SELECT 1 FROM dbo.DailyBars t WHERE t.Symbol = n.Symbol AND t.Date = n.Date);
            """, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DailyBar>> GetBarsAsync(string symbol, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var command = new SqlCommand(
            "SELECT Date, [Open], High, Low, [Close], Volume FROM dbo.DailyBars WHERE Symbol = @symbol ORDER BY Date", connection);
        command.Parameters.Add("@symbol", SqlDbType.VarChar, 20).Value = symbol;
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var bars = new List<DailyBar>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            bars.Add(new DailyBar(symbol, DateOnly.FromDateTime(reader.GetDateTime(0)),
                reader.GetDecimal(1), reader.GetDecimal(2), reader.GetDecimal(3), reader.GetDecimal(4), reader.GetInt64(5)));
        }
        return bars;
    }

    /// <summary>Todas las velas guardadas, por símbolo y fecha.</summary>
    public async IAsyncEnumerable<DailyBar> ReadAllBarsAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var command = new SqlCommand(
            "SELECT Symbol, Date, [Open], High, Low, [Close], Volume FROM dbo.DailyBars ORDER BY Symbol, Date", connection)
        { CommandTimeout = 0 };
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            yield return new DailyBar(reader.GetString(0), DateOnly.FromDateTime(reader.GetDateTime(1)),
                reader.GetDecimal(2), reader.GetDecimal(3), reader.GetDecimal(4), reader.GetDecimal(5), reader.GetInt64(6));
        }
    }

    /// <summary>Momento (UTC) de la última actualización de las acciones con sector. Null si no hay ninguna.</summary>
    public async Task<DateTime?> GetStocksUpdatedAtAsync(CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var command = new SqlCommand("SELECT MAX(UpdatedAt) FROM dbo.Stocks WHERE SectorId IS NOT NULL", connection);
        return await command.ExecuteScalarAsync(ct).ConfigureAwait(false) as DateTime?;
    }

    /// <summary>Fecha de la última vela guardada de cada símbolo.</summary>
    public async Task<IReadOnlyDictionary<string, DateOnly>> GetLastDatesAsync(CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var command = new SqlCommand("SELECT Symbol, MAX(Date) FROM dbo.DailyBars GROUP BY Symbol", connection);
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var dates = new Dictionary<string, DateOnly>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            dates[reader.GetString(0)] = DateOnly.FromDateTime(reader.GetDateTime(1));
        }
        return dates;
    }

    /// <summary>
    /// Sesiones que faltan por símbolo entre su primera y su última vela, tomando como calendario las velas de
    /// <paramref name="calendarSymbol"/>. Solo devuelve los símbolos con huecos.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, int>> GetGapsAsync(string calendarSymbol, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var command = new SqlCommand(
            """
            WITH calendar AS (
                SELECT Date, CAST(ROW_NUMBER() OVER (ORDER BY Date) AS int) AS n FROM dbo.DailyBars WHERE Symbol = @calendar),
            own AS (
                SELECT b.Symbol, MIN(c.n) AS firstN, MAX(c.n) AS lastN, COUNT(*) AS bars
                FROM dbo.DailyBars b JOIN calendar c ON c.Date = b.Date GROUP BY b.Symbol)
            SELECT Symbol, lastN - firstN + 1 - bars FROM own WHERE lastN - firstN + 1 > bars
            """, connection) { CommandTimeout = 120 };
        command.Parameters.Add("@calendar", SqlDbType.VarChar, 20).Value = calendarSymbol;
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var gaps = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            gaps[reader.GetString(0)] = reader.GetInt32(1);
        }
        return gaps;
    }

    private async Task<SqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct).ConfigureAwait(false);
        return connection;
    }

    private async Task BulkMergeAsync(DataTable rows, string createTemp, string merge, CancellationToken ct)
    {
        if (rows.Rows.Count == 0)
        {
            return;
        }
        await using var connection = await OpenAsync(ct).ConfigureAwait(false);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, createTemp, ct).ConfigureAwait(false);
        using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction) { DestinationTableName = "#new" })
        {
            await bulk.WriteToServerAsync(rows, ct).ConfigureAwait(false);
        }
        await ExecuteAsync(connection, transaction, merge, ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
    }

    private static async Task ExecuteAsync(SqlConnection connection, SqlTransaction? transaction, string sql, CancellationToken ct)
    {
        await using var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 120 };
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
