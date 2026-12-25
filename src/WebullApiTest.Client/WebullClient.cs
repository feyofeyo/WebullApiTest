using System.Globalization;
using System.Text;

namespace WebullApiTest.Client;

/// <summary>Cliente HTTP mínimo que firma cada request.</summary>
public sealed class WebullClient : IDisposable
{
    private readonly WebullOptions _options;
    private readonly HttpClient _http;

    public WebullClient(WebullOptions options)
        : this(options, new HttpClientHandler())
    {
    }

    /// <summary>Permite inyectar el handler (pruebas).</summary>
    internal WebullClient(WebullOptions options, HttpMessageHandler handler)
    {
        _options = options;
        _http = new HttpClient(handler) { BaseAddress = new Uri($"https://{options.Host}") };
    }

    /// <summary>Lista de cuentas disponibles en OpenAPI (cada una trae su <c>account_id</c>).</summary>
    public Task<string> GetAccountListAsync(CancellationToken ct = default)
        => GetAsync("/trading/accounts/list", ct: ct);

    /// <summary>
    /// Balance de una cuenta: activos totales, poder de compra y efectivo.
    /// Ref: https://developer.webull.com/apis/docs/reference/account-balance
    /// </summary>
    /// <param name="accountId">Id de la cuenta, obtenido de <see cref="GetAccountListAsync"/>.</param>
    /// <param name="totalAssetCurrency">Moneda del total de activos (p. ej. USD). Si es null, decide el servidor.</param>
    public Task<string> GetAccountBalanceAsync(string accountId, string? totalAssetCurrency = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        var query = new Dictionary<string, string> { ["account_id"] = accountId };
        if (!string.IsNullOrEmpty(totalAssetCurrency))
        {
            query["total_asset_currency"] = totalAssetCurrency;
        }
        return GetAsync("/trading/assets/balances/get", query, ct);
    }

    /// <summary>
    /// Posiciones abiertas de una cuenta.
    /// Ref: https://developer.webull.com/apis/docs/reference/account-position
    /// </summary>
    /// <param name="accountId">Id de la cuenta, obtenido de <see cref="GetAccountListAsync"/>.</param>
    public Task<string> GetAccountPositionsAsync(string accountId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        return GetAsync("/trading/assets/positions/list", new Dictionary<string, string> { ["account_id"] = accountId }, ct);
    }

    /// <summary>
    /// Órdenes abiertas (pendientes) de una cuenta, paginadas.
    /// Ruta y parámetros del SDK oficial de Python: <c>webull/trade/request/v3/get_order_open_request_v2.py</c>.
    /// </summary>
    /// <param name="accountId">Id de la cuenta, obtenido de <see cref="GetAccountListAsync"/>.</param>
    /// <param name="paginationKey">Clave de la página siguiente, tomada de la respuesta anterior. Null para la primera página.</param>
    public Task<string> GetOpenOrdersAsync(string accountId, string? paginationKey = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        var query = new Dictionary<string, string> { ["account_id"] = accountId };
        if (!string.IsNullOrEmpty(paginationKey))
        {
            query["pagination_key"] = paginationKey;
        }
        return GetAsync("/trading/orders/open-orders/list", query, ct);
    }

    /// <summary>
    /// Historial de órdenes de una cuenta, paginado. Las órdenes de grupo vienen juntas, así que una página puede
    /// traer más órdenes que el tamaño de página.
    /// Ruta y parámetros del SDK oficial de Python: <c>webull/trade/trade/v3/order_operation_v3.py</c>
    /// (<c>list_order_history</c>).
    /// </summary>
    /// <param name="accountId">Id de la cuenta, obtenido de <see cref="GetAccountListAsync"/>.</param>
    /// <param name="startTime">Inicio del rango. Null para dejar que decida el servidor.</param>
    /// <param name="endTime">Fin del rango. Null para dejar que decida el servidor.</param>
    /// <param name="paginationKey">Clave de la página siguiente, tomada de la respuesta anterior. Null para la primera página.</param>
    public Task<string> GetOrderHistoryAsync(
        string accountId,
        DateTimeOffset? startTime = null,
        DateTimeOffset? endTime = null,
        string? paginationKey = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        var query = new Dictionary<string, string> { ["account_id"] = accountId };
        if (startTime is { } start)
        {
            query["start_time"] = FormatTime(start);
        }
        if (endTime is { } end)
        {
            query["end_time"] = FormatTime(end);
        }
        if (!string.IsNullOrEmpty(paginationKey))
        {
            query["pagination_key"] = paginationKey;
        }
        return GetAsync("/trading/orders/historical-orders/list", query, ct);
    }

    /// <summary>
    /// UTC con milisegundos y <c>Z</c> literal: <c>2026-12-18T15:46:21.400Z</c>. Probado contra el sandbox: rechaza
    /// <c>+0000</c>, <c>+00:00</c>, la versión sin milisegundos, epoch y fecha sola.
    /// </summary>
    internal static string FormatTime(DateTimeOffset time)
        => time.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public Task<string> GetAsync(string path, IDictionary<string, string>? query = null, CancellationToken ct = default)
        => SendAsync(HttpMethod.Get, path, query, null, ct);

    /// <param name="jsonBody">JSON compacto (sin espacios). Se firma y se envía tal cual.</param>
    public Task<string> PostAsync(string path, string jsonBody, IDictionary<string, string>? query = null, CancellationToken ct = default)
        => SendAsync(HttpMethod.Post, path, query, jsonBody, ct);

    private async Task<string> SendAsync(
        HttpMethod method, string path, IDictionary<string, string>? query, string? body, CancellationToken ct)
    {
        query ??= new Dictionary<string, string>();

        var signHeaders = new Dictionary<string, string>
        {
            ["x-app-key"] = _options.AppKey,
            ["x-timestamp"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ["x-signature-algorithm"] = WebullSigner.Algorithm,
            ["x-signature-version"] = WebullSigner.Version,
            ["x-signature-nonce"] = Guid.NewGuid().ToString("N"),
            ["host"] = _options.Host,
        };
        var signature = WebullSigner.Sign(path, query, signHeaders, body, _options.AppSecret);

        var url = query.Count == 0
            ? path
            : path + "?" + string.Join("&", query.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));

        using var request = new HttpRequestMessage(method, url);
        foreach (var (name, value) in signHeaders.Where(h => h.Key != "host"))
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }
        request.Headers.TryAddWithoutValidation("x-signature", signature);
        request.Headers.TryAddWithoutValidation("x-version", "v3");
        if (!string.IsNullOrEmpty(_options.AccessToken))
        {
            request.Headers.TryAddWithoutValidation("x-access-token", _options.AccessToken);
        }
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"{(int)response.StatusCode} {response.ReasonPhrase}: {text}", null, response.StatusCode);
        }
        return text;
    }

    public void Dispose() => _http.Dispose();
}
