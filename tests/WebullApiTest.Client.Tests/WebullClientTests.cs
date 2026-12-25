using System.Net;

namespace WebullApiTest.Client.Tests;

public class WebullClientTests
{
    private static readonly WebullOptions Options = new() { AppKey = "key", AppSecret = "secret" };

    [Fact]
    public async Task GetAccountBalanceAsync_envia_GET_firmado_con_account_id()
    {
        var handler = new CapturingHandler();
        using var client = new WebullClient(Options, handler);

        var json = await client.GetAccountBalanceAsync("ABC123");

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.sandbox.webull.com/trading/assets/balances/get?account_id=ABC123", request.RequestUri!.ToString());
        Assert.True(request.Headers.Contains("x-signature"));
        Assert.Equal("v3", request.Headers.GetValues("x-version").Single());
        Assert.Equal("{}", json);
    }

    [Fact]
    public async Task GetStockBarsAsync_envia_POST_con_precios_ajustados()
    {
        var handler = new CapturingHandler();
        using var client = new WebullClient(Options, handler);

        await client.GetStockBarsAsync(["AAPL", "KO"], count: 5);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.sandbox.webull.com/market-data/stocks/bars/list", request.RequestUri!.ToString());
        Assert.True(request.Headers.Contains("x-signature"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public async Task GetStockBarsAsync_rechaza_una_cantidad_de_simbolos_no_valida(int count)
    {
        using var client = new WebullClient(Options, new CapturingHandler());
        var symbols = Enumerable.Range(0, count).Select(i => $"S{i}").ToArray();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetStockBarsAsync(symbols));
    }

    [Fact]
    public async Task GetMarketSectorStocksAsync_pide_de_mayor_a_menor_valor()
    {
        var handler = new CapturingHandler();
        using var client = new WebullClient(Options, handler);

        await client.GetMarketSectorStocksAsync("7324", "abc");

        var request = Assert.Single(handler.Requests);
        Assert.Equal("?sector_id=7324&category=US_STOCK&sort_by=MARKET_VALUE&direction=DESC&pagination_key=abc", request.RequestUri!.Query);
    }

    [Fact]
    public async Task GetAccountBalanceAsync_incluye_moneda_si_se_indica()
    {
        var handler = new CapturingHandler();
        using var client = new WebullClient(Options, handler);

        await client.GetAccountBalanceAsync("ABC123", "USD");

        var request = Assert.Single(handler.Requests);
        Assert.Equal("?account_id=ABC123&total_asset_currency=USD", request.RequestUri!.Query);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task GetAccountBalanceAsync_rechaza_account_id_vacio(string accountId)
    {
        using var client = new WebullClient(Options, new CapturingHandler());
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetAccountBalanceAsync(accountId));
    }

    [Fact]
    public async Task GetAccountPositionsAsync_envia_GET_firmado_con_account_id()
    {
        var handler = new CapturingHandler();
        using var client = new WebullClient(Options, handler);

        await client.GetAccountPositionsAsync("ABC123");

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.sandbox.webull.com/trading/assets/positions/list?account_id=ABC123", request.RequestUri!.ToString());
        Assert.True(request.Headers.Contains("x-signature"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task GetAccountPositionsAsync_rechaza_account_id_vacio(string accountId)
    {
        using var client = new WebullClient(Options, new CapturingHandler());
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetAccountPositionsAsync(accountId));
    }

    [Fact]
    public async Task GetOpenOrdersAsync_envia_GET_firmado_con_account_id()
    {
        var handler = new CapturingHandler();
        using var client = new WebullClient(Options, handler);

        await client.GetOpenOrdersAsync("ABC123");

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.sandbox.webull.com/trading/orders/open-orders/list?account_id=ABC123", request.RequestUri!.ToString());
        Assert.True(request.Headers.Contains("x-signature"));
    }

    [Fact]
    public async Task GetOpenOrdersAsync_incluye_pagination_key_si_se_indica()
    {
        var handler = new CapturingHandler();
        using var client = new WebullClient(Options, handler);

        await client.GetOpenOrdersAsync("ABC123", "next/page=2");

        var request = Assert.Single(handler.Requests);
        Assert.Equal("?account_id=ABC123&pagination_key=next%2Fpage%3D2", request.RequestUri!.Query);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task GetOpenOrdersAsync_rechaza_account_id_vacio(string accountId)
    {
        using var client = new WebullClient(Options, new CapturingHandler());
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetOpenOrdersAsync(accountId));
    }

    [Fact]
    public async Task GetOrderHistoryAsync_envia_GET_firmado_con_account_id()
    {
        var handler = new CapturingHandler();
        using var client = new WebullClient(Options, handler);

        await client.GetOrderHistoryAsync("ABC123");

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.sandbox.webull.com/trading/orders/historical-orders/list?account_id=ABC123", request.RequestUri!.ToString());
        Assert.True(request.Headers.Contains("x-signature"));
    }

    [Fact]
    public async Task GetOrderHistoryAsync_incluye_rango_y_pagination_key_si_se_indican()
    {
        var handler = new CapturingHandler();
        using var client = new WebullClient(Options, handler);

        await client.GetOrderHistoryAsync(
            "ABC123",
            new DateTimeOffset(2026, 12, 1, 9, 30, 0, 250, TimeSpan.FromHours(-6)),
            new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero),
            "k2");

        var request = Assert.Single(handler.Requests);
        Assert.Equal(
            "?account_id=ABC123&start_time=2026-12-01T15%3A30%3A00.250Z&end_time=2026-12-24T00%3A00%3A00.000Z&pagination_key=k2",
            request.RequestUri!.Query);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task GetOrderHistoryAsync_rechaza_account_id_vacio(string accountId)
    {
        using var client = new WebullClient(Options, new CapturingHandler());
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetOrderHistoryAsync(accountId));
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        }
    }
}
