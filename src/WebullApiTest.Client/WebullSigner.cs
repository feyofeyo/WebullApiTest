using System.Security.Cryptography;
using System.Text;

namespace WebullApiTest.Client;

/// <summary>
/// Firma de Webull OpenAPI (HMAC-SHA256, versión 1.0).
/// Ref: https://developer.webull.com/apis/docs/authentication/signature
/// </summary>
public static class WebullSigner
{
    public const string Algorithm = "HMAC-SHA256";
    public const string Version = "1.0";

    /// <param name="path">Solo el path, p. ej. /trading/accounts/list.</param>
    /// <param name="query">Parámetros de query (valores sin codificar).</param>
    /// <param name="signHeaders">x-app-key, x-timestamp, x-signature-algorithm, x-signature-version, x-signature-nonce y host.</param>
    /// <param name="body">JSON compacto exactamente como se enviará, o null.</param>
    /// <param name="appSecret">App Secret (nunca se envía).</param>
    public static string Sign(
        string path,
        IEnumerable<KeyValuePair<string, string>> query,
        IEnumerable<KeyValuePair<string, string>> signHeaders,
        string? body,
        string appSecret)
    {
        // 1) Query + headers firmados, ordenados por nombre. Nombres repetidos: valores ordenados unidos con "&".
        var pairs = query.Concat(signHeaders)
            .GroupBy(kv => kv.Key, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => $"{g.Key}={string.Join("&", g.Select(kv => kv.Value).Order(StringComparer.Ordinal))}");

        var toSign = path + "&" + string.Join("&", pairs);
        if (!string.IsNullOrEmpty(body))
        {
            // SHA256 del cuerpo en hex MAYÚSCULAS.
            toSign += "&" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
        }

        // URL-encode de todo (equivale a urllib.parse.quote(s, safe="") de Python).
        var encoded = Uri.EscapeDataString(toSign);

        // 2) Clave = secret + "&"; 3) Base64(HMAC-SHA256).
        var key = Encoding.UTF8.GetBytes(appSecret + "&");
        return Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(encoded)));
    }
}
