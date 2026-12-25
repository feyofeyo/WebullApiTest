using System.Data;
using System.Runtime.CompilerServices;

using Microsoft.Data.SqlClient;

namespace WebullApiTest.Data;

public sealed record SharadarImportResult(long Prices, long InvalidPrices, int Tickers, long Actions);

/// <summary>
/// Datos de Sharadar en SQL Server, en una base propia: la licencia mensual obliga a borrarlos al terminar la suscripción,
/// y así basta con eliminar la base.
/// </summary>
public sealed class SharadarStore(string connectionString)
{
    public const string DefaultConnectionString =
        @"Server=.\SQLEXPRESS01;Database=WebullApiTestSharadar;Integrated Security=true;TrustServerCertificate=true";

    /// <summary>ETF que da el calendario y la referencia del mercado.</summary>
    public const string Benchmark = "SPY";

    /// <summary>ETF de los sectores del S&amp;P 500 que existen desde 1998.</summary>
    public static readonly IReadOnlyList<string> SectorFunds = ["XLB", "XLE", "XLF", "XLI", "XLK", "XLP", "XLU", "XLV", "XLY"];

    private const int BatchSize = 50_000;
    // De la tabla de fondos solo se importan estos.
    private static readonly HashSet<string> Funds = [Benchmark, .. SectorFunds];

    /// <summary>
    /// Reemplaza todo lo guardado por los archivos <c>stocks*</c>, <c>funds*</c>, <c>tickers*</c> y <c>actions*</c>
    /// (.csv o .zip) de la carpeta. Lo anterior se conserva intacto si algo falla.
    /// </summary>
    public async Task<SharadarImportResult> ImportAsync(string folder, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var stocks = Files(folder, "stocks");
        var funds = Files(folder, "funds");
        var tickers = Files(folder, "tickers");
        var actions = Files(folder, "actions");

        await SqlDatabase.CreateIfMissingAsync(connectionString, ct).ConfigureAwait(false);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct).ConfigureAwait(false);
        await ExecuteAsync(connection,
            """
            DECLARE @sql nvarchar(300) = N'ALTER DATABASE ' + QUOTENAME(DB_NAME()) + N' SET RECOVERY SIMPLE';
            EXEC (@sql);
            DROP TABLE IF EXISTS dbo.Prices_new, dbo.Tickers_new, dbo.Actions_new;
            CREATE TABLE dbo.Prices_new (
                Ticker     varchar(20) COLLATE Latin1_General_BIN2 NOT NULL,
                Date       date  NOT NULL,
                [Open]     real  NOT NULL,
                High       real  NOT NULL,
                Low        real  NOT NULL,
                [Close]    real  NOT NULL,
                Volume     float NOT NULL,
                CloseAdj   real  NOT NULL,
                CloseUnadj real  NOT NULL);
            CREATE TABLE dbo.Tickers_new (
                Ticker     varchar(20) COLLATE Latin1_General_BIN2 NOT NULL PRIMARY KEY,
                Name       nvarchar(300) NOT NULL,
                Category   varchar(100)  NOT NULL,
                Sector     varchar(100)  NULL,
                Industry   varchar(200)  NULL,
                IsDelisted bit           NOT NULL);
            CREATE TABLE dbo.Actions_new (
                Date         date        NOT NULL,
                Action       varchar(50) NOT NULL,
                Ticker       varchar(20) COLLATE Latin1_General_BIN2 NOT NULL,
                ContraTicker varchar(50) NULL,
                Value        float       NULL);
            """, ct).ConfigureAwait(false);

        long invalid = 0, benchmarkPrices = 0, fundPrices = 0;
        var tickerCount = await CopyAsync(connection, "dbo.Tickers_new",
            [typeof(string), typeof(string), typeof(string), typeof(string), typeof(string), typeof(bool)],
            Concat(tickers, f => SharadarCsv.ReadTickersAsync(f, Funds, ct)),
            t => [t.Ticker, t.Name, t.Category, t.Sector, t.Industry, t.IsDelisted], null, ct).ConfigureAwait(false);
        var actionCount = await CopyAsync(connection, "dbo.Actions_new",
            [typeof(DateTime), typeof(string), typeof(string), typeof(string), typeof(double)],
            Concat(actions, f => SharadarCsv.ReadActionsAsync(f, ct)),
            a => [a.Date.ToDateTime(TimeOnly.MinValue), a.Action, a.Ticker, a.ContraTicker, a.Value], null, ct).ConfigureAwait(false);
        var priceCount = await CopyAsync(connection, "dbo.Prices_new",
            [typeof(string), typeof(DateTime), typeof(float), typeof(float), typeof(float), typeof(float), typeof(double), typeof(float), typeof(float)],
            ValidPrices(),
            p => [p.Ticker, p.Date.ToDateTime(TimeOnly.MinValue), p.Open, p.High, p.Low, p.Close, p.Volume, p.CloseAdj, p.CloseUnadj],
            n => progress?.Report($"{n:N0} velas"), ct).ConfigureAwait(false);

        if (priceCount == fundPrices || benchmarkPrices == 0)
        {
            throw new InvalidDataException($"{folder}: no hay velas válidas de acciones o de {Benchmark}. Se conserva lo anterior.");
        }

        progress?.Report("Creando índices");
        await ExecuteAsync(connection,
            """
            ALTER TABLE dbo.Prices_new ADD PRIMARY KEY (Ticker, Date) WITH (DATA_COMPRESSION = PAGE);
            CREATE CLUSTERED INDEX IX_Actions ON dbo.Actions_new (Ticker, Date);
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DROP TABLE IF EXISTS dbo.Prices, dbo.Tickers, dbo.Actions;
            EXEC sp_rename 'dbo.Prices_new', 'Prices';
            EXEC sp_rename 'dbo.Tickers_new', 'Tickers';
            EXEC sp_rename 'dbo.Actions_new', 'Actions';
            COMMIT;
            """, ct).ConfigureAwait(false);
        return new SharadarImportResult(priceCount, invalid, (int)tickerCount, actionCount);

        async IAsyncEnumerable<SharadarPrice> ValidPrices()
        {
            await foreach (var price in Concat(stocks, f => SharadarCsv.ReadPricesAsync(f, ct)).ConfigureAwait(false))
            {
                if (price.IsValid)
                {
                    yield return price;
                }
                else
                {
                    invalid++;
                }
            }
            await foreach (var price in Concat(funds, f => SharadarCsv.ReadPricesAsync(f, ct)).ConfigureAwait(false))
            {
                if (Funds.Contains(price.Ticker) && price.IsValid)
                {
                    fundPrices++;
                    benchmarkPrices += price.Ticker == Benchmark ? 1 : 0;
                    yield return price;
                }
            }
        }
    }

    /// <summary>Acciones comunes con sector (descarta preferentes y fondos).</summary>
    public async Task<IReadOnlyList<SharadarTicker>> GetCommonStocksAsync(CancellationToken ct = default)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct).ConfigureAwait(false);
        await using var command = new SqlCommand(
            """
            SELECT Ticker, Name, Category, Sector, Industry, IsDelisted FROM dbo.Tickers
            WHERE Category LIKE '%Common Stock%' AND Sector IS NOT NULL ORDER BY Ticker
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var tickers = new List<SharadarTicker>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            tickers.Add(new SharadarTicker(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetBoolean(5)));
        }
        return tickers;
    }

    /// <summary>Empresas que dejaron de cotizar porque otra las compró o absorbió.</summary>
    public async Task<IReadOnlySet<string>> GetAcquiredAsync(CancellationToken ct = default)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct).ConfigureAwait(false);
        await using var command = new SqlCommand(
            "SELECT DISTINCT Ticker FROM dbo.Actions WHERE Action IN ('acquisitionby', 'mergerto')", connection);
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var tickers = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            tickers.Add(reader.GetString(0));
        }
        return tickers;
    }

    /// <summary>
    /// Velas hasta <paramref name="to"/>, por símbolo y fecha. Omite los símbolos que nunca negociaron
    /// <paramref name="minDollarVolume"/> en un día: su promedio tampoco puede alcanzarlo.
    /// </summary>
    public IAsyncEnumerable<SharadarPrice> ReadPricesAsync(DateOnly to, double minDollarVolume, CancellationToken ct = default)
        => ReadAsync(
            """
            Ticker IN (SELECT Ticker FROM dbo.Prices WHERE Date <= @to GROUP BY Ticker HAVING MAX([Close] * Volume) >= @min)
            """, to, new SqlParameter("@min", SqlDbType.Float) { Value = minDollarVolume }, ct);

    /// <summary>Velas de un solo símbolo hasta <paramref name="to"/>.</summary>
    public IAsyncEnumerable<SharadarPrice> ReadPricesAsync(string ticker, DateOnly to, CancellationToken ct = default)
        => ReadAsync("Ticker = @ticker", to, new SqlParameter("@ticker", SqlDbType.VarChar, 20) { Value = ticker }, ct);

    private async IAsyncEnumerable<SharadarPrice> ReadAsync(
        string filter, DateOnly to, SqlParameter parameter, [EnumeratorCancellation] CancellationToken ct)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct).ConfigureAwait(false);
        await using var command = new SqlCommand(
            $"""
            SELECT Ticker, Date, [Open], High, Low, [Close], Volume, CloseAdj, CloseUnadj FROM dbo.Prices
            WHERE Date <= @to AND {filter} ORDER BY Ticker, Date
            """, connection) { CommandTimeout = 0 };
        command.Parameters.Add("@to", SqlDbType.Date).Value = to.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add(parameter);
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            yield return new SharadarPrice(reader.GetString(0), DateOnly.FromDateTime(reader.GetDateTime(1)), reader.GetFloat(2),
                reader.GetFloat(3), reader.GetFloat(4), reader.GetFloat(5), reader.GetDouble(6), reader.GetFloat(7), reader.GetFloat(8));
        }
    }

    private static string[] Files(string folder, string table)
    {
        var files = Directory.EnumerateFiles(folder, table + "*")
            .Where(f => f.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        return files.Length > 0 ? files : throw new FileNotFoundException($"No hay archivos {table}*.csv ni {table}*.zip en {folder}.");
    }

    private static async IAsyncEnumerable<T> Concat<T>(IEnumerable<string> files, Func<string, IAsyncEnumerable<T>> read)
    {
        foreach (var file in files)
        {
            await foreach (var item in read(file).ConfigureAwait(false))
            {
                yield return item;
            }
        }
    }

    private static async Task<long> CopyAsync<T>(SqlConnection connection, string table, Type[] types, IAsyncEnumerable<T> items,
        Func<T, object?[]> toRow, Action<long>? saved, CancellationToken ct)
    {
        using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.TableLock, null)
        {
            DestinationTableName = table,
            BulkCopyTimeout = 0,
        };
        using var rows = new DataTable();
        foreach (var type in types)
        {
            rows.Columns.Add(null, type);
        }
        long total = 0;
        await foreach (var item in items.WithCancellation(ct).ConfigureAwait(false))
        {
            rows.Rows.Add(toRow(item));
            if (rows.Rows.Count == BatchSize)
            {
                await FlushAsync().ConfigureAwait(false);
            }
        }
        await FlushAsync().ConfigureAwait(false);
        return total;

        async Task FlushAsync()
        {
            if (rows.Rows.Count == 0)
            {
                return;
            }
            await bulk.WriteToServerAsync(rows, ct).ConfigureAwait(false);
            total += rows.Rows.Count;
            rows.Clear();
            if (total % 1_000_000 == 0)
            {
                saved?.Invoke(total);
            }
        }
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 0 };
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
