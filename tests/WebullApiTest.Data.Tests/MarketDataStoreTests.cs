using Microsoft.Data.SqlClient;

namespace WebullApiTest.Data.Tests;

/// <summary>
/// Pruebas contra un SQL Server real. Se omiten si no está definida la variable <c>WEBULL_TEST_SQL</c> con una cadena de
/// conexión sin base de datos (p. ej. <c>Server=.\SQLEXPRESS01;Integrated Security=true;TrustServerCertificate=true</c>).
/// Cada prueba crea y borra su propia base temporal.
/// </summary>
public sealed class MarketDataStoreTests : IAsyncLifetime
{
    private static readonly string? Server = Environment.GetEnvironmentVariable("WEBULL_TEST_SQL");
    private readonly string _database = "WebullApiTest_pruebas_" + Guid.NewGuid().ToString("N");
    private MarketDataStore _store = null!;

    public async Task InitializeAsync()
    {
        if (Server is not null)
        {
            _store = new MarketDataStore(new SqlConnectionStringBuilder(Server) { InitialCatalog = _database }.ConnectionString);
            await _store.InitializeAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (Server is null)
        {
            return;
        }
        SqlConnection.ClearAllPools();
        await using var connection = new SqlConnection(Server);
        await connection.OpenAsync();
        await using var drop = new SqlCommand(
            $"IF DB_ID('{_database}') IS NOT NULL BEGIN ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]; END", connection);
        await drop.ExecuteNonQueryAsync();
    }

    [SqlFact]
    public async Task SaveBarsAsync_no_duplica_y_actualiza()
    {
        await _store.InitializeAsync(); // Repetible.
        await _store.SaveBarsAsync([Bar("A", 1, 10), Bar("A", 2, 11)]);
        await _store.SaveBarsAsync([Bar("A", 1, 10), Bar("A", 2, 12), Bar("A", 3, 13)]);

        Assert.Equal([10m, 12m, 13m], (await _store.GetBarsAsync("A")).Select(b => b.Close));
        Assert.Equal(new DateOnly(2026, 1, 3), (await _store.GetLastDatesAsync())["A"]);
    }

    [SqlFact]
    public async Task SaveBarsAsync_reescala_lo_anterior_tras_un_split()
    {
        await _store.SaveBarsAsync([Bar("A", 1, 100), Bar("A", 2, 110), Bar("A", 3, 120), Bar("B", 1, 50)]);
        // Split 2:1: la API devuelve el historial desde el día 2 a la mitad.
        await _store.SaveBarsAsync([Bar("A", 2, 55), Bar("A", 3, 60), Bar("A", 4, 61)]);

        Assert.Equal([50m, 55m, 60m, 61m], (await _store.GetBarsAsync("A")).Select(b => b.Close));
        Assert.Equal(50m, Assert.Single(await _store.GetBarsAsync("B")).Close);
    }

    [SqlFact]
    public async Task GetGapsAsync_cuenta_solo_los_huecos_internos()
    {
        await _store.SaveBarsAsync([
            Bar("SPY", 1, 1), Bar("SPY", 2, 1), Bar("SPY", 3, 1), Bar("SPY", 4, 1),
            Bar("HUECO", 1, 1), Bar("HUECO", 4, 1),
            Bar("NUEVA", 3, 1), Bar("NUEVA", 4, 1)]);

        var gap = Assert.Single(await _store.GetGapsAsync("SPY"));
        Assert.Equal(("HUECO", 2), (gap.Key, gap.Value));
    }

    [SqlFact]
    public async Task SaveStocksAsync_actualiza_la_accion_existente()
    {
        await _store.SaveStocksAsync([new Stock("A", "Vieja")]);
        await _store.SaveStocksAsync([new Stock("A", "Nueva", "1", "Bancos", 5m), new Stock("SPY", "ETF")]);

        Assert.Equal([new Stock("A", "Nueva", "1", "Bancos", 5m), new Stock("SPY", "ETF")], await _store.GetStocksAsync());
    }

    private static DailyBar Bar(string symbol, int day, decimal price)
        => new(symbol, new DateOnly(2026, 1, day), price, price, price, price, 100);

    private sealed class SqlFactAttribute : FactAttribute
    {
        public SqlFactAttribute()
        {
            if (Server is null)
            {
                Skip = "Define WEBULL_TEST_SQL para probar contra SQL Server.";
            }
        }
    }
}
