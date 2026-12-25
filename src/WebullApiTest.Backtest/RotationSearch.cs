namespace WebullApiTest.Backtest;

public sealed record RotationResult(
    RotationRule Rule, int From, PortfolioResult LowCost, PortfolioResult HighCost, PortfolioResult Benchmark, double HighCostAnnual, double Score)
{
    public bool BeatsBenchmark => HighCost.TotalReturn > Benchmark.TotalReturn;
}

/// <summary>Las 12 variantes de la segunda búsqueda (docs/busqueda-2.md).</summary>
public sealed class RotationSearch
{
    private const int TrendSessions = 200;
    private const int SkippedMonth = 21;
    private const double MaxSectorShare = 0.20;

    private static readonly int[] Averages = [100, 200];
    private static readonly bool[] Frequencies = [true, false];
    private static readonly int[] Lookbacks = [126, 252];
    private static readonly int[] FundCounts = [2, 3];
    private static readonly int[] StockCounts = [10, 20];

    private readonly MarketHistory _history;
    private readonly IReadOnlyList<PriceSeries> _funds;
    private readonly PriceSeries _benchmark;
    private readonly ReboundOptions _eligibility = new();

    public RotationSearch(MarketHistory history, IReadOnlyList<PriceSeries> sectorFunds)
    {
        _history = history;
        _funds = sectorFunds;
        _benchmark = history.Place("SPY", "SPY", false, history.Benchmark)!;
        var weekly = Reviews((a, b) => a.AddDays(-(((int)a.DayOfWeek + 6) % 7)) != b.AddDays(-(((int)b.DayOfWeek + 6) % 7)));
        var monthly = Reviews((a, b) => a.Month != b.Month);
        Rules =
        [
            .. from average in Averages
               from weeks in Frequencies
               select new RotationRule("A", $"SPY sobre media de {average}, {(weeks ? "semanal" : "mensual")}", 1,
                   weeks ? weekly : monthly, average - 1, i => IsStrong(i, average) ? [_benchmark] : []),
            .. from lookback in Lookbacks
               from slots in FundCounts
               select new RotationRule("B", $"{slots} ETF, alza de {lookback / 21} meses", slots, monthly,
                   Math.Max(TrendSessions - 1, _funds.Max(f => f.First) + lookback),
                   i => IsStrong(i, TrendSessions) ? TopFunds(i, lookback, slots) : []),
            .. from lookback in Lookbacks
               from slots in StockCounts
               select new RotationRule("C", $"{slots} acciones, alza de {lookback / 21} meses", slots, monthly,
                   Math.Max(TrendSessions - 1, lookback),
                   i => IsStrong(i, TrendSessions) ? TopStocks(i, lookback, slots) : []),
        ];
    }

    public IReadOnlyList<RotationRule> Rules { get; }

    /// <summary>Compara la variante con SPY desde su primera revisión posible dentro del periodo.</summary>
    public RotationResult Run(RotationRule rule, DateOnly from, DateOnly to)
    {
        var start = rule.Reviews.Where(i => i >= rule.FirstSession && _history.Benchmark[i].Date >= from).Min();
        var end = Enumerable.Range(0, _history.Sessions).Last(i => _history.Benchmark[i].Date <= to);
        var highCost = Rotation.Run(rule, start, end, Evaluation.HighCost);
        var years = (_history.Benchmark[end].Date.DayNumber - _history.Benchmark[start].Date.DayNumber) / 365.25;
        var annual = Math.Pow(1 + highCost.TotalReturn, 1 / years) - 1;
        return new RotationResult(rule, start, Rotation.Run(rule, start, end, Evaluation.Cost), highCost,
            Portfolio.BuyAndHold(_history, start, end), annual, annual / -highCost.MaxDrawdown);
    }

    /// <summary>
    /// La variante que pasa al examen: la de mayor ganancia anual por unidad de caída entre las que ganan más que SPY, si al
    /// menos 3 de las 4 de su familia también lo hacen. Null si ninguna cumple.
    /// </summary>
    public static RotationResult? Select(IEnumerable<RotationResult> results)
        => results.GroupBy(r => r.Rule.Family).Where(f => f.Count(r => r.BeatsBenchmark) >= 3)
            .SelectMany(f => f).Where(r => r.BeatsBenchmark).MaxBy(r => r.Score);

    /// <summary>Precio, volumen e historial, igual que en la Estrategia 1.</summary>
    internal bool IsEligible(PriceSeries series, int session)
    {
        if (!series.HasBar(session) || series.RawClose(session) < _eligibility.MinPrice || session - _eligibility.MinHistory + 1 < series.First)
        {
            return false;
        }
        double volume = 0;
        for (var i = session; i > session - _eligibility.DollarVolumeSessions; i--)
        {
            volume += series.HasBar(i) ? series.DollarVolume(i) : 0;
        }
        return volume / _eligibility.DollarVolumeSessions >= _eligibility.MinDollarVolume
            && Enumerable.Range(session - _eligibility.MinHistory + 1, _eligibility.MinHistory).All(series.HasBar);
    }

    private bool IsStrong(int session, int average)
        => _history.Benchmark[session].Close > Enumerable.Range(session - average + 1, average).Average(i => _history.Benchmark[i].Close);

    private List<PriceSeries> TopFunds(int session, int lookback, int count)
        => [.. _funds.Where(f => f.HasBar(session) && f.HasBar(session - lookback))
            .OrderByDescending(f => f.Close(session) / f.Close(session - lookback)).Take(count)];

    private List<PriceSeries> TopStocks(int session, int lookback, int count)
    {
        var ranked = _history.Series.AsParallel()
            .Where(s => s.HasBar(session - lookback) && s.HasBar(session - SkippedMonth) && IsEligible(s, session))
            .Select(s => (Series: s, Return: s.Close(session - SkippedMonth) / s.Close(session - lookback)))
            .ToList();
        var perSector = new Dictionary<string, int>();
        var picks = new List<PriceSeries>();
        foreach (var (series, _) in ranked.OrderByDescending(r => r.Return).ThenBy(r => r.Series.Symbol, StringComparer.Ordinal))
        {
            var used = perSector.GetValueOrDefault(series.Sector);
            if (used < (int)Math.Round(count * MaxSectorShare))
            {
                perSector[series.Sector] = used + 1;
                picks.Add(series);
                if (picks.Count == count)
                {
                    break;
                }
            }
        }
        return picks;
    }

    /// <summary>Última sesión de cada semana o mes.</summary>
    private HashSet<int> Reviews(Func<DateOnly, DateOnly, bool> changes)
        => [.. Enumerable.Range(0, _history.Sessions - 1).Where(i => changes(_history.Benchmark[i].Date, _history.Benchmark[i + 1].Date))];
}
