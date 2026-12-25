using WebullApiTest.Data;

namespace WebullApiTest.Backtest;

/// <summary>
/// Seguimiento en simulado de la Estrategia 1 con las 50 líderes (docs/seguimiento.md). La regla y la fecha de inicio están congeladas:
/// cambiarlas obliga a empezar de nuevo.
/// </summary>
public sealed class PaperTracking(PaperStore store, ReboundStrategy strategy)
{
    /// <summary>La cuenta empieza al cierre de esta sesión.</summary>
    public static readonly DateOnly Start = new(2026, 12, 24);

    public static ReboundOptions Rule { get; } = new() { Leaders = 50 };

    /// <summary>Parte de las acciones de la sesión anterior que debe tener vela para dar por completa la descarga.</summary>
    internal const double MinCoverage = 0.95;

    private Dictionary<int, IReadOnlyList<Signal>> _signals = [];

    public ReboundStrategy Strategy => strategy;

    /// <summary>Sesión de inicio dentro del historial; -1 si no está.</summary>
    public int First { get; } = strategy.History.Benchmark.ToList().FindIndex(b => b.Date == Start);

    /// <summary>Última sesión guardada.</summary>
    public int Last { get; private set; } = -1;

    /// <summary>Señales guardadas que no se encontraron en las velas.</summary>
    public IReadOnlyList<PaperSignal> Missing { get; private set; } = [];

    /// <summary>Señales guardadas de una sesión.</summary>
    public IReadOnlyList<Signal> Signals(int session) => _signals.GetValueOrDefault(session, []);

    /// <summary>
    /// Guarda las sesiones pendientes, en orden, y carga todas las señales. Se detiene en la primera sesión incompleta, que devuelve
    /// (null si no hay ninguna).
    /// </summary>
    public async Task<DateOnly?> UpdateAsync(CancellationToken ct = default)
    {
        var benchmark = strategy.History.Benchmark;
        if (First < 1)
        {
            throw new InvalidOperationException($"No hay velas de SPY del {Start:yyyy-MM-dd}, el inicio del seguimiento.");
        }
        var recorded = await store.GetSessionsAsync(ct).ConfigureAwait(false);
        DateOnly? incomplete = null;
        for (var i = First; i < benchmark.Count; i++)
        {
            if (!recorded.Contains(benchmark[i].Date))
            {
                if (!IsComplete(i))
                {
                    incomplete = benchmark[i].Date;
                    break;
                }
                await store.SaveSessionAsync(benchmark[i].Date,
                    strategy.Signals(i).Select(s => new PaperSignal(benchmark[i].Date, s.Series.Symbol, s.Relative)), ct).ConfigureAwait(false);
            }
            Last = i;
        }

        var sessions = benchmark.Select((b, i) => (b.Date, i)).ToDictionary(x => x.Date, x => x.i);
        var series = strategy.History.Series.ToDictionary(s => s.Symbol, StringComparer.Ordinal);
        var saved = await store.GetSignalsAsync(ct).ConfigureAwait(false);
        Missing = [.. saved.Where(s => !sessions.ContainsKey(s.Date) || !series.ContainsKey(s.Symbol))];
        _signals = saved.Except(Missing).GroupBy(s => sessions[s.Date]).ToDictionary(
            g => g.Key, g => (IReadOnlyList<Signal>)[.. g.Select(s => new Signal(series[s.Symbol], s.Relative))]);
        return incomplete;
    }

    /// <summary>Cuenta simulada hasta la última sesión guardada.</summary>
    public PortfolioResult Run(double cost, bool idleInBenchmark) => Portfolio.Run(strategy, First, Last, cost, idleInBenchmark, Signals);

    /// <summary>Criterio de la Estrategia 1 sobre lo guardado. Null si aún no hay operaciones cerradas.</summary>
    public EvaluationResult? Evaluate()
        => Evaluation.Run(strategy, Start, strategy.History.Benchmark[Last].Date, Signals);

    /// <summary>Sigue abierta en la última sesión guardada (las velas pueden llegar más lejos si una sesión quedó incompleta).</summary>
    public bool IsOpen(PortfolioPosition position) => position.Trade.Exit is not { } exit || exit > Last;

    /// <summary>Lo que se compraría en la próxima apertura, con las posiciones que siguen abiertas.</summary>
    public IReadOnlyList<Signal> NextPurchases(IEnumerable<PortfolioPosition> positions)
    {
        var held = positions.Where(IsOpen).Select(p => p.Series).ToList();
        var next = new List<Signal>();
        foreach (var signal in Signals(Last))
        {
            if (held.Count < strategy.Options.MaxPositions && !held.Contains(signal.Series)
                && held.Count(s => s.Sector == signal.Series.Sector) < strategy.Options.MaxPerSector)
            {
                held.Add(signal.Series);
                next.Add(signal);
            }
        }
        return next;
    }

    private bool IsComplete(int session)
    {
        var before = strategy.History.Series.Count(s => s.HasBar(session - 1));
        return strategy.History.Series.Count(s => s.HasBar(session - 1) && s.HasBar(session)) >= before * MinCoverage;
    }
}
