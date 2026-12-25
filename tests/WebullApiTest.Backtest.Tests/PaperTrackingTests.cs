using Microsoft.Data.SqlClient;

using WebullApiTest.Data;
using WebullApiTest.Data.Tests;

namespace WebullApiTest.Backtest.Tests;

/// <summary>Necesita SQL Server (variable <c>WEBULL_TEST_SQL</c>). Crea y borra su propia base temporal.</summary>
public sealed class PaperTrackingTests : IAsyncLifetime
{
    private const int Before = 30; // Incluye el 1 de diciembre, cuando se eligen las líderes.
    private static readonly ReboundOptions Small = new()
    {
        TrendSessions = 3, MinHistory = 6, DollarVolumeSessions = 2, MinSectorPeers = 2, MaxSessions = 3, Leaders = 5,
    };

    private readonly string _database = "WebullApiTest_pruebas_" + Guid.NewGuid().ToString("N");
    private PaperStore _store = null!;

    public async Task InitializeAsync()
    {
        if (SqlFactAttribute.Server is not null)
        {
            _store = new PaperStore(new SqlConnectionStringBuilder(SqlFactAttribute.Server) { InitialCatalog = _database }.ConnectionString);
            await _store.InitializeAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (SqlFactAttribute.Server is null)
        {
            return;
        }
        SqlConnection.ClearAllPools();
        await using var connection = new SqlConnection(SqlFactAttribute.Server);
        await connection.OpenAsync();
        await using var drop = new SqlCommand(
            $"IF DB_ID('{_database}') IS NOT NULL BEGIN ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]; END", connection);
        await drop.ExecuteNonQueryAsync();
    }

    [SqlFact]
    public async Task Las_señales_guardadas_no_cambian_aunque_se_corrijan_las_velas()
    {
        var tracking = await UpdateAsync(1, drop: 80);
        Assert.Equal("A", Assert.Single(tracking.NextPurchases([])).Series.Symbol);
        Assert.Null(tracking.Evaluate());

        // Dos sesiones después las velas ya no muestran la caída: la señal guardada sigue contando.
        await _store.InitializeAsync(); // Repetible.
        tracking = await UpdateAsync(3, drop: 100);
        Assert.Empty(tracking.Strategy.Signals(Before));
        var position = Assert.Single(tracking.Run(0, idleInBenchmark: false).Positions);
        Assert.Equal((Before + 1, true), (position.Trade.Entry, tracking.IsOpen(position)));
        Assert.Empty(tracking.NextPurchases([position]));

        tracking = await UpdateAsync(4, drop: 100);
        Assert.False(tracking.IsOpen(Assert.Single(tracking.Run(0, idleInBenchmark: false).Positions)));
        Assert.NotNull(tracking.Evaluate());
        Assert.Equal(4, (await _store.GetSessionsAsync()).Count);
    }

    [SqlFact]
    public async Task No_guarda_una_sesion_con_la_descarga_incompleta()
    {
        var tracking = new PaperTracking(_store, new ReboundStrategy(History(3, 80, skipLast: true), Small));
        Assert.Equal(PaperTracking.Start.AddDays(2), await tracking.UpdateAsync());
        Assert.Equal(Before + 1, tracking.Last);
        Assert.Equal(2, (await _store.GetSessionsAsync()).Count);
    }

    private async Task<PaperTracking> UpdateAsync(int sessions, double drop)
    {
        var tracking = new PaperTracking(_store, new ReboundStrategy(History(sessions, drop), Small));
        Assert.Null(await tracking.UpdateAsync());
        return tracking;
    }

    /// <summary>Mercado a la baja; A pasa a valer <paramref name="drop"/> desde la sesión de inicio.</summary>
    private static MarketHistory History(int sessions, double drop, bool skipLast = false)
    {
        var count = Before + sessions;
        var history = new MarketHistory([.. Enumerable.Range(0, count).Select(i => Bar(i, 100 - i))]);
        foreach (var symbol in new[] { "A", "B", "C", "D" })
        {
            var length = skipLast && symbol != "A" ? count - 1 : count;
            history.Add(symbol, "S", false, Enumerable.Range(0, length).Select(i => Bar(i, symbol == "A" && i >= Before ? drop : 100)));
        }
        return history;
    }

    private static Bar Bar(int i, double price)
        => new(PaperTracking.Start.AddDays(i - Before), price, price, price, price, price, 50_000_000);
}
