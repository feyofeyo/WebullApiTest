using System.Diagnostics;
using System.Threading.Channels;

using WebullApiTest.Client;
using WebullApiTest.Data;

namespace WebullApiTest.ConsoleApp;

/// <summary>Comando <c>descargar</c>: guarda en SQL Server las velas diarias de las acciones de EE. UU.</summary>
internal static class DownloadCommand
{
    private const string Calendar = "SPY";

    private static readonly Stock[] Benchmarks =
    [
        new(Calendar, "S&P 500 (ETF)"),
        new("QQQ", "Nasdaq 100 (ETF)"),
        new("IWM", "Russell 2000 (ETF)"),
    ];

    /// <summary>El listado de acciones cambia poco: se vuelve a pedir pasado este plazo.</summary>
    private static readonly TimeSpan StocksMaxAge = TimeSpan.FromDays(7);

    public static async Task RunAsync(WebullClient client, string host, string connectionString, decimal minMarketValue)
    {
        var watch = Stopwatch.StartNew();
        var store = new MarketDataStore(connectionString);
        await store.InitializeAsync();
        var downloader = new MarketDataDownloader(client)
        {
            RequestInterval = host == WebullOptions.ProductionHost
                ? MarketDataDownloader.ProductionInterval
                : MarketDataDownloader.SandboxInterval,
        };

        // Primero las referencias: su última vela dice qué símbolos ya están al día (permite reanudar).
        await store.SaveStocksAsync(Benchmarks);
        await downloader.DownloadBarsAsync(Benchmarks.Select(b => b.Symbol).ToAsyncEnumerable(), bars => store.SaveBarsAsync(bars));
        var lastDates = await store.GetLastDatesAsync();
        var target = lastDates[Calendar];
        Console.WriteLine($"Última sesión: {target:yyyy-MM-dd}. Acciones de al menos {minMarketValue:N0} USD.");

        // El listado y las velas tienen límites independientes, así que avanzan a la vez.
        var pending = Channel.CreateUnbounded<string>();
        var listing = ListAsync();
        var saved = 0;
        var unknown = await downloader.DownloadBarsAsync(pending.Reader.ReadAllAsync(), async bars =>
        {
            await store.SaveBarsAsync(bars);
            var total = Interlocked.Add(ref saved, bars.Count);
            Console.WriteLine($"  {total:N0} velas ({watch.Elapsed:mm\\:ss})");
        });
        Console.WriteLine($"{await listing} acciones en el listado.");

        var gaps = await store.GetGapsAsync(Calendar);
        Console.WriteLine($"Listo en {watch.Elapsed:mm\\:ss}. Sin datos en la API: {unknown.Count}. Símbolos con huecos: {gaps.Count}.");
        foreach (var (symbol, missing) in gaps.OrderByDescending(g => g.Value).Take(10))
        {
            Console.WriteLine($"  {symbol}: faltan {missing} sesiones");
        }

        async Task<int> ListAsync()
        {
            Exception? error = null;
            var stocks = new List<Stock>();
            try
            {
                // Lo guardado solo sirve si es reciente y se pidió con un mínimo igual o más bajo (la menor empresa lo delata).
                var known = (await store.GetStocksAsync()).Where(s => s.MarketValue is not null).ToList();
                var fresh = await store.GetStocksUpdatedAtAsync() is { } updated && DateTime.UtcNow - updated < StocksMaxAge
                    && known.Min(s => s.MarketValue) <= minMarketValue * 1.02m;
                var source = fresh
                    ? known.Where(s => s.MarketValue >= minMarketValue).ToAsyncEnumerable()
                    : downloader.GetStocksAsync(minMarketValue);
                await foreach (var stock in source)
                {
                    stocks.Add(stock);
                    if (!lastDates.TryGetValue(stock.Symbol, out var last) || last < target)
                    {
                        await pending.Writer.WriteAsync(stock.Symbol);
                    }
                }
                if (!fresh)
                {
                    // Solo al terminar: un listado a medias no debe darse por vigente.
                    await store.SaveStocksAsync(stocks);
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }
            pending.Writer.Complete(error);
            return stocks.Count;
        }
    }
}
