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
