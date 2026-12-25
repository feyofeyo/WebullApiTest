using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;

using WebullApiTest.Client;

namespace WebullApiTest.Data.Tests;

public class MarketDataDownloaderTests
{
    [Fact]
    public async Task DownloadBarsAsync_quita_los_simbolos_desconocidos_y_conserva_el_resto()
    {
        var calls = 0;
        var (unknown, bars) = await DownloadAsync(["AAPL", "BAC PRB", "KO", "SIVB"], request =>
        {
            calls++;
            return request.Contains("SIVB")
                ? Response(HttpStatusCode.ExpectationFailed,
                    """{"error_code":"INVALID_SYMBOL","message":"The symbols does not exist in the category. [BAC PRB, SIVB].","status":417}""")
                : Bars(request, "2026-12-23");
        });

        Assert.Equal(["BAC PRB", "SIVB"], unknown);
        Assert.Equal(["AAPL", "KO"], bars.Select(b => b.Symbol).Order());
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task DownloadBarsAsync_falla_si_no_sabe_que_simbolo_sobra()
        => await Assert.ThrowsAsync<HttpRequestException>(() => DownloadAsync(
            ["AAPL"], _ => Response(HttpStatusCode.ExpectationFailed, """{"error_code":"INVALID_SYMBOL"}""")));

    [Fact]
    public async Task DownloadBarsAsync_reintenta_tras_un_429()
    {
        var calls = 0;
        var (_, bars) = await DownloadAsync(["AAPL"], request =>
            ++calls < 3 ? Response(HttpStatusCode.TooManyRequests, "{}") : Bars(request, "2026-12-23"));

        Assert.Equal(3, calls);
        Assert.Single(bars);
    }

    [Fact]
    public async Task DownloadBarsAsync_separa_las_peticiones()
    {
        using var client = new WebullClient(
            new WebullOptions { AppKey = "k", AppSecret = "s" }, new StubHandler((_, body) => Bars(body, "2026-12-23")));
        var downloader = new MarketDataDownloader(client) { RequestInterval = TimeSpan.FromMilliseconds(200) };
        var watch = System.Diagnostics.Stopwatch.StartNew();

        await downloader.DownloadBarsAsync(Enumerable.Range(0, 60).Select(i => $"S{i}").ToAsyncEnumerable(), _ => Task.CompletedTask);

        Assert.True(watch.ElapsedMilliseconds >= 370, $"3 lotes en {watch.ElapsedMilliseconds} ms");
    }

    [Theory]
    [InlineData("2026-12-23T20:00:00Z", 1)] // 15:00 en Nueva York: la vela del 23 sigue abierta.
    [InlineData("2026-12-23T21:30:00Z", 2)] // 16:30: ya cerró.
    public async Task DownloadBarsAsync_descarta_la_vela_de_la_sesion_en_curso(string now, int expected)
    {
        var (_, bars) = await DownloadAsync(["AAPL"], request => Bars(request, "2026-12-22", "2026-12-23"), now);
        Assert.Equal(expected, bars.Count);
    }

    [Fact]
    public async Task GetStocksAsync_deja_de_paginar_al_bajar_del_minimo()
    {
        var handler = new StubHandler((uri, _) => (uri.AbsolutePath, uri.Query.Contains("pagination_key")) switch
        {
            ("/market-data/screeners/market-sectors/list", _) => Response(HttpStatusCode.OK, """{"data":[{"id":"1","name":"Bancos"}]}"""),
            (_, false) => Response(HttpStatusCode.OK, Page("""{"symbol":"A","name":"A","market_value":"900"}""")),
            (_, true) => Response(HttpStatusCode.OK, Page("""{"symbol":"B","name":"B","market_value":"500"},{"symbol":"C","name":"C","market_value":"499"}""")),
        });
        using var client = new WebullClient(new WebullOptions { AppKey = "k", AppSecret = "s" }, handler);

        var stocks = await new MarketDataDownloader(client) { RequestInterval = TimeSpan.Zero }.GetStocksAsync(500).ToListAsync();

        Assert.Equal(["A", "B"], stocks.Select(s => s.Symbol));
        Assert.Equal(3, handler.Calls);

        static string Page(string items) => $$"""{"id":"1","name":"Bancos","data":[{{items}}],"pagination_key":"sig"}""";
    }

    private static async Task<(IReadOnlyList<string> Unknown, List<DailyBar> Bars)> DownloadAsync(
        string[] symbols, Func<string, HttpResponseMessage> respond, string now = "2026-12-25T12:00:00Z")
    {
        using var client = new WebullClient(
            new WebullOptions { AppKey = "k", AppSecret = "s" }, new StubHandler((_, body) => respond(body)));
        var downloader = new MarketDataDownloader(client, new FixedTime(DateTimeOffset.Parse(now, null)))
        {
            RetryDelay = TimeSpan.Zero,
            RequestInterval = TimeSpan.Zero,
        };
        var bars = new ConcurrentBag<DailyBar>();
        var unknown = await downloader.DownloadBarsAsync(symbols.ToAsyncEnumerable(), batch =>
        {
            foreach (var bar in batch)
            {
                bars.Add(bar);
            }
            return Task.CompletedTask;
        });
        return (unknown, [.. bars]);
    }

    private static HttpResponseMessage Bars(string request, params string[] dates)
    {
        using var document = JsonDocument.Parse(request);
        var result = document.RootElement.GetProperty("symbols").EnumerateArray().Select(s => new
        {
            symbol = s.GetString(),
            result = dates.Select(d => new { time = d + "T05:00:00.000+0000", open = "10", high = "11", low = "9", close = "10", volume = "1" }),
        });
        return Response(HttpStatusCode.OK, JsonSerializer.Serialize(new { result }));
    }

    private static HttpResponseMessage Response(HttpStatusCode status, string json) => new(status) { Content = new StringContent(json) };

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class StubHandler(Func<Uri, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        private int _calls;

        public int Calls => _calls;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            return respond(request.RequestUri!, body);
        }
    }
}
