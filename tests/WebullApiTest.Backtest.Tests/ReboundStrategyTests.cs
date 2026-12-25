namespace WebullApiTest.Backtest.Tests;

public class ReboundStrategyTests
{
    private static readonly ReboundOptions Small = new() { TrendSessions = 3, MinHistory = 6, DollarVolumeSessions = 2, MinSectorPeers = 2, MaxSessions = 4 };

    [Fact]
    public void Solo_hay_señal_si_cae_mas_que_su_sector_con_el_mercado_debil()
    {
        // Todas planas salvo A (-14%) y B (-9%) en la última sesión.
        double[] flat = [100, 100, 100, 100, 100, 100];
        var falling = Build([10, 10, 10, 10, 10, 9], ("A", [.. flat[..5], 86]), ("B", [.. flat[..5], 91]), ("C", flat), ("D", flat));
        var signal = Assert.Single(new ReboundStrategy(falling, Small).Signals(5));
        Assert.Equal("A", signal.Series.Symbol);
        Assert.Equal(-0.14 + (0.09 / 3), signal.Relative, 5);

        var rising = Build([10, 10, 10, 10, 10, 11], ("A", [.. flat[..5], 86]), ("B", flat), ("C", flat), ("D", flat));
        Assert.Empty(new ReboundStrategy(rising, Small).Signals(5));
    }

    [Fact]
    public void Exige_empresas_suficientes_precio_real_volumen_e_historial()
    {
        double[] flat = [100, 100, 100, 100, 100, 100], drop = [100, 100, 100, 100, 100, 80], weak = [10, 10, 10, 10, 10, 9];
        Assert.Empty(new ReboundStrategy(Build(weak, ("A", drop), ("B", flat)), Small).Signals(5));

        var history = Build(weak, ("B", flat), ("C", flat), ("D", flat));
        history.Add("BARATA", "S", false, Bars(drop).Select(b => b with { RawClose = 4.99 }));
        history.Add("ILIQUIDA", "S", false, Bars(drop).Select(b => b with { DollarVolume = 19_000_000 }));
        history.Add("HUECO", "S", false, Bars(drop).Where((_, i) => i != 2));
        Assert.Empty(new ReboundStrategy(history, Small).Signals(5));
        Assert.Equal(["B", "C", "D"], new ReboundStrategy(history, Small).Eligible(5).Select(s => s.Symbol));
    }

    [Fact]
    public void Vende_en_la_meta_o_en_la_apertura_si_abre_por_encima()
    {
        Assert.Equal((2, 110), Exit([Flat(100), Flat(100), new(default, 105, 112, 104, 108, 0, 0)]));
        Assert.Equal((2, 115), Exit([Flat(100), Flat(100), new(default, 115, 118, 111, 112, 0, 0)]));
        // El mismo día de la compra también cuenta.
        Assert.Equal((1, 110), Exit([Flat(100), new(default, 100, 111, 99, 100, 0, 0)]));
    }

    [Fact]
    public void Vende_al_cierre_de_la_ultima_sesion_contando_la_de_compra()
        => Assert.Equal((4, 97), Exit([Flat(100), Flat(100), Flat(99), Flat(98), Flat(97), Flat(200)]));

    [Theory]
    [InlineData(true, 63)]
    [InlineData(false, 90)]
    public void Al_dejar_de_cotizar_sale_al_ultimo_precio_con_perdida_si_no_la_compraron(bool lost, double expected)
        => Assert.Equal((3, expected), Exit([Flat(100), Flat(100), Flat(90)], sessions: 6, lost));

    [Fact]
    public void Sin_venta_si_los_datos_terminan_y_sin_operacion_si_no_abre()
    {
        Assert.Null(Exit([Flat(100), Flat(100), Flat(90)]).Session);
        var history = Build([1, 1, 1], ("A", [100]));
        Assert.Null(new ReboundStrategy(history, Small).Simulate(history.Series[0], 0));
    }

    [Fact]
    public void Una_suspension_no_cuenta_como_salida_de_bolsa()
    {
        var history = Build([1, 1, 1, 1, 1, 1, 1]);
        history.Add("A", "S", true, Bars([100, 100, 100, 100, 100, 95, 90]).Where((_, i) => i is not (3 or 4)));
        var trade = new ReboundStrategy(history, Small).Simulate(history.Series[0], 0);
        Assert.Equal((5, 95), (trade!.Value.Exit, trade.Value.ExitPrice));
    }

    private static (int? Session, double Price) Exit(Bar[] bars, int? sessions = null, bool lost = false)
    {
        var history = Build([.. Enumerable.Repeat(1.0, sessions ?? bars.Length)]);
        history.Add("A", "S", lost, bars.Select((b, i) => b with { Date = Day(i) }));
        var trade = new ReboundStrategy(history, Small).Simulate(history.Series[0], 0)!.Value;
        return (trade.Exit, Math.Round(trade.ExitPrice, 6));
    }

    internal static Bar Flat(double price) => new(default, price, price, price, price, price, 0);

    internal static DateOnly Day(int i) => new DateOnly(2020, 1, 1).AddDays(i);

    internal static IEnumerable<Bar> Bars(IEnumerable<double> closes)
        => closes.Select((c, i) => new Bar(Day(i), c, c, c, c, c, 50_000_000));

    internal static MarketHistory Build(double[] benchmark, params (string Symbol, double[] Closes)[] series)
    {
        var history = new MarketHistory([.. Bars(benchmark)]);
        foreach (var (symbol, closes) in series)
        {
            history.Add(symbol, "S", false, Bars(closes));
        }
        return history;
    }
}
