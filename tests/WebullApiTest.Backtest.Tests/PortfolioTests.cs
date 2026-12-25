using WebullApiTest.Data;

using static WebullApiTest.Backtest.Tests.ReboundStrategyTests;

namespace WebullApiTest.Backtest.Tests;

public class PortfolioTests
{
    private static readonly ReboundOptions Small = new() { TrendSessions = 3, MinHistory = 6, DollarVolumeSessions = 2, MinSectorPeers = 2, MaxSessions = 2 };
    private static readonly double[] Weak = [10, 10, 10, 10, 10, 9, 9, 9, 18];
    private static readonly double[] Flat100 = [100, 100, 100, 100, 100, 100, 100, 100, 100];

    [Fact]
    public void Invierte_el_diez_por_ciento_y_descuenta_el_costo()
    {
        // Señal en la sesión 5, compra a 80 en la 6 y venta a 84 (+5%) al cierre de la 7.
        var strategy = Strategy(("A", [100, 100, 100, 100, 100, 80, 80, 84, 84]));
        var result = Portfolio.Run(strategy, 5, 7, 0.01, idleInBenchmark: false);

        Assert.Equal(0.04, Assert.Single(result.Trades), 6);
        Assert.Equal([1, 1, 1.004], result.Equity.Select(e => Math.Round(e, 6)));
    }

    [Fact]
    public void El_dinero_sin_usar_puede_seguir_a_SPY()
    {
        var strategy = new ReboundStrategy(Build([10, 10, 10, 10, 10, 9, 18]), Small);
        Assert.Equal(1, Portfolio.Run(strategy, 5, 6, 0, idleInBenchmark: true).TotalReturn, 6);
        Assert.Equal(1, Portfolio.BuyAndHold(strategy.History, 5, 6).TotalReturn, 6);
    }

    [Fact]
    public void Compra_como_maximo_dos_por_sector_empezando_por_la_que_mas_cayo()
    {
        static double[] Drop(double to) => [100, 100, 100, 100, 100, to, to, to, to];
        var strategy = Strategy(("A", Drop(75)), ("B", Drop(70)), ("C", Drop(65)));
        Assert.Equal(["C", "B", "A"], strategy.Signals(5).Select(s => s.Series.Symbol));
        Assert.Equal(2, Portfolio.Run(strategy, 5, 7, 0, idleInBenchmark: false).Trades.Count);
    }

    [Fact]
    public void Mide_la_mayor_caida() => Assert.Equal(-0.5, PortfolioResult.Drawdown([1, 2, 1.5, 1, 3, 2]), 6);

    [Theory]
    [InlineData(0.485, 1.3, true)]   // Cae 51.5%: dentro de los 2 puntos de tolerancia.
    [InlineData(0.475, 1.3, false)]  // Cae 52.5%.
    [InlineData(0.6, 1.2, false)]    // Gana lo mismo que SPY.
    public void Debe_ganar_mas_que_SPY_sin_caer_mas_de_dos_puntos_extra(double low, double end, bool expected)
        => Assert.Equal(expected, Evaluation.BeatsBenchmark(new([1, low, end], []), new([1, 0.5, 1.2], [])));

    [Fact]
    public void La_ventaja_se_mide_contra_todas_las_elegibles_del_dia()
    {
        // 6 elegibles: la señal gana 5% y las otras cinco, nada.
        var month = Assert.Single(Evaluation.MonthlyEdges(Strategy(("A", [100, 100, 100, 100, 100, 80, 80, 84, 84])), 5, 5));
        Assert.Equal(1, month.Signals);
        Assert.Equal(0.049, month.SignalReturn, 6);
        Assert.Equal(0.05 * 5 / 6, month.Edge, 6);
    }

    [Fact]
    public void El_limite_inferior_refleja_la_dispersion()
    {
        Assert.Equal(0.02, Evaluation.LowerBound([.. Enumerable.Repeat(0.02, 12)]), 9);
        var spread = Evaluation.LowerBound([.. Enumerable.Range(0, 60).Select(i => i % 7 < 4 ? 0.05 : -0.04)]);
        Assert.InRange(spread, -0.01, 0.0113);
    }

    [Fact]
    public void Ajusta_por_dividendos_los_precios_pero_no_el_volumen()
    {
        var bar = HistoryLoader.ToBar(new SharadarPrice("A", Day(0), 10, 12, 8, 10, 1000, 5, 40));
        Assert.Equal(new Bar(Day(0), 5, 6, 4, 5, 40, 10_000), bar);
    }

    private static ReboundStrategy Strategy(params (string, double[])[] falling)
        => new(Build(Weak, [.. falling, ("V", Flat100), ("W", Flat100), ("X", Flat100), ("Y", Flat100), ("Z", Flat100)]), Small);
}
