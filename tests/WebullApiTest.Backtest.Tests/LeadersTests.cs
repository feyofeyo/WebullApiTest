using WebullApiTest.Data;

using static WebullApiTest.Backtest.Tests.ReboundStrategyTests;

namespace WebullApiTest.Backtest.Tests;

public class LeadersTests
{
    private static readonly ReboundOptions Small = new()
    {
        TrendSessions = 3, MinHistory = 6, DollarVolumeSessions = 2, MinSectorPeers = 2, MaxSessions = 2, Leaders = 1, LeaderSessions = 10,
    };

    // 40 sesiones desde el 1 de enero de 2020: febrero empieza en la 31.
    private static readonly double[] Weak = [.. Enumerable.Range(0, 40).Select(i => 100.0 - i)];

    [Fact]
    public void Solo_compra_lideres_y_las_elige_con_los_meses_anteriores()
    {
        var history = Build(Weak);
        // A opera más en enero; B, desde el primer día de febrero. Las dos caen el día 35.
        Add(history, "A", i => i < 31 ? 90e6 : 30e6, 35);
        Add(history, "B", i => i < 31 ? 30e6 : 900e6, 35);
        Add(history, "C", _ => 25e6);
        Add(history, "D", _ => 25e6);
        Add(history, "GOOG", _ => 5000e6, 35); // Repetida: nunca es líder.

        Assert.Equal("A", Assert.Single(new ReboundStrategy(history, Small).Signals(35)).Series.Symbol);
        Assert.Equal(3, new ReboundStrategy(history, Small with { Leaders = null }).Signals(35).Count);
    }

    [Fact]
    public void La_cuenta_puede_usar_señales_guardadas_y_muestra_lo_abierto()
    {
        var history = Build(Weak);
        Add(history, "A", _ => 90e6);
        var strategy = new ReboundStrategy(history, Small);
        var signal = new Signal(history.Series[0], -0.2);
        var result = Portfolio.Run(strategy, 30, 36, 0, idleInBenchmark: false, i => i is 31 or 35 ? [signal] : []);

        Assert.Empty(strategy.Signals(31));
        Assert.Equal([(32, 33), (36, 37)], result.Positions.Select(p => (p.Trade.Entry, p.Trade.Exit!.Value)));
        Assert.Single(result.Trades); // La segunda sale después del final.
    }

    [Fact]
    public void Agrupa_los_sectores_de_Webull()
    {
        Assert.Equal("Technology", WebullSectors.Find(new Stock("MSFT", "", "1", "Software & IT Services")));
        Assert.Equal("Communication Services", WebullSectors.Find(new Stock("GOOGL", "", "1", "Software & IT Services")));
        Assert.Null(WebullSectors.Find(new Stock("X", "", "1", "Sector nuevo")));
        Assert.Null(WebullSectors.Find(new Stock("SPY", "")));
    }

    private static void Add(MarketHistory history, string symbol, Func<int, double> volume, int? drop = null)
        => history.Add(symbol, "S", false, Bars(Enumerable.Range(0, 40).Select(i => i >= drop ? 70.0 : 100.0))
            .Select((b, i) => b with { DollarVolume = volume(i) }));
}
