namespace WebullApiTest.Backtest;

/// <summary>Ventaja media de las señales de un mes sobre comprar cualquier elegible (o líder) el mismo día.</summary>
public sealed record MonthlyEdge(int Year, int Month, int Signals, double SignalReturn, double Edge);

public sealed record Criterion(string Name, bool Passed, string Detail);

public sealed record EvaluationResult(
    DateOnly From, DateOnly To, int WeakSessions, IReadOnlyList<MonthlyEdge> Months, double Edge, double EdgeLowerBound,
    PortfolioResult Alone, PortfolioResult WithBenchmark, PortfolioResult WithBenchmarkHighCost, PortfolioResult Benchmark,
    IReadOnlyList<Criterion> Criteria)
{
    public bool Passed => Criteria.All(c => c.Passed);
}

/// <summary>Criterio de aprobación de la Estrategia 1, fijado antes de ver los datos completos (docs/estrategias.md).</summary>
public static class Evaluation
{
    public const double Cost = 0.001;
    public const double HighCost = 0.003;
    public const double MinEdge = 0.005;
    public const double DrawdownTolerance = 0.02;
    private const int Resamples = 10_000;
    private const int BlockMonths = 3;

    /// <summary>Evalúa las señales entre las dos fechas. Null si en ellas no hay señales.</summary>
    /// <param name="signals">Señales por sesión ya guardadas. Null para calcularlas.</param>
    public static EvaluationResult? Run(
        ReboundStrategy strategy, DateOnly from, DateOnly to, Func<int, IReadOnlyList<Signal>>? signals = null)
    {
        var dates = strategy.History.Benchmark.Select(b => b.Date).ToList();
        var first = Math.Max(strategy.FirstSession, dates.FindIndex(d => d >= from));
        var last = dates.FindLastIndex(d => d <= to);
        if (last <= first || dates[last] < from)
        {
            return null;
        }
        var months = MonthlyEdges(strategy, first, last, signals);
        if (months.Count == 0)
        {
            return null;
        }

        var edge = months.Average(m => m.Edge);
        var lower = LowerBound([.. months.Select(m => m.Edge)]);
        var years = months.Select(m => m.Year).Distinct().ToList();
        var worstWithoutYear = years.Count > 1
            ? years.Min(y => months.Where(m => m.Year != y).Average(m => m.Edge))
            : double.NaN;
        var highCostEdge = edge - (HighCost - Cost);

        var alone = Portfolio.Run(strategy, first, last, Cost, idleInBenchmark: false, signals);
        var combined = Portfolio.Run(strategy, first, last, Cost, idleInBenchmark: true, signals);
        var combinedHighCost = Portfolio.Run(strategy, first, last, HighCost, idleInBenchmark: true, signals);
        var benchmark = Portfolio.BuyAndHold(strategy.History, first, last);

        Criterion[] criteria =
        [
            new("1. Ventaja de al menos 0.5 puntos, con el límite inferior sobre cero", edge >= MinEdge && lower > 0,
                $"{edge:P2}, límite inferior {lower:P2}"),
            new("2. Sigue positiva sin el mejor año", worstWithoutYear > 0,
                double.IsNaN(worstWithoutYear) ? "solo hay un año con señales" : $"{worstWithoutYear:P2}"),
            new("3. Sigue positiva con costo de 0.30%", highCostEdge > 0, $"{highCostEdge:P2}"),
            new("4. Con el resto en SPY gana más que SPY, también con costo de 0.30%, y su caída no lo supera por más de 2 puntos",
                BeatsBenchmark(combined, benchmark) && BeatsBenchmark(combinedHighCost, benchmark),
                $"{combined.TotalReturn:P1} y {combinedHighCost.TotalReturn:P1} contra {benchmark.TotalReturn:P1}; "
                + $"caída {combined.MaxDrawdown:P1} y {combinedHighCost.MaxDrawdown:P1} contra {benchmark.MaxDrawdown:P1}"),
        ];
        return new EvaluationResult(dates[first], dates[last], Enumerable.Range(first, last - first + 1).Count(strategy.IsWeak),
            months, edge, lower, alone, combined, combinedHighCost, benchmark, criteria);
    }

    internal static bool BeatsBenchmark(PortfolioResult portfolio, PortfolioResult benchmark)
        => portfolio.TotalReturn > benchmark.TotalReturn && portfolio.MaxDrawdown >= benchmark.MaxDrawdown - DrawdownTolerance;

    /// <summary>Ventaja por mes de la señal. No cuenta las operaciones que siguen abiertas al terminar los datos.</summary>
    internal static IReadOnlyList<MonthlyEdge> MonthlyEdges(
        ReboundStrategy strategy, int first, int last, Func<int, IReadOnlyList<Signal>>? source = null)
    {
        source ??= strategy.Signals;
        var days = Enumerable.Range(first, last - first + 1).AsParallel().AsOrdered().Select(i =>
        {
            var signals = Returns(strategy, source(i).Select(s => s.Series), i);
            var all = signals.Count > 0 ? Returns(strategy, strategy.Eligible(i).Where(s => strategy.CanBuy(s, i)), i).DefaultIfEmpty().Average() : 0;
            return (Date: strategy.History.Benchmark[i].Date, Signals: signals, Base: all);
        }).Where(d => d.Signals.Count > 0).ToList();

        return [.. days.GroupBy(d => (d.Date.Year, d.Date.Month)).Select(g => new MonthlyEdge(
            g.Key.Year, g.Key.Month, g.Sum(d => d.Signals.Count),
            g.SelectMany(d => d.Signals).Average(),
            g.SelectMany(d => d.Signals.Select(r => r - d.Base)).Average()))];
    }

    /// <summary>
    /// Límite inferior del intervalo de confianza del 90% (percentil 5) de la media, remuestreando bloques de 3 meses
    /// consecutivos porque las operaciones de meses vecinos se traslapan.
    /// </summary>
    internal static double LowerBound(IReadOnlyList<double> values)
    {
        var random = new Random(1);
        var means = new double[Resamples];
        for (var n = 0; n < Resamples; n++)
        {
            double sum = 0;
            for (var k = 0; k < values.Count;)
            {
                var start = random.Next(values.Count);
                for (var b = 0; b < BlockMonths && k < values.Count; b++, k++)
                {
                    sum += values[(start + b) % values.Count];
                }
            }
            means[n] = sum / values.Count;
        }
        Array.Sort(means);
        return means[(int)(Resamples * 0.05)];
    }

    private static List<double> Returns(ReboundStrategy strategy, IEnumerable<PriceSeries> series, int signal)
        => [.. series.Select(s => strategy.Simulate(s, signal)).Where(t => t is { Exit: not null }).Select(t => t!.Value.GrossReturn - Cost)];
}
