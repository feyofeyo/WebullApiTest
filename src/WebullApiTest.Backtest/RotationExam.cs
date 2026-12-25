namespace WebullApiTest.Backtest;

public sealed record YearlyReturn(int Year, double Strategy, double Benchmark);

public sealed record RotationExamResult(
    RotationResult Result, IReadOnlyList<YearlyReturn> Years, double RandomMedian, double RandomTop, IReadOnlyList<Criterion> Criteria)
{
    public bool Passed => Criteria.All(c => c.Passed);
}

/// <summary>Criterio del examen de la segunda búsqueda, con costo de 0.30% (docs/busqueda-2.md).</summary>
public static class RotationExam
{
    private const int RandomPortfolios = 1000;

    /// <param name="search">Variantes y datos.</param>
    /// <param name="rule">La variante que pasó la búsqueda.</param>
    /// <param name="randomPick">Elección al azar con los mismos límites, para una revisión con el mercado fuerte.</param>
    /// <param name="history">Calendario y SPY.</param>
    /// <param name="from">Fecha de la primera revisión.</param>
    /// <param name="to">Última fecha.</param>
    public static RotationExamResult Run(RotationSearch search, RotationRule rule, Func<int, Random, IReadOnlyList<PriceSeries>> randomPick,
        MarketHistory history, DateOnly from, DateOnly to)
    {
        var result = search.Run(rule, from, to);
        var end = result.From + result.HighCost.Equity.Count - 1;
        var random = Enumerable.Range(0, RandomPortfolios).AsParallel().Select(seed =>
        {
            var generator = new Random(seed);
            // Mismas fechas: solo invierte cuando la variante también lo hace.
            var other = rule with { Pick = i => rule.Pick(i).Count == 0 ? [] : randomPick(i, generator) };
            return Rotation.Run(other, result.From, end, Evaluation.HighCost).TotalReturn;
        }).Order().ToList();
        var top = random[(int)(RandomPortfolios * 0.95)];

        var years = Years(history, result);
        var rest = years.Where(y => y != years.MaxBy(x => x.Strategy - x.Benchmark)).ToList();
        var strategyRest = rest.Aggregate(1.0, (total, y) => total * (1 + y.Strategy)) - 1;
        var benchmarkRest = rest.Aggregate(1.0, (total, y) => total * (1 + y.Benchmark)) - 1;
        Criterion[] criteria =
        [
            new("1. Gana más que SPY", result.BeatsBenchmark, $"{result.HighCost.TotalReturn:P1} contra {result.Benchmark.TotalReturn:P1}"),
            new("2. Su mayor caída no supera la de SPY", result.HighCost.MaxDrawdown >= result.Benchmark.MaxDrawdown,
                $"{result.HighCost.MaxDrawdown:P1} contra {result.Benchmark.MaxDrawdown:P1}"),
            new("3. Gana más que SPY sin su mejor año", strategyRest > benchmarkRest, $"{strategyRest:P1} contra {benchmarkRest:P1}"),
            new("4. Supera al 95% de las carteras al azar", result.HighCost.TotalReturn > top, $"{result.HighCost.TotalReturn:P1} contra {top:P1}"),
        ];
        return new RotationExamResult(result, years, random[RandomPortfolios / 2], top, criteria);
    }

    internal static IReadOnlyList<YearlyReturn> Years(MarketHistory history, RotationResult result)
    {
        var years = new List<YearlyReturn>();
        var start = 0;
        for (var i = 1; i < result.HighCost.Equity.Count; i++)
        {
            var year = history.Benchmark[result.From + i].Date.Year;
            if (i == result.HighCost.Equity.Count - 1 || history.Benchmark[result.From + i + 1].Date.Year != year)
            {
                years.Add(new YearlyReturn(year, (result.HighCost.Equity[i] / result.HighCost.Equity[start]) - 1,
                    (result.Benchmark.Equity[i] / result.Benchmark.Equity[start]) - 1));
                start = i;
            }
        }
        return years;
    }
}
