using static WebullApiTest.Backtest.Tests.ReboundStrategyTests;

namespace WebullApiTest.Backtest.Tests;

public class RotationTests
{
    [Fact]
    public void Reparte_en_partes_iguales_compra_en_la_apertura_siguiente_y_cobra_el_costo()
    {
        var history = Build([1, 1, 1, 1], ("A", [100, 100, 200, 200]), ("B", [100, 100, 100, 100]));
        var result = Run(history, slots: 2, cost: 0, reviews: [0], _ => [.. history.Series]);
        Assert.Equal([1, 1, 1.5, 1.5], result.Equity.Select(e => Math.Round(e, 6)));

        // Con 1% de costo se invierte 99% y se paga la mitad del costo al comprar.
        var costly = Run(history, slots: 2, cost: 0.01, reviews: [0], _ => [.. history.Series]);
        Assert.Equal(1 - (0.99 * 0.005), costly.Equity[1], 6);
    }

    [Fact]
    public void Vende_lo_que_sale_y_vuelve_a_partes_iguales()
    {
        var history = Build([1, 1, 1, 1, 1], ("A", [100, 100, 200, 200, 400]), ("B", [100, 100, 100, 100, 200]), ("C", [10, 10, 10, 10, 10]));
        var (a, b, c) = (history.Series[0], history.Series[1], history.Series[2]);
        // Tras la segunda revisión quedan 0.75 en B y 0.75 en C: B se duplica.
        var result = Run(history, slots: 2, cost: 0, reviews: [0, 2], i => i == 0 ? [a, b] : [b, c]);
        Assert.Equal([1, 1, 1.5, 1.5, 2.25], result.Equity.Select(e => Math.Round(e, 6)));

        // Sin candidatas, todo a efectivo.
        Assert.Equal(1.5, Run(history, 2, 0, [0, 2], i => i == 0 ? [a, b] : []).Equity[^1], 6);
    }

    [Theory]
    [InlineData(true, 0.7)]
    [InlineData(false, 1)]
    public void Al_salir_de_bolsa_queda_en_efectivo(bool lost, double expected)
    {
        var history = Build([1, 1, 1, 1]);
        history.Add("A", "S", lost, Bars([100, 100]));
        Assert.Equal(expected, Run(history, 1, 0, [0], _ => [.. history.Series]).Equity[^1], 6);
    }

    [Fact]
    public void Una_suspendida_se_conserva_sin_dejar_efectivo_negativo()
    {
        var history = Build([1, 1, 1, 1, 1], ("B", [100, 100, 100, 100, 100]));
        history.Add("A", "S", false, Bars([100, 100, 100, 100, 50]).Where((_, i) => i != 3));
        // En la segunda revisión A no cotiza: no se puede vender y cae a la mitad después.
        var result = Run(history, 2, 0, [0, 2], i => i == 0 ? [.. history.Series] : [history.Series[0]]);
        Assert.Equal(0.75, result.Equity[^1], 6);
    }

    [Fact]
    public void Genera_doce_variantes_y_A_sale_del_mercado_bajo_la_media()
    {
        // SPY sube 250 sesiones y luego cae 1% diario.
        double[] closes = [.. Enumerable.Range(0, 250).Select(i => 100.0 + i), .. Enumerable.Range(1, 150).Select(i => 349 * Math.Pow(0.99, i))];
        var history = Build(closes);
        var search = new RotationSearch(history, [history.Place("X", "X", false, Bars(closes))!]);
        Assert.Equal(12, search.Rules.Count);

        var rule = search.Rules.Single(r => r.Name == "SPY sobre media de 100, semanal");
        Assert.All(rule.Reviews, i => Assert.Equal(DayOfWeek.Sunday, Day(i).DayOfWeek)); // El calendario de prueba incluye fines de semana.
        Assert.Single(rule.Pick(200));
        Assert.Empty(rule.Pick(380));
        var result = search.Run(rule, Day(0), Day(399));
        Assert.True(result.HighCost.MaxDrawdown > -0.4 && result.Benchmark.MaxDrawdown < -0.7);
    }

    [Fact]
    public void Impulso_ordena_por_alza_sin_el_ultimo_mes_y_limita_por_sector()
    {
        var history = Build([.. Enumerable.Range(0, 300).Select(i => 100.0 + i)]);
        // S0 a S9 suben cada vez más, todas del mismo sector; T solo sube en el último mes, que no cuenta.
        for (var k = 0; k < 10; k++)
        {
            history.Add($"S{k}", "S", false, Bars(Enumerable.Range(0, 300).Select(i => 100 * Math.Pow(1 + (k * 0.0002), i))));
        }
        history.Add("T", "T", false, Bars(Enumerable.Range(0, 300).Select(i => i < 285 ? 100.0 : 300)));
        history.Add("BARATA", "U", false, Bars(Enumerable.Range(0, 300).Select(i => 1 + (i / 100.0))));
        var search = new RotationSearch(history, [history.Series[0]]);
        var picks = search.Rules.Single(r => r.Name == "10 acciones, alza de 6 meses").Pick(290);
        Assert.Equal(["S9", "S8", "T"], picks.Select(p => p.Symbol));
    }

    [Fact]
    public void Elegible_coincide_con_la_Estrategia_1()
    {
        var weak = Enumerable.Range(0, 260).Select(i => 300.0 - i).ToArray();
        var history = Build(weak, ("A", weak));
        history.Add("HUECO", "S", false, Bars(weak).Where((_, i) => i != 100));
        history.Add("NUEVA", "S", false, Bars(weak).Skip(45));
        history.Add("ILIQUIDA", "S", false, Bars(weak).Select(b => b with { DollarVolume = 1 }));
        var strategy = new ReboundStrategy(history);
        var search = new RotationSearch(history, [history.Series[0]]);
        for (var i = 199; i < 260; i++)
        {
            Assert.Equal(strategy.Eligible(i), history.Series.Where(s => search.IsEligible(s, i)));
        }
    }

    [Fact]
    public void Solo_pasa_una_variante_si_tres_de_su_familia_ganan()
    {
        static RotationResult Result(string family, double end, double score) => new(
            new RotationRule(family, "", 1, new HashSet<int>(), 0, _ => []), 0, new([1, end], []), new([1, end], []), new([1, 1.5], []), 0, score);
        Assert.Null(RotationSearch.Select([Result("A", 2, 9), Result("A", 2, 8), Result("A", 1, 1), Result("A", 1, 1)]));
        var winner = RotationSearch.Select([
            Result("A", 2, 9), Result("A", 1, 1), Result("A", 1, 1), Result("A", 1, 1),
            Result("B", 2, 3), Result("B", 2, 4), Result("B", 2, 2), Result("B", 1, 5)]);
        Assert.Equal(4, winner!.Score);
    }

    [Fact]
    public void El_examen_separa_por_año_y_compara_con_el_azar()
    {
        // 2020-01-01 en adelante. El fondo A sube el doble de rápido que SPY; B no se mueve.
        double[] spy = [.. Enumerable.Range(0, 800).Select(i => Math.Pow(1.0005, i))];
        var history = Build(spy);
        PriceSeries[] funds =
        [
            history.Place("A", "A", false, Bars(spy.Select(p => p * p)))!,
            history.Place("B", "B", false, Bars(spy.Select(_ => 1.0)))!,
        ];
        var search = new RotationSearch(history, funds);
        var rule = search.Rules.Single(r => r.Name == "2 ETF, alza de 6 meses") with { Slots = 1, Pick = _ => [funds[0]] };
        var exam = RotationExam.Run(search, rule, (_, random) => [funds[random.Next(2)]], history, Day(365), Day(799));

        Assert.Equal([2021, 2022], exam.Years.Select(y => y.Year));
        Assert.Equal(1 + exam.Result.HighCost.TotalReturn, exam.Years.Aggregate(1.0, (t, y) => t * (1 + y.Strategy)), 9);
        Assert.Equal(1 + exam.Result.Benchmark.TotalReturn, exam.Years.Aggregate(1.0, (t, y) => t * (1 + y.Benchmark)), 9);
        Assert.InRange(exam.RandomMedian, 0, exam.RandomTop);
        // SPY nunca cae en este ejemplo, así que el costo de la primera compra basta para incumplir el punto 2.
        Assert.Equal([true, false, true, true], exam.Criteria.Select(c => c.Passed));
        Assert.False(exam.Passed);
    }

    private static PortfolioResult Run(MarketHistory history, int slots, double cost, int[] reviews, Func<int, IReadOnlyList<PriceSeries>> pick)
        => Rotation.Run(new RotationRule("", "", slots, reviews.ToHashSet(), 0, pick), 0, history.Sessions - 1, cost);
}
