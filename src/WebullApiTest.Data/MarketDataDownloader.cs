using System.Net;
using System.Runtime.CompilerServices;

using WebullApiTest.Client;

namespace WebullApiTest.Data;

/// <summary>Obtiene de Webull el listado de acciones y sus velas diarias, respetando los límites de la API.</summary>
public sealed class MarketDataDownloader(WebullClient client, TimeProvider? time = null)
{
    private const int MaxAttempts = 8;
    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>Espera tras un 429 (demasiadas peticiones).</summary>
    internal TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Separación mínima entre peticiones a un mismo endpoint. Límites por endpoint: 30/60 s en sandbox y 300/60 s en
    /// producción (https://developer.webull.com/apis/docs/rate-limits).
    /// </summary>
    public TimeSpan RequestInterval { get; init; } = SandboxInterval;

    public static readonly TimeSpan SandboxInterval = TimeSpan.FromSeconds(2.05);
    public static readonly TimeSpan ProductionInterval = TimeSpan.FromSeconds(0.21);

    private readonly Pacer _sectorsPacer = new();
    private readonly Pacer _sectorStocksPacer = new();
    private readonly Pacer _barsPacer = new();

    /// <summary>
    /// Acciones de todos los sectores con un valor de mercado de al menos <paramref name="minMarketValue"/> USD, conforme
    /// llegan. No repite símbolos.
    /// </summary>
    public async IAsyncEnumerable<Stock> GetStocksAsync(
        decimal minMarketValue, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var sectors = new List<Sector>();
        string? key = null;
        do
        {
            var pageKey = key;
            var page = MarketDataParser.ParseSectors(
                await SendAsync(_sectorsPacer, () => client.GetMarketSectorsAsync(pageKey, ct), ct).ConfigureAwait(false));
            sectors.AddRange(page.Items);
            key = page.NextKey;
        }
        while (key is not null);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sector in sectors)
        {
            do
            {
                var pageKey = key;
                var page = MarketDataParser.ParseSectorStocks(
                    await SendAsync(_sectorStocksPacer, () => client.GetMarketSectorStocksAsync(sector.Id, pageKey, ct), ct).ConfigureAwait(false));
                foreach (var stock in page.Items.Where(s => s.MarketValue >= minMarketValue && seen.Add(s.Symbol)))
                {
                    yield return stock;
                }
                // Vienen de mayor a menor: al bajar del mínimo ya no interesa el resto.
                key = page.Items.Any(s => s.MarketValue < minMarketValue) ? null : page.NextKey;
            }
            while (key is not null);
        }
    }

    /// <summary>
    /// Descarga velas diarias por lotes y entrega cada lote a <paramref name="onBatch"/> (llamadas concurrentes).
    /// Devuelve los símbolos que la API no reconoce.
    /// </summary>
    public async Task<IReadOnlyList<string>> DownloadBarsAsync(
        IAsyncEnumerable<string> symbols, Func<IReadOnlyList<DailyBar>, Task> onBatch, CancellationToken ct = default)
    {
        var unknown = new List<string>();
        var lastDate = LastCompleteSession();
        var options = new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = ct };
        await Parallel.ForEachAsync(symbols.Chunk(WebullClient.MaxBarSymbols), options, async (batch, token) =>
            await DownloadBatchAsync(batch, lastDate, onBatch, unknown, token).ConfigureAwait(false)).ConfigureAwait(false);
        return unknown;
    }

    private async Task DownloadBatchAsync(
        string[] batch, DateOnly lastDate, Func<IReadOnlyList<DailyBar>, Task> onBatch, List<string> unknown, CancellationToken ct)
    {
        string json;
        try
        {
            json = await SendAsync(_barsPacer, () => client.GetStockBarsAsync(batch, ct: ct), ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex) when (ex.Message.Contains("INVALID_SYMBOL", StringComparison.Ordinal))
        {
            // Un símbolo desconocido invalida el lote entero. El mensaje los nombra a todos: "... [SIVB, TWTR].".
            var named = InvalidSymbols(ex.Message);
            var bad = batch.Where(named.Contains).ToList();
            if (bad.Count == 0)
            {
                throw;
            }
            lock (unknown)
            {
                unknown.AddRange(bad);
            }
            if (bad.Count < batch.Length)
            {
                await DownloadBatchAsync([.. batch.Except(bad)], lastDate, onBatch, unknown, ct).ConfigureAwait(false);
            }
            return;
        }
        await onBatch([.. MarketDataParser.ParseDailyBars(json).Where(b => b.IsValid && b.Date <= lastDate)]).ConfigureAwait(false);
    }

    private static HashSet<string> InvalidSymbols(string message)
    {
        var end = message.LastIndexOf(']');
        var start = end < 0 ? -1 : message.LastIndexOf('[', end);
        return start < 0
            ? []
            : [.. message[(start + 1)..end].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
    }

    /// <summary>Durante la sesión, la vela de hoy está incompleta. Se da por cerrada a las 16:30 (los datos pueden ir 15 min atrasados).</summary>
    private DateOnly LastCompleteSession()
    {
        var now = TimeZoneInfo.ConvertTime(_time.GetUtcNow(), NewYork);
        var today = DateOnly.FromDateTime(now.DateTime);
        return now.TimeOfDay >= new TimeSpan(16, 30, 0) ? today : today.AddDays(-1);
    }

    private async Task<string> SendAsync(Pacer pacer, Func<Task<string>> send, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            await pacer.WaitAsync(RequestInterval, ct).ConfigureAwait(false);
            try
            {
                return await send().ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (attempt < MaxAttempts && IsTransient(ex.StatusCode))
            {
                await Task.Delay(RetryDelay, ct).ConfigureAwait(false);
            }
        }
    }

    // Sin código de estado es un fallo de red.
    private static bool IsTransient(HttpStatusCode? status)
        => status is null or HttpStatusCode.TooManyRequests || (int)status >= 500;

    /// <summary>Reparte turnos separados por un intervalo fijo.</summary>
    private sealed class Pacer
    {
        private readonly Lock _lock = new();
        private long _next = Environment.TickCount64;

        public Task WaitAsync(TimeSpan interval, CancellationToken ct)
        {
            long wait;
            lock (_lock)
            {
                var now = Environment.TickCount64;
                var turn = Math.Max(now, _next);
                _next = turn + (long)interval.TotalMilliseconds;
                wait = turn - now;
            }
            return Task.Delay(TimeSpan.FromMilliseconds(wait), ct);
        }
    }
}
