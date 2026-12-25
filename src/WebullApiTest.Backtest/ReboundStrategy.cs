namespace WebullApiTest.Backtest;

/// <summary>Parámetros de la Estrategia 1 (docs/estrategias.md). Los valores por defecto son la regla aprobada.</summary>
public sealed record ReboundOptions
{
    public int TrendSessions { get; init; } = 200;
    public double MinPrice { get; init; } = 5;
    public double MinDollarVolume { get; init; } = 20_000_000;
    public int DollarVolumeSessions { get; init; } = 20;
    public int MinHistory { get; init; } = 200;
    public int DropSessions { get; init; } = 5;
    public double Drop { get; init; } = 0.10;
    public int MinSectorPeers { get; init; } = 5;
    public double Target { get; init; } = 0.10;
    public int MaxSessions { get; init; } = 20;
    public double DelistingLoss { get; init; } = 0.30;
    public double PositionSize { get; init; } = 0.10;
    public int MaxPositions { get; init; } = 8;
    public int MaxPerSector { get; init; } = 2;
}

/// <summary>Señal al cierre de una sesión. <c>Relative</c> es el rendimiento frente al resto de su sector.</summary>
public readonly record struct Signal(PriceSeries Series, double Relative);

/// <summary>Compra en la apertura de <c>Entry</c> y venta en la sesión <c>Exit</c>; sin venta si los datos terminan antes.</summary>
public readonly record struct Trade(int Entry, double EntryPrice, int? Exit, double ExitPrice)
{
    public double GrossReturn => (ExitPrice / EntryPrice) - 1;
}

/// <summary>Estrategia 1: Rebote en mercado débil.</summary>
public sealed class ReboundStrategy
{
    private readonly MarketHistory _history;
    private readonly ReboundOptions _options;
    private readonly bool[] _weak;
    private readonly List<PriceSeries>[] _eligible;

    public ReboundStrategy(MarketHistory history, ReboundOptions? options = null)
    {
        _history = history;
        _options = options ?? new ReboundOptions();
        _weak = FindWeakSessions();
        _eligible = FindEligible();
    }

    public MarketHistory History => _history;
    public ReboundOptions Options => _options;

    /// <summary>Primera sesión en la que se conoce la media del mercado.</summary>
    public int FirstSession => _options.TrendSessions - 1;

    /// <summary>SPY cerró bajo su media.</summary>
    public bool IsWeak(int session) => _weak[session];

    /// <summary>Acciones elegibles al cierre de una sesión de mercado débil (vacío en las demás).</summary>
    public IReadOnlyList<PriceSeries> Eligible(int session) => _eligible[session];

    /// <summary>Señales al cierre de la sesión; primero la que más cayó frente a su sector.</summary>
    public IReadOnlyList<Signal> Signals(int session)
    {
        var signals = new List<Signal>();
        foreach (var sector in _eligible[session].GroupBy(s => s.Sector))
        {
            var returns = sector.Select(s => (Series: s, Return: (s.Close(session) / s.Close(session - _options.DropSessions)) - 1)).ToList();
            var peers = returns.Count - 1;
            if (peers < _options.MinSectorPeers)
            {
                continue;
            }
            var sum = returns.Sum(r => r.Return);
            foreach (var (series, value) in returns)
            {
                var relative = value - ((sum - value) / peers);
                if (relative <= -_options.Drop)
                {
                    signals.Add(new Signal(series, relative));
                }
            }
        }
        return [.. signals.OrderBy(s => s.Relative).ThenBy(s => s.Series.Symbol, StringComparer.Ordinal)];
    }

    /// <summary>Operación que nace de una señal al cierre de <paramref name="signal"/>. Null si no hay apertura al día siguiente.</summary>
    public Trade? Simulate(PriceSeries series, int signal)
    {
        var entry = signal + 1;
        if (!series.HasBar(entry))
        {
            return null;
        }
        var price = series.Open(entry);
        var target = price * (1 + _options.Target);
        var last = price;
        for (var i = entry; i < _history.Sessions; i++)
        {
            if (i > series.Last)
            {
                // Dejó de cotizar: se sale al último precio, con pérdida adicional si no la compró otra empresa.
                return new Trade(entry, price, i, series.LostOnDelisting ? last * (1 - _options.DelistingLoss) : last);
            }
            if (!series.HasBar(i))
            {
                continue; // Suspendida: no se puede vender hasta que vuelva a cotizar.
            }
            if (i > entry && series.Open(i) >= target)
            {
                return new Trade(entry, price, i, series.Open(i));
            }
            if (series.High(i) >= target)
            {
                return new Trade(entry, price, i, target);
            }
            last = series.Close(i);
            if (i - entry + 1 >= _options.MaxSessions)
            {
                return new Trade(entry, price, i, last);
            }
        }
        return new Trade(entry, price, null, last);
    }

    private bool[] FindWeakSessions()
    {
        var weak = new bool[_history.Sessions];
        double sum = 0;
        for (var i = 0; i < weak.Length; i++)
        {
            var close = _history.Benchmark[i].Close;
            sum += close - (i >= _options.TrendSessions ? _history.Benchmark[i - _options.TrendSessions].Close : 0);
            weak[i] = i >= FirstSession && close < sum / _options.TrendSessions;
        }
        return weak;
    }

    private List<PriceSeries>[] FindEligible()
    {
        var eligible = new List<PriceSeries>[_history.Sessions];
        for (var i = 0; i < eligible.Length; i++)
        {
            eligible[i] = [];
        }
        var warmup = Math.Max(_options.DropSessions + 1, Math.Max(_options.MinHistory, _options.DollarVolumeSessions));
        foreach (var series in _history.Series)
        {
            var streak = 0;
            for (var i = series.First; i <= series.Last; i++)
            {
                streak = series.HasBar(i) ? streak + 1 : 0;
                if (streak < warmup || !_weak[i] || series.RawClose(i) < _options.MinPrice)
                {
                    continue;
                }
                double volume = 0;
                for (var k = i - _options.DollarVolumeSessions + 1; k <= i; k++)
                {
                    volume += series.DollarVolume(k);
                }
                if (volume / _options.DollarVolumeSessions >= _options.MinDollarVolume)
                {
                    eligible[i].Add(series);
                }
            }
        }
        return eligible;
    }
}
