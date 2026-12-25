using WebullApiTest.Data;

namespace WebullApiTest.Backtest;

/// <summary>Arma el historial del simulador a partir de lo guardado en SQL Server.</summary>
public static class HistoryLoader
{
    public static async Task<MarketHistory> FromSharadarAsync(
        SharadarStore store, DateOnly to, double minDollarVolume, CancellationToken ct = default)
    {
        var stocks = (await store.GetCommonStocksAsync(ct).ConfigureAwait(false)).ToDictionary(t => t.Ticker, StringComparer.Ordinal);
        var acquired = await store.GetAcquiredAsync(ct).ConfigureAwait(false);
        var benchmark = await store.ReadBenchmarkAsync(to, ct).Select(ToBar).ToListAsync(ct).ConfigureAwait(false);
        var bars = store.ReadPricesAsync(to, minDollarVolume, ct).Select(p => (p.Ticker, ToBar(p)));
        return await BuildAsync(benchmark, bars, symbol => stocks.TryGetValue(symbol, out var stock)
            ? (stock.Sector!, stock.IsDelisted && !acquired.Contains(symbol))
            : null, ct).ConfigureAwait(false);
    }

    /// <summary>Velas de Webull con los sectores de Sharadar, para comparar ambas fuentes.</summary>
    public static async Task<MarketHistory> FromWebullAsync(MarketDataStore store, SharadarStore sharadar, CancellationToken ct = default)
    {
        var stocks = (await sharadar.GetCommonStocksAsync(ct).ConfigureAwait(false))
            .Where(t => !t.IsDelisted).ToDictionary(t => t.Ticker, StringComparer.Ordinal);
        var benchmark = (await store.GetBarsAsync(SharadarStore.Benchmark, ct).ConfigureAwait(false)).Select(ToBar).ToList();
        var bars = store.ReadAllBarsAsync(ct).Select(b => (b.Symbol, ToBar(b)));
        return await BuildAsync(benchmark, bars, symbol => stocks.TryGetValue(symbol, out var stock) ? (stock.Sector!, false) : null, ct)
            .ConfigureAwait(false);
    }

    /// <summary>Ajusta OHLC por dividendos y spinoffs. El volumen en dólares usa el cierre ajustado solo por splits, como el volumen.</summary>
    internal static Bar ToBar(SharadarPrice p)
    {
        var factor = (double)p.CloseAdj / p.Close;
        return new Bar(p.Date, p.Open * factor, p.High * factor, p.Low * factor, p.CloseAdj, p.CloseUnadj, p.Close * p.Volume);
    }

    private static Bar ToBar(DailyBar b) => new(
        b.Date, (double)b.Open, (double)b.High, (double)b.Low, (double)b.Close, (double)b.Close, (double)b.Close * b.Volume);

    /// <summary>Agrega las acciones una por una, para no tener todas las velas dos veces en memoria.</summary>
    private static async Task<MarketHistory> BuildAsync(IReadOnlyList<Bar> benchmark, IAsyncEnumerable<(string Symbol, Bar Bar)> source,
        Func<string, (string Sector, bool LostOnDelisting)?> describe, CancellationToken ct)
    {
        var history = new MarketHistory(benchmark);
        var bars = new List<Bar>();
        string? current = null;
        await foreach (var (symbol, bar) in source.WithCancellation(ct).ConfigureAwait(false))
        {
            if (symbol != current)
            {
                AddCurrent();
                current = symbol;
            }
            bars.Add(bar);
        }
        AddCurrent();
        return history;

        void AddCurrent()
        {
            if (current is not null && describe(current) is { } info)
            {
                history.Add(current, info.Sector, info.LostOnDelisting, bars);
            }
            bars.Clear();
        }
    }
}
