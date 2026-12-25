namespace WebullApiTest.Backtest;

/// <summary>Vela con precios ya ajustados. <c>RawClose</c> es el precio real de ese día.</summary>
public readonly record struct Bar(DateOnly Date, double Open, double High, double Low, double Close, double RawClose, double DollarVolume);

/// <summary>Velas de una acción, colocadas según las sesiones del calendario común.</summary>
public sealed class PriceSeries
{
    private readonly float[] _open, _high, _low, _close, _rawClose, _dollarVolume;

    internal PriceSeries(string symbol, string sector, bool lostOnDelisting, IReadOnlyList<(int Session, Bar Bar)> bars)
    {
        Symbol = symbol;
        Sector = sector;
        LostOnDelisting = lostOnDelisting;
        First = bars[0].Session;
        Last = bars[^1].Session;
        var length = Last - First + 1;
        _open = new float[length];
        _high = new float[length];
        _low = new float[length];
        _close = new float[length];
        _rawClose = new float[length];
        _dollarVolume = new float[length];
        foreach (var (session, bar) in bars)
        {
            var i = session - First;
            _open[i] = (float)bar.Open;
            _high[i] = (float)bar.High;
            _low[i] = (float)bar.Low;
            _close[i] = (float)bar.Close;
            _rawClose[i] = (float)bar.RawClose;
            _dollarVolume[i] = (float)bar.DollarVolume;
        }
    }

    public string Symbol { get; }
    public string Sector { get; }

    /// <summary>Dejó de cotizar sin que otra empresa la comprara o absorbiera.</summary>
    public bool LostOnDelisting { get; }

    /// <summary>Primera y última sesión con vela.</summary>
    public int First { get; }
    public int Last { get; }

    /// <summary>Un cierre en cero señala una sesión sin vela.</summary>
    public bool HasBar(int session) => session >= First && session <= Last && _close[session - First] > 0;
    public double Open(int session) => _open[session - First];
    public double High(int session) => _high[session - First];
    public double Low(int session) => _low[session - First];
    public double Close(int session) => _close[session - First];
    public double RawClose(int session) => _rawClose[session - First];
    public double DollarVolume(int session) => _dollarVolume[session - First];
}

/// <summary>Historial de todas las acciones sobre el calendario de SPY.</summary>
public sealed class MarketHistory
{
    private readonly Dictionary<DateOnly, int> _sessions;
    private readonly List<PriceSeries> _series = [];

    public MarketHistory(IReadOnlyList<Bar> benchmark)
    {
        Benchmark = benchmark;
        _sessions = benchmark.Select((b, i) => (b.Date, i)).ToDictionary(x => x.Date, x => x.i);
    }

    /// <summary>Velas de SPY, una por sesión.</summary>
    public IReadOnlyList<Bar> Benchmark { get; }
    public IReadOnlyList<PriceSeries> Series => _series;
    public int Sessions => Benchmark.Count;

    /// <summary>Agrega una acción con sus velas en orden de fecha. Ignora las de días que no son sesión.</summary>
    public void Add(string symbol, string sector, bool lostOnDelisting, IEnumerable<Bar> bars)
    {
        if (Place(symbol, sector, lostOnDelisting, bars) is { } series)
        {
            _series.Add(series);
        }
    }

    /// <summary>Coloca unas velas en el calendario sin agregarlas a las acciones (para los ETF). Null si ninguna coincide.</summary>
    public PriceSeries? Place(string symbol, string sector, bool lostOnDelisting, IEnumerable<Bar> bars)
    {
        var placed = new List<(int, Bar)>();
        foreach (var bar in bars)
        {
            if (_sessions.TryGetValue(bar.Date, out var session))
            {
                placed.Add((session, bar));
            }
        }
        return placed.Count > 0 ? new PriceSeries(symbol, sector, lostOnDelisting, placed) : null;
    }
}
